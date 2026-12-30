using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.VisualStudio.Shell;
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
            bool hasDiff = change != null && !string.IsNullOrEmpty(change.Diff);
            Title = "VibeLor — Duyệt thay đổi";
            var work = SystemParameters.WorkArea;
            Width = Math.Min(880, Math.Max(420, work.Width - 40));
            Height = Math.Min(580, Math.Max(320, work.Height - 40));
            MinWidth = 420;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);

            var root = new DockPanel { Margin = new Thickness(14, 12, 14, 14) };

            // Header: Grid 2 cột (* + Auto) để mô tả dài tự xuống dòng, không đẩy chip tool ra khỏi khung
            var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = Theme.Text(description ?? "", 14, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(title, 0);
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
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = toolName,
                        FontFamily = Theme.CodeFont,
                        FontSize = 11.5,
                        Foreground = Theme.Accent
                    }
                };
                Grid.SetColumn(chip, 1);
                titleRow.Children.Add(chip);
            }
            header.Children.Add(titleRow);

            string body = hasDiff ? change.Diff : (description ?? "");
            int added, removed;
            Theme.CountDiffStats(hasDiff ? body : "", out added, out removed);

            // WrapPanel để đường dẫn dài không cắt mất thống kê +thêm/-bớt và cảnh báo xóa
            var meta = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            if (change != null && !string.IsNullOrEmpty(change.Path))
            {
                var path = Theme.Text(change.Path, 12, false, true);
                path.FontFamily = Theme.CodeFont;
                path.Margin = new Thickness(0, 0, 10, 2);
                meta.Children.Add(path);
            }
            if (added > 0 || removed > 0)
            {
                var stats = new TextBlock
                {
                    FontSize = 12,
                    FontFamily = Theme.UiFont,
                    Margin = new Thickness(0, 0, 10, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                stats.Inlines.Add(new Run("+" + added) { Foreground = Theme.Success, FontWeight = FontWeights.SemiBold });
                stats.Inlines.Add(new Run("  −" + removed) { Foreground = Theme.Danger, FontWeight = FontWeights.SemiBold });
                meta.Children.Add(stats);
            }
            if (isDelete)
            {
                var warn = Theme.Text("File sẽ bị xóa — vẫn hoàn tác được bằng Undo.", 12, true);
                warn.Foreground = Theme.Danger;
                warn.Margin = new Thickness(0, 0, 0, 2);
                meta.Children.Add(warn);
            }
            if (meta.Children.Count > 0) header.Children.Add(meta);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Footer: gợi ý phím + nút
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            bool dangerous = isDelete || toolName == "run_terminal";
            var reject = Theme.Button("Từ chối");
            reject.IsCancel = true;
            reject.IsDefault = dangerous; // Enter không được duyệt xóa/chạy lệnh
            var accept = Theme.Button(isDelete ? "Xóa file" : toolName == "run_terminal" ? "Chạy lệnh" : "Áp dụng", true);
            accept.IsDefault = !dangerous;
            accept.Margin = new Thickness(0);
            if (isDelete) { accept.Background = Theme.Danger; accept.BorderBrush = Theme.Danger; }
            reject.Click += (s, e) => { Approved = false; Close(); };
            accept.Click += (s, e) => { Approved = true; Close(); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            DockPanel.SetDock(buttons, Dock.Right);
            footer.Children.Add(buttons);
            var keys = Theme.Text(dangerous ? "Bấm nút để xác nhận · Enter/Esc = từ chối" : "Enter = áp dụng · Esc = từ chối", 11.5, false, true);
            keys.VerticalAlignment = VerticalAlignment.Center;
            keys.Margin = new Thickness(0, 0, 10, 0);
            footer.Children.Add(keys);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // Nội dung diff (có số dòng + nền tint xanh/đỏ) hoặc mô tả lệnh (xuống dòng để dễ đọc)
            var text = new TextBlock
            {
                FontFamily = Theme.CodeFont,
                FontSize = 12,
                LineHeight = 17,
                TextWrapping = hasDiff ? TextWrapping.NoWrap : TextWrapping.Wrap,
                Padding = new Thickness(10, 8, 10, 8)
            };
            Theme.Fg(text, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            string shownBody = body.Length > 60000 ? body.Substring(0, 60000) + "\n…(diff quá dài, đã cắt phần hiển thị; thống kê +/− ở trên là của toàn bộ diff)" : body;
            if (hasDiff) Theme.RenderDiffLines(text, shownBody, false);
            else text.Text = shownBody;

            var card = Theme.Card();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(0);
            card.ContextMenu = Theme.CopyMenu(() => body);
            card.Child = new ScrollViewer
            {
                Content = text,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = hasDiff ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
            };
            root.Children.Add(card);
            Content = root;
        }

        public static bool Ask(string toolName, string description, FileChange change)
        {
            var dlg = new ApprovalDialog(toolName, description, change);
            var owner = Application.Current != null ? Application.Current.MainWindow : null;
            if (owner != null && owner.IsLoaded)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            dlg.ShowDialog();
            return dlg.Approved;
        }
    }

    internal class UiApprovalHandler : IApprovalHandler
    {
        public bool Approve(string toolName, string description, FileChange change)
        {
            if (ThreadHelper.CheckAccess())
                return ApprovalDialog.Ask(toolName, description, change);
            return ThreadHelper.JoinableTaskFactory.Run(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                return ApprovalDialog.Ask(toolName, description, change);
            });
        }
    }

    /// <summary>Hộp chọn phương án kiểu Cline (ask_followup_question): AI gợi ý list
    /// phương án kèm hệ quả/đánh đổi, người dùng bấm chọn một (hoặc phím số 1-6),
    /// agent thực thi đúng phương án đã chọn. Esc/Hủy = không chọn, agent dừng lại
    /// không tự làm phương án nào. Không đặt nút mặc định Enter để tránh chọn nhầm
    /// khi đang gõ chat đúng lúc hộp hiện.</summary>
    internal class ChoiceDialog : Window
    {
        public ChoiceOption Selected { get; private set; }

        public ChoiceDialog(string question, List<ChoiceOption> options)
        {
            Title = "VibeLor — Chọn phương án";
            var work = SystemParameters.WorkArea;
            Width = Math.Min(640, Math.Max(400, work.Width - 40));
            MaxHeight = Math.Max(320, work.Height - 40);
            SizeToContent = SizeToContent.Height;
            MinWidth = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);

            var root = new DockPanel { Margin = new Thickness(14, 12, 14, 14) };

            var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
            header.Children.Add(Theme.RoleHeader("AI gợi ý — chọn một phương án", Theme.Accent));
            header.Children.Add(Theme.Text(question ?? "", 13.5, true));
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var cancel = Theme.Button("Hủy — chưa chọn");
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0);
            cancel.Click += (s2, e) => { Selected = null; Close(); };
            DockPanel.SetDock(cancel, Dock.Right);
            footer.Children.Add(cancel);
            var keys = Theme.Text("Bấm phương án hoặc phím 1-" + options.Count + " · Esc = hủy", 11.5, false, true);
            keys.VerticalAlignment = VerticalAlignment.Center;
            keys.Margin = new Thickness(0, 0, 10, 0);
            footer.Children.Add(keys);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var list = new StackPanel();
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                var content = new StackPanel();
                var labelRow = new StackPanel { Orientation = Orientation.Horizontal };
                var num = new Border
                {
                    Background = Theme.AccentSoftBg,
                    BorderBrush = Theme.Accent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(7, 1, 7, 2),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = (i + 1).ToString(),
                        FontFamily = Theme.UiFont,
                        FontSize = 11.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.Accent
                    }
                };
                labelRow.Children.Add(num);
                var label = Theme.Text(opt.Label ?? "", 12.5, true);
                label.VerticalAlignment = VerticalAlignment.Center;
                labelRow.Children.Add(label);
                content.Children.Add(labelRow);
                if (!string.IsNullOrEmpty(opt.Description))
                {
                    var desc = Theme.Text(opt.Description, 11.5, false, true);
                    desc.Margin = new Thickness(32, 3, 0, 0);
                    content.Children.Add(desc);
                }
                var btn = Theme.Button("");
                btn.Content = content;
                btn.HorizontalContentAlignment = HorizontalAlignment.Left;
                btn.Padding = new Thickness(10, 8, 10, 9);
                btn.Margin = new Thickness(0, 0, 0, 8);
                btn.Click += (s2, e) => { Selected = opt; Close(); };
                list.Children.Add(btn);
            }
            root.Children.Add(new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            });
            Content = root;

            PreviewKeyDown += (s2, e) =>
            {
                int idx = -1;
                if (e.Key >= Key.D1 && e.Key <= Key.D6) idx = e.Key - Key.D1;
                else if (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad6) idx = e.Key - Key.NumPad1;
                if (idx >= 0 && idx < options.Count)
                {
                    Selected = options[idx];
                    e.Handled = true;
                    Close();
                }
            };
        }

        public static ChoiceOption Ask(string question, List<ChoiceOption> options)
        {
            var dlg = new ChoiceDialog(question, options);
            var owner = Application.Current != null ? Application.Current.MainWindow : null;
            if (owner != null && owner.IsLoaded)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            dlg.ShowDialog();
            return dlg.Selected;
        }
    }

    internal class UiChoiceHandler : IChoiceHandler
    {
        public ChoiceOption Choose(string question, List<ChoiceOption> options)
        {
            if (ThreadHelper.CheckAccess())
                return ChoiceDialog.Ask(question, options);
            return ThreadHelper.JoinableTaskFactory.Run(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                return ChoiceDialog.Ask(question, options);
            });
        }
    }
}
