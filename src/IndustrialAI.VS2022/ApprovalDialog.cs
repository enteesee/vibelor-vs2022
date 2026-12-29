using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using IndustrialAI.Core;

namespace IndustrialAI.VS2022
{
    /// <summary>Hộp duyệt thay đổi: xem diff màu trước khi áp dụng, như Cline.</summary>
    internal class ApprovalDialog : Window
    {
        public bool Approved { get; private set; }

        public ApprovalDialog(string toolName, string description, FileChange change)
        {
            Title = "Industrial AI — Duyệt thay đổi";
            Width = 860; Height = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);

            var root = new DockPanel { Margin = new Thickness(12) };
            var header = Theme.Text(description, 14, true);
            header.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var reject = Theme.Button("Từ chối");
            var accept = Theme.Button(change != null && change.Deleted ? "Xóa file" : "Áp dụng", true);
            if (change != null && change.Deleted) { accept.Background = Theme.Danger; accept.BorderBrush = Theme.Danger; }
            reject.Click += (s, e) => { Approved = false; Close(); };
            accept.Click += (s, e) => { Approved = true; Close(); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            var text = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.NoWrap,
                Padding = new Thickness(8)
            };
            Theme.Fg(text, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            string body = change != null ? change.Diff : description;
            foreach (var line in (body ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                var run = new Run(line + "\n");
                if (line.StartsWith("+") && !line.StartsWith("+++")) run.Foreground = Theme.Success;
                else if (line.StartsWith("-") && !line.StartsWith("---")) run.Foreground = Theme.Danger;
                else if (line.StartsWith("@@")) run.Foreground = Theme.Accent;
                text.Inlines.Add(run);
            }
            var card = Theme.Card();
            card.Child = text;
            scroll.Content = card;
            root.Children.Add(scroll);
            Content = root;
        }

        public static bool Ask(string toolName, string description, FileChange change)
        {
            var dlg = new ApprovalDialog(toolName, description, change);
            dlg.ShowDialog();
            return dlg.Approved;
        }
    }

    internal class UiApprovalHandler : IApprovalHandler
    {
        public bool Approve(string toolName, string description, FileChange change)
        {
            bool result = false;
            Application.Current.Dispatcher.Invoke(() => { result = ApprovalDialog.Ask(toolName, description, change); });
            return result;
        }
    }
}
