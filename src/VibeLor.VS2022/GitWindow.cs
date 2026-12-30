using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Newtonsoft.Json.Linq;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Panel Git bấm trực tiếp: trạng thái, fetch/pull/merge/push,
    /// add/commit, branch, stash, log/diff, init/clone, thao tác nguy hiểm.
    /// Dùng CHUNG lõi tool git + hộp duyệt với agent: bấm nút là ý định,
    /// hộp duyệt hiện đúng thao tác + trạng thái repo rồi mới chạy (tick
    /// auto-approve Git thì khỏi hỏi, trừ thao tác nguy hiểm luôn hỏi).</summary>
    internal class GitWindow : Window
    {
        private readonly AiSettings _live;
        private readonly AiSettings _settings;
        private readonly ToolExecutor _tools;
        private readonly List<Button> _buttons = new List<Button>();
        private TextBlock _summary;
        private TextBlock _status;
        private RichTextBox _output;
        private string _outputText = "";
        private TextBox _remoteBox, _branchBox, _messageBox, _newBranchBox, _cloneUrlBox, _cloneDirBox;
        private ComboBox _branchCombo;
        private CheckBox _addAllCheck;

        public GitWindow(AiSettings settings, Storage storage, IHostServices host)
        {
            _live = settings;
            _settings = settings.Clone();
            _settings.Mode = AgentMode.Agent; // panel bấm tay: không bị Plan/Chat chặn, vẫn qua duyệt
            _tools = new ToolExecutor(_settings, host, new UiApprovalHandler(_live, storage));

            Title = "VibeLor — Git";
            var work = SystemParameters.WorkArea;
            Width = Math.Min(760, Math.Max(460, work.Width - 40));
            Height = Math.Min(820, Math.Max(480, work.Height - 40));
            MinWidth = 460;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var panel = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };
            scroll.Content = panel;
            Content = scroll;

            panel.Children.Add(Theme.RoleHeader("Git", Theme.AccentGradient, "qua duyệt"));
            _summary = Theme.Text("Đang đọc trạng thái repo…", 12.5, true);
            _summary.Margin = new Thickness(0, 2, 0, 2);
            panel.Children.Add(_summary);
            var hint = Theme.Hint("Mọi thao tác ghi đều qua hộp duyệt hiện đúng lệnh + trạng thái repo. " +
                "Thao tác nguy hiểm (force push, reset --hard, clean thật) luôn hỏi từng lần.");
            hint.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(hint);

            // ----- Đồng bộ remote -----
            panel.Children.Add(Section("Đồng bộ remote — pull code mới nhất / merge / push"));
            var remoteRow = Row();
            remoteRow.Children.Add(Field("Remote", _remoteBox = SmallInput("origin", 110)));
            remoteRow.Children.Add(Field("Branch", _branchBox = SmallInput("", 150)));
            panel.Children.Add(remoteRow);
            panel.Children.Add(ButtonRow(
                Btn("Fetch", () => Run("git_fetch", RemoteArgs())),
                Btn("Pull mới nhất", () => Run("git_pull", RemoteArgs("mode", "ff_only")), true),
                Btn("Pull (merge)", () => Run("git_pull", RemoteArgs("mode", "merge"))),
                Btn("Push", () => Run("git_push", RemoteArgs()), true),
                Btn("Push -u", () => Run("git_push", RemoteArgs("set_upstream", true)))));
            panel.Children.Add(Theme.Hint("Pull mới nhất = fast-forward only (an toàn): lệch lịch sử thì dừng báo rõ, không tự merge/rebase. " +
                "Để trống remote/branch = dùng upstream của branch hiện tại."));

            // ----- Commit -----
            panel.Children.Add(Section("Stage + commit"));
            _messageBox = Theme.Input();
            _messageBox.ToolTip = "Nội dung commit";
            panel.Children.Add(Field("Nội dung commit", _messageBox));
            _addAllCheck = Theme.Check("Stage mọi thay đổi trước khi commit (git add -A)", true);
            _addAllCheck.Margin = new Thickness(0, 4, 0, 4);
            panel.Children.Add(_addAllCheck);
            panel.Children.Add(ButtonRow(
                Btn("Stage tất cả", () => Run("git_add", new JObject { ["all"] = true })),
                Btn("Commit", Commit, true),
                Btn("Stash cất", () => Run("git_stash", new JObject { ["action"] = "push" })),
                Btn("Stash lấy ra", () => Run("git_stash", new JObject { ["action"] = "pop" }))));

            // ----- Branch / merge -----
            panel.Children.Add(Section("Branch + merge"));
            _branchCombo = Theme.Combo(260);
            _branchCombo.ToolTip = "Branch local + remote (bấm Làm mới để tải lại)";
            panel.Children.Add(Field("Branch", _branchCombo));
            panel.Children.Add(ButtonRow(
                Btn("Chuyển branch", () => Run("git_branch",
                    new JObject { ["action"] = "switch", ["name"] = SelectedBranch() })),
                Btn("Merge vào branch hiện tại", () => Run("git_merge",
                    new JObject { ["ref"] = SelectedBranch() }), true),
                Btn("Xóa branch", () => Run("git_branch",
                    new JObject { ["action"] = "delete", ["name"] = SelectedBranch() }))));
            var newBranchRow = Row();
            newBranchRow.Children.Add(Field("Branch mới", _newBranchBox = SmallInput("", 220)));
            panel.Children.Add(newBranchRow);
            panel.Children.Add(ButtonRow(
                Btn("Tạo + chuyển sang", () => Run("git_branch", new JObject
                {
                    ["action"] = "create",
                    ["name"] = _newBranchBox.Text.Trim(),
                    ["switch"] = true
                }))));

            // ----- Xem -----
            panel.Children.Add(Section("Xem (không cần duyệt)"));
            panel.Children.Add(ButtonRow(
                Btn("Làm mới", Refresh),
                Btn("Status", () => Run("git_status", new JObject())),
                Btn("Diff", () => Run("git_diff", new JObject())),
                Btn("Diff đã stage", () => Run("git_diff", new JObject { ["staged"] = true })),
                Btn("Log", () => Run("git_log", new JObject { ["max_count"] = 30 })),
                Btn("Remote", () => Run("git_remote", new JObject { ["action"] = "list" })),
                Btn("Tag", () => Run("git_tag", new JObject { ["action"] = "list" })),
                Btn("Stash", () => Run("git_stash", new JObject { ["action"] = "list" }))));

            // ----- Repo mới / clone -----
            panel.Children.Add(Section("Repo mới / clone"));
            panel.Children.Add(ButtonRow(
                Btn("Git init tại workspace", () => Run("git_init", new JObject { ["branch"] = "main" }))));
            var cloneRow = Row();
            cloneRow.Children.Add(Field("URL repo", _cloneUrlBox = SmallInput("", 300)));
            cloneRow.Children.Add(Field("Thư mục con", _cloneDirBox = SmallInput("", 160)));
            panel.Children.Add(cloneRow);
            panel.Children.Add(ButtonRow(
                Btn("Clone", () => Run("git_clone", new JObject
                {
                    ["url"] = _cloneUrlBox.Text.Trim(),
                    ["directory"] = _cloneDirBox.Text.Trim()
                }))));

            // ----- Nguy hiểm -----
            panel.Children.Add(Section("Nguy hiểm — luôn hỏi từng lần"));
            panel.Children.Add(ButtonRow(
                Btn("Push ép (force-with-lease)", () => Run("git_push", RemoteArgs("force", true))),
                Btn("Clean xem thử", () => Run("git_clean", new JObject { ["dry_run"] = true, ["directories"] = true })),
                Btn("Clean thật", () => Run("git_clean",
                    new JObject { ["dry_run"] = false, ["force"] = true, ["directories"] = true })),
                Btn("Reset --hard HEAD", () => Run("git_reset",
                    new JObject { ["mode"] = "hard", ["ref"] = "HEAD" }))));

            _status = Theme.Text("", 12, false, true);
            _status.Margin = new Thickness(0, 10, 0, 4);
            panel.Children.Add(_status);

            _output = Theme.SelectableText(12, Theme.CodeFont, 17);
            _output.Padding = new Thickness(10, 8, 10, 8);
            _output.Height = 230;
            _output.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _output.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _output.ContextMenu = Theme.SelectionCopyMenu(_output, () => _outputText, "Sao chép toàn bộ kết quả");
            var card = Theme.Card();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(0);
            card.Background = Theme.CodeBrush;
            card.CornerRadius = new CornerRadius(10);
            card.Child = _output;
            panel.Children.Add(card);

            Loaded += (s, e) => Refresh();
        }

        private static TextBlock Section(string text)
        {
            var t = Theme.SectionTitle(text);
            t.Margin = new Thickness(0, 14, 0, 6);
            return t;
        }

        private static WrapPanel Row()
        {
            return new WrapPanel { Orientation = Orientation.Horizontal };
        }

        private static StackPanel Field(string label, FrameworkElement input)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 12, 6) };
            var l = Theme.Text(label, 11.5, false, true);
            l.Margin = new Thickness(0, 0, 0, 3);
            stack.Children.Add(l);
            stack.Children.Add(input);
            return stack;
        }

        private static TextBox SmallInput(string text, double width)
        {
            var box = Theme.Input();
            box.Text = text;
            box.Width = width;
            return box;
        }

        private Button Btn(string text, Action onClick, bool primary = false)
        {
            var b = Theme.Button(text, primary);
            b.Margin = new Thickness(0, 0, 8, 8);
            b.Padding = new Thickness(12, 5, 12, 6);
            b.Click += (s, e) => onClick();
            _buttons.Add(b);
            return b;
        }

        private static WrapPanel ButtonRow(params Button[] buttons)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var b in buttons) row.Children.Add(b);
            return row;
        }

        private JObject RemoteArgs(string key = null, object value = null)
        {
            var args = new JObject();
            string remote = _remoteBox.Text.Trim();
            string branch = _branchBox.Text.Trim();
            if (remote.Length > 0) args["remote"] = remote;
            if (branch.Length > 0)
            {
                if (remote.Length == 0) args["remote"] = "origin";
                args["branch"] = branch;
            }
            if (key != null) args[key] = JToken.FromObject(value);
            return args;
        }

        private string SelectedBranch()
        {
            return (_branchCombo.SelectedItem as string ?? "").Trim();
        }

        private void Commit()
        {
            string message = _messageBox.Text.Trim();
            if (message.Length == 0)
            {
                SetOutput("Nhập nội dung commit trước đã.", true);
                _messageBox.Focus();
                return;
            }
            if (_addAllCheck.IsChecked == true)
            {
                Run("git_add", new JObject { ["all"] = true }, () =>
                    Run("git_commit", new JObject { ["message"] = message }));
            }
            else Run("git_commit", new JObject { ["message"] = message });
        }

        private void Refresh()
        {
            Run("git_status", new JObject(), null, true);
        }

        private void Run(string tool, JObject args, Action onSuccess = null, bool refreshBranches = false)
        {
            foreach (var b in _buttons) b.IsEnabled = false;
            _status.Text = "Đang chạy " + tool + "… (hộp duyệt hiện thì xác nhận ở đó)";
            _settings.AutoApproveGit = _live.AutoApproveGit;
            Task.Run(() =>
            {
                ToolResult result;
                try
                {
                    result = _tools.Execute(new ToolCall
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = tool,
                        ArgumentsJson = args.ToString()
                    });
                }
                catch (Exception ex)
                {
                    result = new ToolResult { IsError = true, Output = "LỖI: " + ex.Message };
                }
                string summary = "";
                List<string> branches = null;
                try { summary = _tools.GitStatusSummary(); } catch { }
                if (refreshBranches || !result.IsError)
                {
                    try
                    {
                        var list = _tools.Execute(new ToolCall
                        {
                            Id = "branches", Name = "git_branch",
                            ArgumentsJson = "{\"action\":\"list\"}"
                        });
                        if (!list.IsError) branches = ParseBranches(list.Output);
                    }
                    catch { }
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var b in _buttons) b.IsEnabled = true;
                    if (summary.Length > 0) _summary.Text = summary;
                    if (branches != null)
                    {
                        string keep = SelectedBranch();
                        _branchCombo.Items.Clear();
                        foreach (var br in branches) _branchCombo.Items.Add(br);
                        if (keep.Length > 0 && branches.Contains(keep)) _branchCombo.SelectedItem = keep;
                        else if (branches.Count > 0) _branchCombo.SelectedIndex = 0;
                    }
                    _status.Text = result.IsError ? "Lỗi — xem kết quả bên dưới." : "Xong: " + tool;
                    SetOutput(result.Output ?? "", result.IsError);
                    if (!result.IsError && onSuccess != null) onSuccess();
                }));
            });
        }

        internal static List<string> ParseBranches(string output)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(output)) return list;
            foreach (var raw in output.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("* ")) line = line.Substring(2).Trim();
                int space = line.IndexOf(' ');
                string name = space > 0 ? line.Substring(0, space) : line;
                if (name.Contains("->") || name.StartsWith("(")) continue; // detached HEAD
                if (!list.Contains(name)) list.Add(name);
            }
            return list;
        }

        private void SetOutput(string text, bool isError)
        {
            _outputText = text;
            _output.Document.Blocks.Clear();
            var para = Theme.Para(12);
            para.LineHeight = 17;
            var run = new Run(text.Length == 0 ? "(không có output)" : text);
            if (isError) run.Foreground = Theme.Danger;
            para.Inlines.Add(run);
            _output.Document.Blocks.Add(para);
        }
    }
}
