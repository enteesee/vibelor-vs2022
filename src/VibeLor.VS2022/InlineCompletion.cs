using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeLor.Core;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace VibeLor.VS2022
{
    /// <summary>Gợi ý code inline kiểu Copilot: ghost text xám, Tab nhận, Esc bỏ.
    /// Mặc định tắt trong Cài đặt vì tốn token; bật khi cần.</summary>
    internal static class InlineCompletion
    {
        internal static IWpfTextView ActiveView;

        internal static InlineViewController ControllerOf(IWpfTextView view)
        {
            if (view == null || view.IsClosed) return null;
            InlineViewController controller;
            return view.Properties.TryGetProperty(typeof(InlineViewController), out controller) ? controller : null;
        }

        public static void TriggerManual()
        {
            var view = ActiveView;
            var controller = ControllerOf(view);
            if (controller == null)
            {
                System.Windows.MessageBox.Show("Chưa có cửa sổ code nào đang active. Bấm vào file code rồi thử Ctrl+Alt+Shift+Space.",
                    "VibeLor", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }
            var package = VibeLorPackage.Instance;
            if (package == null || package.Settings == null || string.IsNullOrWhiteSpace(package.Settings.BaseUrl))
            {
                System.Windows.MessageBox.Show("Chưa cấu hình API. Mở VibeLor (Ctrl+Alt+Shift+I) > Cài đặt, nhập Base URL + model trước.",
                    "VibeLor", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }
            controller.TriggerNow();
        }
    }

    /// <summary>Quản lý vòng đời timer/CTS/event riêng cho từng IWpfTextView (tránh rò handler & dùng chung CTS).</summary>
    internal sealed class InlineViewController
    {
        private readonly IWpfTextView _view;
        private readonly DispatcherTimer _timer;
        private CancellationTokenSource _cts;
        // Ghost text là state RIÊNG của từng view: Tab/Esc ở editor khác không được
        // chèn code vào file cũ hay nuốt phím của editor đang gõ.
        internal string PendingText;
        internal SnapshotPoint PendingPoint;
        internal bool IsAccepting;

        internal bool Accept()
        {
            if (_view.IsClosed || string.IsNullOrEmpty(PendingText)) return false;
            var buffer = _view.TextBuffer;
            if (PendingPoint.Snapshot != buffer.CurrentSnapshot || PendingPoint.Position > buffer.CurrentSnapshot.Length)
            {
                ClearGhost();
                return false;
            }
            string toInsert = PendingText;
            int pos = PendingPoint.Position;
            IsAccepting = true;
            try
            {
                using (var edit = buffer.CreateEdit())
                {
                    edit.Insert(pos, toInsert);
                    edit.Apply();
                }
            }
            finally
            {
                IsAccepting = false;
                ClearGhost();
            }
            return true;
        }

        internal void ClearGhost()
        {
            PendingText = null;
            if (!_view.IsClosed)
            {
                var layer = _view.GetAdornmentLayer(InlineViewListener.LayerName);
                if (layer != null) layer.RemoveAllAdornments();
            }
        }

        public InlineViewController(IWpfTextView view)
        {
            _view = view;
            _timer = new DispatcherTimer();
            _timer.Tick += OnTimerTick;
            _view.GotAggregateFocus += OnGotFocus;
            _view.TextBuffer.Changed += OnBufferChanged;
            _view.Caret.PositionChanged += OnCaretChanged;
            _view.Closed += OnClosed;
        }

        private void OnGotFocus(object sender, EventArgs e)
        {
            InlineCompletion.ActiveView = _view;
        }

        private void OnCaretChanged(object sender, CaretPositionChangedEventArgs e)
        {
            if (!string.IsNullOrEmpty(PendingText)) ClearGhost();
        }

        private void OnBufferChanged(object sender, TextContentChangedEventArgs e)
        {
            if (IsAccepting) return;
            CancelPending();
            ClearGhost();
            var package = VibeLorPackage.Instance;
            if (package == null || package.Settings == null || !package.Settings.InlineCompletion) return;
            int debounce = Math.Max(200, package.Settings.InlineDebounceMs);
            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(debounce);
            _timer.Start();
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            _timer.Stop();
            TriggerNow();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _timer.Stop();
            CancelPending();
            _view.GotAggregateFocus -= OnGotFocus;
            _view.TextBuffer.Changed -= OnBufferChanged;
            _view.Caret.PositionChanged -= OnCaretChanged;
            _view.Closed -= OnClosed;
            PendingText = null;
            if (InlineCompletion.ActiveView == _view) InlineCompletion.ActiveView = null;
        }

        private void CancelPending()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                _cts.Dispose();
                _cts = null;
            }
        }

        public void TriggerNow()
        {
            if (_view.IsClosed) return;
            var package = VibeLorPackage.Instance;
            if (package == null || package.Settings == null || string.IsNullOrWhiteSpace(package.Settings.BaseUrl)) return;
            var caret = _view.Caret.Position.BufferPosition;
            string all = _view.TextBuffer.CurrentSnapshot.GetText();
            int pos = caret.Position;
            string prefix = all.Substring(Math.Max(0, pos - 6000), Math.Min(6000, pos));
            string suffix = all.Substring(pos, Math.Min(2000, all.Length - pos));
            string language = _view.TextBuffer.ContentType.DisplayName;
            var task = RunCompletionAsync(caret, prefix, suffix, language);
            var ignored = task.ContinueWith(t => { var ex = t.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        private async Task RunCompletionAsync(SnapshotPoint caret, string prefix, string suffix, string language)
        {
            CancelPending();
            var cts = new CancellationTokenSource();
            _cts = cts;
            Agent agent = null;
            try
            {
                var package = VibeLorPackage.Instance;
                if (package == null || package.Settings == null) return;
                agent = new Agent(package.Settings, package.Host, new UiApprovalHandler());
                string completion = await Task.Run(async () =>
                    await agent.CompleteInlineAsync(prefix, suffix, language, cts.Token));
                if (cts.IsCancellationRequested || _view.IsClosed || string.IsNullOrWhiteSpace(completion)) return;
                // Con trỏ hoặc snapshot đã đổi thì bỏ gợi ý cũ
                if (_view.TextBuffer.CurrentSnapshot != caret.Snapshot ||
                    _view.Caret.Position.BufferPosition.Position != caret.Position) return;
                ShowGhost(caret, completion);
            }
            catch { /* gợi ý inline lỗi thì im lặng, không phá việc gõ code */ }
            finally
            {
                // Inline đốt token thật: cộng vào thống kê bền vững kể cả khi
                // gợi ý bị hủy/bỏ (gateway đã tính usage thì đã tiêu).
                try
                {
                    var package = VibeLorPackage.Instance;
                    if (agent != null && package != null && package.Storage != null &&
                        package.Settings != null && agent.TotalUsage.EffectiveTotalTokens > 0)
                        package.Storage.RecordTokenUsage(package.Settings.Model,
                            agent.TotalUsage, true);
                }
                catch { }
                if (_cts == cts) _cts = null;
                cts.Dispose();
            }
        }

        private void ShowGhost(SnapshotPoint caret, string completion)
        {
            if (_view.IsClosed) return;
            var layer = _view.GetAdornmentLayer(InlineViewListener.LayerName);
            if (layer == null) return;
            layer.RemoveAllAdornments();
            var line = _view.TextViewLines.GetTextViewLineContainingBufferPosition(caret);
            if (line == null) return;
            var bounds = line.GetCharacterBounds(caret);

            var props = _view.FormattedLineSource != null ? _view.FormattedLineSource.DefaultTextProperties : null;
            var fontFamily = props != null && props.Typeface != null ? props.Typeface.FontFamily : Theme.CodeFont;
            double fontSize = props != null && props.FontRenderingEmSize > 0 ? props.FontRenderingEmSize : 12;

            string shown = completion.Length > 500 ? completion.Substring(0, 500) + "…" : completion;
            var text = new TextBlock
            {
                Text = shown,
                Opacity = 0.75,
                FontFamily = fontFamily,
                FontSize = fontSize,
                Foreground = Theme.GutterFg,
                IsHitTestVisible = false
            };
            // Tọa độ AdornmentLayer đã theo hệ tọa độ layout của TextView (không trừ ViewportLeft/Top).
            Canvas.SetLeft(text, bounds.Left);
            Canvas.SetTop(text, line.TextTop);
            var span = new SnapshotSpan(caret, 0);
            layer.AddAdornment(AdornmentPositioningBehavior.OwnerControlled, span, null, text, null);
            PendingText = completion;
            PendingPoint = caret;
            InlineCompletion.ActiveView = _view;
        }
    }

    [Export(typeof(IWpfTextViewCreationListener))]
    [ContentType("code")]
    [TextViewRole(PredefinedTextViewRoles.Editable)]
    internal class InlineViewListener : IWpfTextViewCreationListener
    {
        internal const string LayerName = "VibeLorInline";

#pragma warning disable CS0649
        [Export(typeof(AdornmentLayerDefinition))]
        [Name(LayerName)]
        [Order(After = PredefinedAdornmentLayers.Text)]
        internal AdornmentLayerDefinition LayerDefinition;
#pragma warning restore CS0649

        public void TextViewCreated(IWpfTextView textView)
        {
            InlineCompletion.ActiveView = textView;
            textView.Properties.GetOrCreateSingletonProperty(() => new InlineViewController(textView));
        }
    }

    [Export(typeof(IKeyProcessorProvider))]
    [ContentType("code")]
    [TextViewRole(PredefinedTextViewRoles.Editable)]
    [Name("VibeLorInlineKeys")]
    internal class InlineKeyProcessorProvider : IKeyProcessorProvider
    {
        public KeyProcessor GetAssociatedProcessor(IWpfTextView wpfTextView)
        {
            return new InlineKeyProcessor(wpfTextView);
        }
    }

    internal class InlineKeyProcessor : KeyProcessor
    {
        private readonly IWpfTextView _view;
        public InlineKeyProcessor(IWpfTextView view) { _view = view; }

        public override void PreviewKeyDown(KeyEventArgs args)
        {
            var controller = InlineCompletion.ControllerOf(_view);
            if (controller == null || string.IsNullOrEmpty(controller.PendingText)) return;
            if (args.Key == Key.Tab)
            {
                if (controller.Accept()) args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                controller.ClearGhost();
                args.Handled = true;
            }
        }
    }
}
