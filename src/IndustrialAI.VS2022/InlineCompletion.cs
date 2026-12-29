using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IndustrialAI.Core;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace IndustrialAI.VS2022
{
    /// <summary>Gợi ý code inline kiểu Copilot: ghost text xám, Tab nhận, Esc bỏ.
    /// Mặc định tắt trong Cài đặt vì tốn token; bật khi cần.</summary>
    internal static class InlineCompletion
    {
        internal static IWpfTextView ActiveView;
        internal static string PendingText;
        internal static SnapshotPoint PendingPoint;

        public static void TriggerManual()
        {
            if (ActiveView != null) InlineViewListener.RequestCompletion(ActiveView, true);
        }

        public static bool Accept()
        {
            if (ActiveView == null || string.IsNullOrEmpty(PendingText)) return false;
            var buffer = ActiveView.TextBuffer;
            using (var edit = buffer.CreateEdit())
            {
                edit.Insert(PendingPoint.Position, PendingText);
                edit.Apply();
            }
            Clear();
            return true;
        }

        public static void Clear()
        {
            PendingText = null;
            if (ActiveView != null)
            {
                var layer = ActiveView.GetAdornmentLayer(InlineViewListener.LayerName);
                if (layer != null) layer.RemoveAllAdornments();
            }
        }
    }

    [Export(typeof(IWpfTextViewCreationListener))]
    [ContentType("code")]
    [TextViewRole(PredefinedTextViewRoles.Editable)]
    internal class InlineViewListener : IWpfTextViewCreationListener
    {
        internal const string LayerName = "IndustrialAIInline";
        private DispatcherTimer _timer;
        private CancellationTokenSource _cts;

        [Export(typeof(AdornmentLayerDefinition))]
        [Name(LayerName)]
        [Order(After = PredefinedAdornmentLayers.Text)]
        internal AdornmentLayerDefinition LayerDefinition;

        public void TextViewCreated(IWpfTextView textView)
        {
            InlineCompletion.ActiveView = textView;
            textView.GotAggregateFocus += (s, e) => InlineCompletion.ActiveView = textView;
            textView.TextBuffer.Changed += (s, e) =>
            {
                InlineCompletion.Clear();
                var package = IndustrialAIPackage.Instance;
                if (package == null || !package.Settings.InlineCompletion) return;
                if (_timer != null) _timer.Stop();
                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(package.Settings.InlineDebounceMs) };
                _timer.Tick += (sender, args) =>
                {
                    _timer.Stop();
                    RequestCompletion(textView, false);
                };
                _timer.Start();
            };
            textView.Closed += (s, e) =>
            {
                if (_cts != null) _cts.Cancel();
                if (InlineCompletion.ActiveView == textView) InlineCompletion.ActiveView = null;
            };
        }

        internal static void RequestCompletion(IWpfTextView view, bool manual)
        {
            var package = IndustrialAIPackage.Instance;
            if (package == null) return;
            if (string.IsNullOrWhiteSpace(package.Settings.BaseUrl)) return;
            var caret = view.Caret.Position.BufferPosition;
            string all = view.TextBuffer.CurrentSnapshot.GetText();
            int pos = caret.Position;
            string prefix = all.Substring(Math.Max(0, pos - 6000), Math.Min(6000, pos));
            string suffix = all.Substring(pos, Math.Min(2000, all.Length - pos));
            string language = view.TextBuffer.ContentType.DisplayName;
            var listener = new InlineViewListener();
            listener.RunAsync(view, caret, prefix, suffix, language);
        }

        private async void RunAsync(IWpfTextView view, SnapshotPoint caret, string prefix, string suffix, string language)
        {
            try
            {
                if (_cts != null) _cts.Cancel();
                _cts = new CancellationTokenSource();
                var package = IndustrialAIPackage.Instance;
                var agent = new Agent(package.Settings, package.Host, new UiApprovalHandler());
                string completion = await Task.Run(async () =>
                    await agent.CompleteInlineAsync(prefix, suffix, language, _cts.Token));
                if (string.IsNullOrWhiteSpace(completion)) return;
                // Con trỏ đã di chuyển thì bỏ gợi ý cũ
                if (view.Caret.Position.BufferPosition.Position != caret.Position) return;
                ShowGhost(view, caret, completion);
            }
            catch { /* gợi ý inline lỗi thì im lặng, không phá việc gõ code */ }
        }

        private void ShowGhost(IWpfTextView view, SnapshotPoint caret, string completion)
        {
            var layer = view.GetAdornmentLayer(LayerName);
            if (layer == null) return;
            layer.RemoveAllAdornments();
            var line = view.TextViewLines.GetTextViewLineContainingBufferPosition(caret);
            if (line == null) return;
            double x = line.GetCharacterBounds(caret).Left;
            double y = line.Top;
            var text = new TextBlock
            {
                Text = completion,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromArgb(150, 140, 140, 140)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(text, x - view.ViewportLeft);
            Canvas.SetTop(text, y - view.ViewportTop);
            var span = new SnapshotSpan(caret, 0);
            layer.AddAdornment(AdornmentPositioningBehavior.OwnerControlled, span, null, text, null);
            InlineCompletion.PendingText = completion;
            InlineCompletion.PendingPoint = caret;
            InlineCompletion.ActiveView = view;
        }
    }

    [Export(typeof(IKeyProcessorProvider))]
    [ContentType("code")]
    [TextViewRole(PredefinedTextViewRoles.Editable)]
    [Name("IndustrialAIInlineKeys")]
    internal class InlineKeyProcessorProvider : IKeyProcessorProvider
    {
        public KeyProcessor GetAssociatedProcessor(IWpfTextView wpfTextView)
        {
            return new InlineKeyProcessor();
        }
    }

    internal class InlineKeyProcessor : KeyProcessor
    {
        public override void PreviewKeyDown(KeyEventArgs args)
        {
            if (string.IsNullOrEmpty(InlineCompletion.PendingText)) return;
            if (args.Key == Key.Tab)
            {
                if (InlineCompletion.Accept()) args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                InlineCompletion.Clear();
                args.Handled = true;
            }
        }
    }
}
