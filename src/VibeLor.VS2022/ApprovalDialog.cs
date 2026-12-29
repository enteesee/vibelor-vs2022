using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Hộp duyệt thay đổi kiểu Cline: tiêu đề + chip loại tool + đường dẫn file,
    /// thống kê +thêm/−bớt, diff màu có nền tint và số dòng, Enter = áp dụng, Esc = từ chối.</summary>
    internal class ApprovalDialog : Window
    {
        public bool Approved { get; private set; }

        public ApprovalDialog(string toolName, string description, FileChange change)
        {
            bool isDelete = change != null && change.Deleted;
            Title = "VibeLor — Duyệt thay đổi";
            Width = 880; Height = 580;
            MinWidth = 560; MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);

            var root = new DockPanel { Margin = new Thickness(14, 12, 14, 14) };

            // Header: mô tả + chip tool/file + thống kê diff
            var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
            var titleRow = new DockPanel();
            var title = Theme.Text(description, 14, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(title);
            if (!string.IsNullOrEmpty(toolName))
            {
                var chip = new Border
                {
                    Background = Theme.AccentSoftBg,
                    BorderBrush = Theme.Accent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(8, 2, 8, 3),
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = toolName,
                        FontFamily = Theme.CodeFont,
                        FontSize = 11.5,
                        Foreground = Theme.Accent
                    }
                };
                DockPanel.SetDock(chip, Dock.Right);
                titleRow.Children.Add(chip);
            }
            header.Children.Add(titleRow);

            string body = change != null ? change.Diff : description;
            int added = 0, removed = 0;
            foreach (var line in (body ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("+") && !line.StartsWith("+++")) added++;
                else if (line.StartsWith("-") && !line.StartsWith("---")) removed++;
            }
            var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            if (change != null && !string.IsNullOrEmpty(change.Path))
            {
                var path = Theme.Text(change.Path, 12, false, true);
                path.FontFamily = Theme.CodeFont;
                meta.Children.Add(path);
            }
            if (added > 0 || removed > 0)
            {
                var stats = new TextBlock { FontSize = 12, FontFamily = Theme.UiFont, Margin = new Thickness(10, 0, 0, 0) };
                stats.Inlines.Add(new Run("+" + added) { Foreground = Theme.Success, FontWeight = FontWeights.SemiBold });
                stats.Inlines.Add(new Run("  −" + removed) { Foreground = Theme.Danger, FontWeight = FontWeights.SemiBold });
                meta.Children.Add(stats);
            }
            if (isDelete)
            {
                var warn = Theme.Text("File sẽ bị xóa — vẫn hoàn tác được bằng Undo.", 12, true);
                warn.Foreground = Theme.Danger;
                warn.Margin = new Thickness(10, 0, 0, 0);
                meta.Children.Add(warn);
            }
            header.Children.Add(meta);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Footer: gợi ý phím + nút
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var reject = Theme.Button("Từ chối");
            reject.IsCancel = true;
            var accept = Theme.Button(isDelete ? "Xóa file" : "Áp dụng", true);
            accept.IsDefault = true;
            accept.Margin = new Thickness(0);
            if (isDelete) { accept.Background = Theme.Danger; accept.BorderBrush = Theme.Danger; }
            reject.Click += (s, e) => { Approved = false; Close(); };
            accept.Click += (s, e) => { Approved = true; Close(); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            DockPanel.SetDock(buttons, Dock.Right);
            footer.Children.Add(buttons);
            var keys = Theme.Text("Enter = " + (isDelete ? "xóa" : "áp dụng") + " · Esc = từ chối", 11.5, false, true);
            keys.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(keys);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // Diff: số dòng + nền tint xanh/đỏ theo dòng
            var text = new TextBlock
            {
                FontFamily = Theme.CodeFont,
                FontSize = 12,
                LineHeight = 17,
                TextWrapping = TextWrapping.NoWrap,
                Padding = new Thickness(10, 8, 10, 8)
            };
            Theme.Fg(text, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            string[] lines = (body ?? "").Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                var gutter = new Run((i + 1).ToString().PadLeft(4) + "  ") { Foreground = Brushes.Gray };
                gutter.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0x80, 0x80, 0x80));
                text.Inlines.Add(gutter);
                var run = new Run(line.Length == 0 ? " " : line);
                if (line.StartsWith("+") && !line.StartsWith("+++"))
                {
                    run.Foreground = Theme.Success;
                    run.Background = Theme.DiffAddBg;
                }
                else if (line.StartsWith("-") && !line.StartsWith("---"))
                {
                    run.Foreground = Theme.Danger;
                    run.Background = Theme.DiffDelBg;
                }
                else if (line.StartsWith("@@"))
                {
                    run.Foreground = Theme.Accent;
                    run.FontWeight = FontWeights.SemiBold;
                }
                text.Inlines.Add(run);
                if (i < lines.Length - 1) text.Inlines.Add(new LineBreak());
            }
            var card = Theme.Card();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(0);
            card.Child = new ScrollViewer
            {
                Content = text,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            root.Children.Add(card);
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
