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
        public bool AlwaysApprove { get; private set; }

        private static string KindLabel(ChangeKind kind)
        {
            switch (kind)
            {
                case ChangeKind.EditFile: return "Sửa file";
                case ChangeKind.CreateFile: return "Tạo file";
                case ChangeKind.DeleteFile: return "Xóa file";
                case ChangeKind.Terminal: return "Chạy lệnh";
                case ChangeKind.BuildTest: return "Build / test";
                case ChangeKind.Git: return "Git";
                default: return "Thay đổi";
            }
        }

        public ApprovalDialog(string toolName, string description, FileChange change, ChangeKind kind)
        {
            bool isDelete = change != null && change.Deleted;
            // Git nguy hiểm (force push/reset --hard/clean...): mô tả bắt đầu
            // "NGUY HIỂM:" do lõi git gắn — hộp duyệt đỏ, Enter = từ chối,
            // không cho tick tự duyệt loại này.
            bool gitDangerous = kind == ChangeKind.Git && description != null &&
                                description.StartsWith("NGUY HIỂM:");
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
            header.Children.Add(Theme.RoleHeader("AI cần xác nhận — " + KindLabel(kind),
                kind == ChangeKind.DeleteFile || kind == ChangeKind.Terminal || gitDangerous ? Theme.Danger : Theme.AccentGradient));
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
            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var always = Theme.Check(
                "Tự duyệt loại này từ nay (" + KindLabel(kind) + ") — đổi lại trong Cài đặt > Quyền agent", false);
            always.Margin = new Thickness(2, 0, 0, 10);
            if (gitDangerous)
            {
                // Nguy hiểm luôn hỏi từng lần: ẩn tick tự duyệt, thay bằng cảnh báo.
                var warn = Theme.Text("Thao tác git nguy hiểm luôn hỏi từng lần, tick tự duyệt Git không áp dụng cho thao tác này.", 12, true);
                warn.Foreground = Theme.Danger;
                warn.Margin = new Thickness(2, 0, 0, 10);
                footer.Children.Add(warn);
            }
            else footer.Children.Add(always);
            var footerRow = new DockPanel();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            bool dangerous = isDelete || toolName == "run_terminal" || gitDangerous;
            var reject = Theme.Button("Từ chối");
            reject.IsCancel = true;
            reject.IsDefault = dangerous; // Enter không được duyệt xóa/chạy lệnh
            var accept = Theme.Button(isDelete ? "Xóa file" : toolName == "run_terminal" ? "Chạy lệnh"
                : gitDangerous ? "Vẫn thực hiện" : kind == ChangeKind.Git ? "Thực hiện git" : "Áp dụng", true);
            accept.IsDefault = !dangerous;
            accept.Margin = new Thickness(0);
            if (isDelete || gitDangerous) { accept.Background = Theme.Danger; accept.BorderBrush = Theme.Danger; }
            reject.Padding = new Thickness(16, 7, 16, 8);
            accept.Padding = new Thickness(18, 7, 18, 8);
            reject.Click += (s, e) => { Approved = false; Close(); };
            accept.Click += (s, e) => { Approved = true; AlwaysApprove = !gitDangerous && always.IsChecked == true; Close(); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            DockPanel.SetDock(buttons, Dock.Right);
            footerRow.Children.Add(buttons);
            var keys = Theme.Text(dangerous ? "Bấm nút để xác nhận · Enter/Esc = từ chối" : "Enter = áp dụng · Esc = từ chối", 11.5, false, true);
            keys.VerticalAlignment = VerticalAlignment.Center;
            keys.Margin = new Thickness(0, 0, 10, 0);
            footerRow.Children.Add(keys);
            footer.Children.Add(footerRow);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // Nội dung diff (nền tint xanh/đỏ) hoặc mô tả lệnh — chọn/copy
            // từng đoạn được như text thường (kéo dê + Ctrl+C), chuột phải
            // có Sao chép đoạn chọn / Sao chép toàn bộ.
            var text = Theme.SelectableText(12, Theme.CodeFont, 17);
            text.Padding = new Thickness(10, 8, 10, 8);
            text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            text.HorizontalScrollBarVisibility = hasDiff ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            string shownBody = body.Length > 60000 ? body.Substring(0, 60000) + "\n…(diff quá dài, đã cắt phần hiển thị; thống kê +/− ở trên là của toàn bộ diff)" : body;
            var para = Theme.Para(12);
            para.LineHeight = 17;
            if (hasDiff)
            {
                Theme.RenderDiffLines(para.Inlines, shownBody, false);
                int longest = 0;
                foreach (string line in shownBody.Replace("\r\n", "\n").Split('\n'))
                    if (line.Length > longest) longest = line.Length;
                text.Document.PageWidth = Math.Min(24000, longest * 12 * 0.62 + 32);
            }
            else para.Inlines.Add(new Run(shownBody));
            text.Document.Blocks.Add(para);
            text.ContextMenu = Theme.SelectionCopyMenu(text, () => body, "Sao chép toàn bộ diff");

            var card = Theme.Card();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(0);
            card.Background = Theme.CodeBrush;
            card.CornerRadius = new CornerRadius(10);
            card.ContextMenu = Theme.CopyMenu(() => body);
            card.Child = text;
            root.Children.Add(card);
            Content = root;
        }

        public static ApprovalDialog Ask(string toolName, string description, FileChange change, ChangeKind kind)
        {
            var dlg = new ApprovalDialog(toolName, description, change, kind);
            var owner = Application.Current != null ? Application.Current.MainWindow : null;
            if (owner != null && owner.IsLoaded)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            dlg.ShowDialog();
            return dlg;
        }
    }

    internal class UiApprovalHandler : IApprovalHandler
    {
        private readonly AiSettings _settings;
        private readonly Storage _storage;

        public UiApprovalHandler() { }

        public UiApprovalHandler(AiSettings settings, Storage storage)
        {
            _settings = settings;
            _storage = storage;
        }

        public bool Approve(string toolName, string description, FileChange change, ChangeKind kind)
        {
            ApprovalDialog dlg;
            if (ThreadHelper.CheckAccess())
                dlg = ApprovalDialog.Ask(toolName, description, change, kind);
            else
                dlg = ThreadHelper.JoinableTaskFactory.Run(async () =>
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    return ApprovalDialog.Ask(toolName, description, change, kind);
                });
            // Tick "tự duyệt loại này từ nay": bật tick tương ứng, preset thành
            // Custom (giữ nguyên các tick khác), lưu settings ngay.
            if (dlg.Approved && dlg.AlwaysApprove && _settings != null)
            {
                switch (kind)
                {
                    case ChangeKind.EditFile: _settings.AutoApproveEditFile = true; break;
                    case ChangeKind.CreateFile: _settings.AutoApproveCreateFile = true; break;
                    case ChangeKind.DeleteFile: _settings.AutoApproveDeleteFile = true; break;
                    case ChangeKind.Terminal: _settings.AutoApproveTerminal = true; break;
                    case ChangeKind.BuildTest: _settings.AutoApproveBuildTest = true; break;
                    case ChangeKind.Git: _settings.AutoApproveGit = true; break;
                }
                _settings.Approval = ApprovalMode.Custom;
                try { if (_storage != null) _storage.SaveSettings(_settings); } catch { }
            }
            return dlg.Approved;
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
            header.Children.Add(Theme.RoleHeader("AI gợi ý — chọn một phương án", Theme.AccentGradient));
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
                    Background = Theme.AccentGradient,
                    CornerRadius = new CornerRadius(10),
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = (i + 1).ToString(),
                        FontFamily = Theme.UiFont,
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = System.Windows.Media.Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                labelRow.Children.Add(num);
                var label = Theme.Text(opt.Label ?? "", 13, true);
                label.VerticalAlignment = VerticalAlignment.Center;
                labelRow.Children.Add(label);
                if ((opt.Label ?? "").IndexOf("khuyến nghị", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    labelRow.Children.Add(new Border
                    {
                        Background = Theme.AccentSoftBg,
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(7, 1, 7, 2),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = "Khuyến nghị",
                            FontFamily = Theme.UiFont,
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.Accent
                        }
                    });
                }
                content.Children.Add(labelRow);
                if (!string.IsNullOrEmpty(opt.Description))
                {
                    var desc = Theme.Text(opt.Description, 11.5, false, true);
                    desc.Margin = new Thickness(31, 3, 0, 0);
                    content.Children.Add(desc);
                }
                var btn = Theme.Button("");
                btn.Content = content;
                btn.Background = Theme.SurfaceBrush;
                btn.BorderBrush = Theme.BorderSoftBrush;
                btn.HorizontalContentAlignment = HorizontalAlignment.Left;
                btn.Padding = new Thickness(12, 10, 12, 11);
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
