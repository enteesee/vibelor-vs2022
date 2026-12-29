using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Tool window chat/agent: streaming, tool card, diff, duyệt, token, lịch sử.
    /// Layout: header (logo + model + nút chữ) → toolbar chế độ/duyệt/token →
    /// danh sách thẻ tin nhắn → ô nhập bo góc kèm gợi ý phím tắt → dòng trạng thái.
    /// Mọi màu nền/chữ theo theme Visual Studio (xem Theme.cs).</summary>
    internal class ChatControl : UserControl
    {
        private readonly Storage _storage;
        private readonly AiSettings _settings;
        private readonly VsHost _host;
        private Agent _agent;
        private CancellationTokenSource _cts;
        private string _sessionId;

        private StackPanel _messages;
        private ScrollViewer _scroll;
        private TextBox _input;
        private Button _sendBtn, _stopBtn;
        private ComboBox _modeCombo, _approvalCombo;
        private TextBlock _status, _tokenLabel, _modelLabel;
        private Ellipse _statusDot;
        private TextBlock _streamingText;
        private Border _streamingCard;
        private readonly StringBuilder _streamingBuffer = new StringBuilder();

        public ChatControl(Storage storage, AiSettings settings, VsHost host)
        {
            _storage = storage; _settings = settings; _host = host;
            _agent = NewAgent();
            Theme.ToolWindow(this);
            Build();
            ShowWelcome();
        }

        private Agent NewAgent() { return new Agent(_settings, _host, new UiApprovalHandler()); }

        private void Build()
        {
            var root = new DockPanel();

            // ----- Header: logo + tên/model, nút chữ bên phải -----
            var header = new DockPanel { Margin = new Thickness(10, 8, 8, 2) };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(Theme.Logo());
            var titles = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(Theme.Text("VibeLor", 14, true));
            _modelLabel = Theme.Text(ModelCaption(), 11, false, true);
            titles.Children.Add(_modelLabel);
            brand.Children.Add(titles);
            header.Children.Add(brand);

            var headerRight = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            var historyBtn = Theme.GhostButton("Lịch sử");
            historyBtn.ToolTip = "Mở lại phiên chat cũ (lưu trên máy này)";
            historyBtn.Click += (s, e) => ShowHistory();
            var undoBtn = Theme.GhostButton("Undo");
            undoBtn.ToolTip = "Hoàn tác thay đổi file gần nhất của agent";
            undoBtn.Click += (s, e) => Undo();
            var newBtn = Theme.GhostButton("Chat mới");
            newBtn.ToolTip = "Bắt đầu phiên mới (phiên cũ vẫn lưu trong Lịch sử)";
            newBtn.Click += (s, e) => NewChat();
            var settingsBtn = Theme.GhostButton("Cài đặt");
            settingsBtn.ToolTip = "Base URL, API key, model, quyền agent…";
            settingsBtn.Click += (s, e) => OpenSettings();
            var checkpointBtn = Theme.Button("Checkpoint");
            checkpointBtn.ToolTip = "Khôi phục toàn bộ file về trạng thái trước lượt agent gần nhất";
            checkpointBtn.Click += (s2, e2) => RestoreCheckpoint();
            headerRight.Children.Add(historyBtn);
            headerRight.Children.Add(checkpointBtn);
            headerRight.Children.Add(undoBtn);
            headerRight.Children.Add(newBtn);
            headerRight.Children.Add(settingsBtn);
            DockPanel.SetDock(headerRight, Dock.Right);
            header.Children.Add(headerRight);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // ----- Toolbar: chế độ + duyệt + token -----
            var toolbar = new DockPanel { Margin = new Thickness(10, 4, 10, 2) };
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(ToolbarLabel("Chế độ"));
            _modeCombo = Theme.Combo(new[] { "Agent", "Chat", "Plan" },
                _settings.Mode == AgentMode.Chat ? 1 : _settings.Mode == AgentMode.Plan ? 2 : 0);
            _modeCombo.ToolTip = "Agent: tự sửa/build/test. Chat: hỏi đáp. Plan: chỉ lập kế hoạch.";
            _modeCombo.SelectionChanged += (s, e) =>
            {
                _settings.Mode = _modeCombo.SelectedIndex == 1 ? AgentMode.Chat
                    : _modeCombo.SelectedIndex == 2 ? AgentMode.Plan : AgentMode.Agent;
                _storage.SaveSettings(_settings);
            };
            left.Children.Add(_modeCombo);
            left.Children.Add(ToolbarLabel("Duyệt"));
            _approvalCombo = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto" }, (int)_settings.Approval);
            _approvalCombo.ToolTip = "Ask: duyệt từng thay đổi. AutoEdit: tự sửa file, lệnh vẫn hỏi. FullAuto: tự làm hết.";
            _approvalCombo.SelectionChanged += (s, e) =>
            {
                _settings.Approval = (ApprovalMode)_approvalCombo.SelectedIndex;
                _storage.SaveSettings(_settings);
            };
            left.Children.Add(_approvalCombo);
            toolbar.Children.Add(left);
            _tokenLabel = Theme.Text("", 11.5, false, true);
            _tokenLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _tokenLabel.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_tokenLabel, Dock.Right);
            toolbar.Children.Add(_tokenLabel);
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);

            var divider = Theme.Divider();
            divider.Margin = new Thickness(10, 4, 10, 0);
            DockPanel.SetDock(divider, Dock.Top);
            root.Children.Add(divider);

            // ----- Trạng thái (chấm màu + chữ) -----
            var statusBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(12, 2, 10, 6)
            };
            _statusDot = new Ellipse
            {
                Width = 8, Height = 8,
                Fill = Theme.Success,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            statusBar.Children.Add(_statusDot);
            _status = Theme.Text("Sẵn sàng.", 11.5, false, true);
            _status.VerticalAlignment = VerticalAlignment.Center;
            statusBar.Children.Add(_status);
            DockPanel.SetDock(statusBar, Dock.Bottom);
            root.Children.Add(statusBar);

            // ----- Ô nhập -----
            var inputCard = Theme.Card();
            inputCard.Margin = new Thickness(10, 4, 10, 2);
            inputCard.Padding = new Thickness(10, 8, 10, 8);
            var inputStack = new StackPanel();
            var inputBar = new DockPanel();
            _sendBtn = Theme.Button("Gửi", true);
            _sendBtn.Margin = new Thickness(8, 0, 0, 0);
            _sendBtn.Padding = new Thickness(16, 6, 16, 7);
            _sendBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _sendBtn.ToolTip = "Gửi yêu cầu (Enter)";
            _sendBtn.Click += async (s, e) => await SendAsync();
            _stopBtn = Theme.Button("Dừng");
            _stopBtn.Margin = new Thickness(8, 0, 0, 0);
            _stopBtn.Padding = new Thickness(16, 6, 16, 7);
            _stopBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _stopBtn.Foreground = Theme.Danger;
            _stopBtn.BorderBrush = Theme.Danger;
            _stopBtn.Visibility = Visibility.Collapsed;
            _stopBtn.ToolTip = "Dừng agent đang chạy";
            _stopBtn.Click += (s, e) => { if (_cts != null) _cts.Cancel(); };
            DockPanel.SetDock(_sendBtn, Dock.Right);
            DockPanel.SetDock(_stopBtn, Dock.Right);
            inputBar.Children.Add(_sendBtn);
            inputBar.Children.Add(_stopBtn);
            _input = Theme.Input(true);
            _input.MinHeight = 44;
            _input.MaxHeight = 140;
            _input.BorderThickness = new Thickness(0);
            _input.Background = Brushes.Transparent;
            _input.ToolTip = "Nhập yêu cầu. Enter gửi, Shift+Enter xuống dòng. @duong/dan/file để đính kèm file.";
            _input.PreviewKeyDown += async (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    e.Handled = true;
                    await SendAsync();
                }
            };
            inputBar.Children.Add(_input);
            inputStack.Children.Add(inputBar);
            var hint = Theme.Text("Enter gửi · Shift+Enter xuống dòng · @duong/dan/file đính kèm file · Ctrl+Alt+I mở VibeLor",
                11, false, true);
            hint.Margin = new Thickness(2, 6, 0, 0);
            inputStack.Children.Add(hint);
            inputCard.Child = inputStack;
            DockPanel.SetDock(inputCard, Dock.Bottom);
            root.Children.Add(inputCard);

            // ----- Tin nhắn -----
            _messages = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _messages
            };
            root.Children.Add(_scroll);
            Content = root;
            UpdateTokenLabel();
        }

        private static TextBlock ToolbarLabel(string text)
        {
            var tb = Theme.Text(text, 11.5, false, true);
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.Margin = new Thickness(0, 0, 5, 0);
            return tb;
        }

        private string ModelCaption()
        {
            return string.IsNullOrWhiteSpace(_settings.BaseUrl)
                ? "Chưa cấu hình API — bấm Cài đặt"
                : _settings.Model + " · " + ApiClient.NormalizeBaseUrl(_settings.BaseUrl);
        }

        private void SetStatus(string text, Brush dot)
        {
            _status.Text = text;
            _statusDot.Fill = dot;
        }

        private void ShowWelcome()
        {
            var card = Theme.Card();
            var panel = new StackPanel();
            panel.Children.Add(Theme.RoleHeader("VibeLor", Theme.Accent));
            panel.Children.Add(Theme.Text("Sẵn sàng vibe code A-Z trong Visual Studio 2022.", 13, true));
            var body = Theme.Text(
                "Agent tự đọc/sửa/tạo file, build, test, sửa lỗi tới khi xong — duyệt diff theo Ask/AutoEdit/FullAuto.\n" +
                "Chat để hỏi đáp, Plan để lập kế hoạch trước. Bôi đen code rồi chuột phải: Giải thích / Sửa lỗi / Refactor / Viết test.",
                12.5, false, true);
            body.Margin = new Thickness(0, 4, 0, 10);
            panel.Children.Add(body);

            var chips = new WrapPanel();
            foreach (var suggestion in new[]
            {
                "Giải thích solution này giúp tôi",
                "Build solution, tìm và sửa lỗi nếu có",
                "Viết test cho file đang mở",
                "Refactor file đang mở, giữ nguyên hành vi"
            })
            {
                var chip = Theme.Chip(suggestion);
                chip.Click += (s, e) =>
                {
                    _input.Text = suggestion;
                    _input.Focus();
                    _input.CaretIndex = _input.Text.Length;
                };
                chips.Children.Add(chip);
            }
            panel.Children.Add(chips);
            card.Child = panel;
            _messages.Children.Add(card);

            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
                AddSystemCard("Chưa có Base URL. Bấm Cài đặt để nhập API (gateway nội bộ, Qwen 3.8) trước khi chat.");
        }

        public void OpenSettings()
        {
            var dlg = new SettingsWindow(_settings, _storage);
            dlg.ShowDialog();
            _approvalCombo.SelectedIndex = (int)_settings.Approval;
            _modelLabel.Text = ModelCaption();
            SetStatus("Model: " + _settings.Model + " · " + ApiClient.NormalizeBaseUrl(_settings.BaseUrl), Theme.Success);
        }

        public void NewChat()
        {
            SaveSession();
            _agent = NewAgent();
            _sessionId = null;
            _messages.Children.Clear();
            ShowWelcome();
            UpdateTokenLabel();
            SetStatus("Sẵn sàng.", Theme.Success);
        }

        public async Task SendPromptAsync(string prompt)
        {
            _input.Text = prompt;
            await SendAsync();
        }

        private async Task SendAsync()
        {
            string task = _input.Text.Trim();
            if (task.Length == 0 || _cts != null) return;
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl) || string.IsNullOrWhiteSpace(_settings.Model))
            {
                AddSystemCard("Chưa cấu hình API. Mở Cài đặt, nhập Base URL + API key + model rồi thử lại.");
                OpenSettings();
                return;
            }
            _input.Text = "";
            AddUserCard(task);
            _cts = new CancellationTokenSource();
            _sendBtn.Visibility = Visibility.Collapsed;
            _stopBtn.Visibility = Visibility.Visible;
            SetStatus("Đang làm việc…", Theme.Accent);
            _streamingCard = null; _streamingText = null; _streamingBuffer.Clear();
            try
            {
                await Task.Run(async () =>
                {
                    await _agent.RunAsync(task, OnAgentEvent, _cts.Token);
                });
                SetStatus("Xong.", Theme.Success);
            }
            catch (OperationCanceledException)
            {
                SetStatus("Đã dừng.", Theme.Warning);
                AddSystemCard("Đã dừng theo yêu cầu. Thay đổi đã áp dụng vẫn giữ, bấm Undo để hoàn tác từng file.");
            }
            catch (Exception ex)
            {
                SetStatus("Lỗi.", Theme.Danger);
                AddErrorCard(ex.Message);
            }
            finally
            {
                _cts.Dispose(); _cts = null;
                _sendBtn.Visibility = Visibility.Visible;
                _stopBtn.Visibility = Visibility.Collapsed;
                SaveSession();
                UpdateTokenLabel();
                ScrollToEnd();
            }
        }

        private void OnAgentEvent(AgentEvent ev)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                switch (ev.Kind)
                {
                    case "text":
                        EnsureStreamingCard();
                        _streamingBuffer.Append(ev.Text);
                        RenderMarkdown(_streamingText, _streamingBuffer.ToString());
                        ScrollToEnd();
                        break;
                    case "reasoning":
                        SetStatus("Đang suy luận…", Theme.Accent);
                        break;
                    case "tool_start":
                        _streamingCard = null; _streamingText = null; _streamingBuffer.Clear();
                        AddToolCard(ev.Text, null, false);
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                    case "tool_result":
                        AddToolResult(ev.Result);
                        break;
                    case "usage":
                        UpdateTokenLabel();
                        break;
                    case "error":
                        AddErrorCard(ev.Text);
                        break;
                    case "step":
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                }
            }));
        }

        private void EnsureStreamingCard()
        {
            if (_streamingCard != null) return;
            var panel = new StackPanel();
            panel.Children.Add(Theme.RoleHeader("VibeLor", Theme.Accent));
            _streamingText = Theme.Text("");
            panel.Children.Add(_streamingText);
            _streamingCard = Theme.Card();
            _streamingCard.Child = panel;
            _messages.Children.Add(_streamingCard);
        }

        private void AddUserCard(string text)
        {
            var card = Theme.Card();
            card.Background = Theme.Accent;
            card.BorderBrush = Theme.AccentDark;
            card.CornerRadius = new CornerRadius(12, 12, 3, 12);
            var panel = new StackPanel();
            var role = Theme.Text("BẠN", 10.5, true);
            role.Foreground = Brushes.White;
            role.Opacity = 0.85;
            role.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(role);
            var tb = Theme.Text(text);
            tb.Foreground = Brushes.White;
            panel.Children.Add(tb);
            card.Child = panel;
            card.HorizontalAlignment = HorizontalAlignment.Right;
            card.MaxWidth = 720;
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddSystemCard(string text)
        {
            var card = Theme.AccentCard(Theme.Warning);
            Theme.SetAccentCardContent(card, Theme.Text(text, 12.5, false, true));
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddErrorCard(string text)
        {
            var card = Theme.AccentCard(Theme.Danger);
            var tb = Theme.Text("⚠ " + text);
            tb.Foreground = Theme.Danger;
            Theme.SetAccentCardContent(card, tb);
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddToolCard(string title, string body, bool isError)
        {
            var card = Theme.AccentCard(isError ? Theme.Danger : Theme.Accent);
            var panel = new StackPanel();
            var head = Theme.Text((isError ? "✖ " : "⚙ ") + title, 12.5, true);
            if (isError) head.Foreground = Theme.Danger;
            panel.Children.Add(head);
            if (!string.IsNullOrEmpty(body))
            {
                var expander = new Expander
                {
                    Header = "Chi tiết",
                    FontSize = 11.5,
                    FontFamily = Theme.UiFont,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                Theme.Fg(expander, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                var tb = new TextBlock
                {
                    Text = body,
                    FontFamily = Theme.CodeFont,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 16
                };
                Theme.Fg(tb, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                expander.Content = new ScrollViewer
                {
                    Content = tb,
                    MaxHeight = 320,
                    Margin = new Thickness(0, 4, 0, 0),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                panel.Children.Add(expander);
            }
            Theme.SetAccentCardContent(card, panel);
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddToolResult(ToolResult result)
        {
            if (result == null) return;
            string title = result.IsError ? "Lỗi tool" : "Kết quả";
            if (result.Change != null)
                title = (result.Change.Deleted ? "Đã xóa " : "Đã sửa ") + result.Change.Path;
            string body = result.Change != null ? result.Change.Diff : result.Output;
            AddToolCard(title, body, result.IsError);
        }

        /// <summary>Markdown nhẹ cho streaming: khối ```code```, **đậm**, `code` nội dòng,
        /// dòng bắt đầu # là tiêu đề. Đủ đọc, không cần thư viện ngoài.</summary>
        private void RenderMarkdown(TextBlock target, string text)
        {
            target.Inlines.Clear();
            var parts = text.Split(new[] { "```" }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                if (i % 2 == 1)
                {
                    // Bỏ dòng ngôn ngữ đầu khối code (```csharp).
                    string code = parts[i];
                    int nl = code.IndexOf('\n');
                    if (nl > 0 && code.Substring(0, nl).Trim().IndexOf(' ') < 0)
                        code = code.Substring(nl + 1);
                    var run = new Run(code.TrimEnd('\n') + "\n")
                    {
                        FontFamily = Theme.CodeFont,
                        FontSize = 12
                    };
                    target.Inlines.Add(run);
                }
                else
                {
                    AddInlineMarkdown(target, parts[i]);
                }
            }
        }

        private void AddInlineMarkdown(TextBlock target, string text)
        {
            foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine;
                bool heading = line.StartsWith("#");
                if (heading) line = line.TrimStart('#').Trim();
                AddBoldAndCode(target, line, heading);
                target.Inlines.Add(new LineBreak());
            }
            // Bỏ LineBreak thừa cuối đoạn.
            if (target.Inlines.Count > 0)
            {
                var last = target.Inlines.LastInline;
                if (last is LineBreak) target.Inlines.Remove(last);
            }
        }

        private void AddBoldAndCode(TextBlock target, string line, bool heading)
        {
            int pos = 0;
            while (pos < line.Length)
            {
                int boldAt = line.IndexOf("**", pos, StringComparison.Ordinal);
                int codeAt = line.IndexOf('`', pos);
                int next = -1;
                bool isBold = false;
                if (boldAt >= 0 && (codeAt < 0 || boldAt < codeAt)) { next = boldAt; isBold = true; }
                else if (codeAt >= 0) { next = codeAt; }
                if (next < 0)
                {
                    target.Inlines.Add(MakeRun(line.Substring(pos), heading, false, false));
                    return;
                }
                if (next > pos)
                    target.Inlines.Add(MakeRun(line.Substring(pos, next - pos), heading, false, false));
                if (isBold)
                {
                    int end = line.IndexOf("**", next + 2, StringComparison.Ordinal);
                    if (end < 0) { target.Inlines.Add(MakeRun(line.Substring(next), heading, false, false)); return; }
                    target.Inlines.Add(MakeRun(line.Substring(next + 2, end - next - 2), heading, true, false));
                    pos = end + 2;
                }
                else
                {
                    int end = line.IndexOf('`', next + 1);
                    if (end < 0) { target.Inlines.Add(MakeRun(line.Substring(next), heading, false, false)); return; }
                    target.Inlines.Add(MakeRun(line.Substring(next + 1, end - next - 1), heading, false, true));
                    pos = end + 1;
                }
            }
        }

        private static Run MakeRun(string text, bool heading, bool bold, bool code)
        {
            var run = new Run(text);
            if (heading) { run.FontWeight = FontWeights.SemiBold; run.FontSize = 13.5; }
            if (bold) run.FontWeight = FontWeights.SemiBold;
            if (code) { run.FontFamily = Theme.CodeFont; run.FontSize = 12; run.Background = Theme.AccentSoftBg; }
            return run;
        }

        private void Undo()
        {
            try
            {
                _agent.Tools.UndoLastChange();
                AddSystemCard("Đã hoàn tác thay đổi file gần nhất.");
            }
            catch (Exception ex) { AddErrorCard(ex.Message); }
        }

        private void RestoreCheckpoint()
        {
            try
            {
                var restored = _agent.Tools.Checkpoints.Restore();
                AddSystemCard("Đã khôi phục checkpoint: " + string.Join(", ", restored) + ".");
            }
            catch (Exception ex) { AddErrorCard(ex.Message); }
        }

        private void SaveSession()
        {
            try
            {
                if (_agent.History.Count > 1)
                    _sessionId = _storage.SaveSession(_sessionId, _agent.History);
            }
            catch { }
        }

        private void ShowHistory()
        {
            var sessions = _storage.ListSessions();
            if (sessions.Count == 0) { AddSystemCard("Chưa có lịch sử chat."); return; }
            var dlg = new Window
            {
                Title = "VibeLor — Lịch sử chat",
                Width = 560, Height = 500,
                MinWidth = 380, MinHeight = 320,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            Theme.ToolWindow(dlg);
            var root = new DockPanel { Margin = new Thickness(12) };
            var title = Theme.SectionTitle("Lịch sử chat");
            DockPanel.SetDock(title, Dock.Top);
            root.Children.Add(title);
            var hint = Theme.Hint("Nhấp đúp để mở lại phiên. Lịch sử chỉ lưu trên máy này.");
            DockPanel.SetDock(hint, Dock.Top);
            root.Children.Add(hint);
            var list = new ListBox { FontFamily = Theme.UiFont, FontSize = 12.5, BorderThickness = new Thickness(1) };
            Theme.Bg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundBrushKey);
            Theme.Fg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            Theme.BorderBrush(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
            foreach (var s in sessions)
                list.Items.Add(s.Updated.ToString("dd/MM HH:mm") + "  ·  " + s.Title);
            list.MouseDoubleClick += (sender, e) =>
            {
                int idx = list.SelectedIndex;
                if (idx < 0) return;
                var session = sessions[idx];
                _agent = NewAgent();
                _agent.History.AddRange(_storage.LoadSession(session.Id));
                _sessionId = session.Id;
                _messages.Children.Clear();
                foreach (var m in _agent.History)
                {
                    if (m.Role == "user") AddUserCard(ToolExecutor.Truncate(m.Content, 2000));
                    else if (m.Role == "assistant" && !string.IsNullOrEmpty(m.Content))
                    {
                        var panel = new StackPanel();
                        panel.Children.Add(Theme.RoleHeader("VibeLor", Theme.Accent));
                        var tb = Theme.Text("");
                        RenderMarkdown(tb, m.Content);
                        panel.Children.Add(tb);
                        var card = Theme.Card();
                        card.Child = panel;
                        _messages.Children.Add(card);
                    }
                }
                UpdateTokenLabel();
                dlg.Close();
            };
            root.Children.Add(list);
            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void UpdateTokenLabel()
        {
            var u = _agent.TotalUsage;
            _tokenLabel.Text = u.TotalTokens > 0
                ? "Token: " + u.TotalTokens.ToString("N0") + " (vào " + u.PromptTokens.ToString("N0")
                    + " · ra " + u.CompletionTokens.ToString("N0") + ")"
                : "";
        }

        private void ScrollToEnd()
        {
            _scroll.ScrollToEnd();
        }
    }
}
