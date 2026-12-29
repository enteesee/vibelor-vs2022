using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using IndustrialAI.Core;

namespace IndustrialAI.VS2022
{
    /// <summary>Tool window chat/agent: streaming, tool card, diff, duyệt, token, lịch sử.
    /// Giao diện gọn hiện đại, theo theme sáng/tối của Visual Studio.</summary>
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
        private TextBlock _status, _tokenLabel;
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

            // Header
            var header = new DockPanel { Margin = new Thickness(8, 6, 8, 4) };
            var title = Theme.Text("Industrial AI", 14, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);
            var headerRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var historyBtn = Theme.Button("Lịch sử");
            historyBtn.Click += (s, e) => ShowHistory();
            var undoBtn = Theme.Button("Undo");
            undoBtn.ToolTip = "Hoàn tác thay đổi file gần nhất của agent";
            undoBtn.Click += (s, e) => Undo();
            var newBtn = Theme.Button("Chat mới");
            newBtn.Click += (s, e) => NewChat();
            var settingsBtn = Theme.Button("Cài đặt");
            settingsBtn.Click += (s, e) => OpenSettings();
            headerRight.Children.Add(historyBtn);
            headerRight.Children.Add(undoBtn);
            headerRight.Children.Add(newBtn);
            headerRight.Children.Add(settingsBtn);
            DockPanel.SetDock(headerRight, Dock.Right);
            header.Children.Add(headerRight);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Mode + approval + token
            var toolbar = new DockPanel { Margin = new Thickness(8, 0, 8, 4) };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            _modeCombo = Theme.Combo(new[] { "Agent", "Chat", "Plan" }, _settings.Mode == AgentMode.Chat ? 1 : _settings.Mode == AgentMode.Plan ? 2 : 0);
            _modeCombo.ToolTip = "Agent: tự sửa/build/test. Chat: hỏi đáp. Plan: chỉ lập kế hoạch.";
            _modeCombo.SelectionChanged += (s, e) =>
            {
                _settings.Mode = _modeCombo.SelectedIndex == 1 ? AgentMode.Chat : _modeCombo.SelectedIndex == 2 ? AgentMode.Plan : AgentMode.Agent;
                _storage.SaveSettings(_settings);
            };
            _approvalCombo = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto" }, (int)_settings.Approval);
            _approvalCombo.ToolTip = "Ask: duyệt từng thay đổi. AutoEdit: tự sửa file. FullAuto: tự làm hết.";
            _approvalCombo.SelectionChanged += (s, e) =>
            {
                _settings.Approval = (ApprovalMode)_approvalCombo.SelectedIndex;
                _storage.SaveSettings(_settings);
            };
            left.Children.Add(_modeCombo);
            left.Children.Add(_approvalCombo);
            toolbar.Children.Add(left);
            _tokenLabel = Theme.Text("", 11.5, false, true);
            _tokenLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _tokenLabel.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_tokenLabel, Dock.Right);
            toolbar.Children.Add(_tokenLabel);
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);

            // Status
            _status = Theme.Text("", 11.5, false, true);
            _status.Margin = new Thickness(10, 0, 10, 4);
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);

            // Input
            var inputBar = new DockPanel { Margin = new Thickness(8, 4, 8, 8) };
            _sendBtn = Theme.Button("Gửi", true);
            _sendBtn.Margin = new Thickness(6, 0, 0, 0);
            _sendBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _sendBtn.Click += async (s, e) => await SendAsync();
            _stopBtn = Theme.Button("Dừng");
            _stopBtn.Margin = new Thickness(6, 0, 0, 0);
            _stopBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _stopBtn.Visibility = Visibility.Collapsed;
            _stopBtn.Click += (s, e) => { if (_cts != null) _cts.Cancel(); };
            DockPanel.SetDock(_sendBtn, Dock.Right);
            DockPanel.SetDock(_stopBtn, Dock.Right);
            inputBar.Children.Add(_sendBtn);
            inputBar.Children.Add(_stopBtn);
            _input = Theme.Input(true);
            _input.MinHeight = 44;
            _input.MaxHeight = 140;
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
            DockPanel.SetDock(inputBar, Dock.Bottom);
            root.Children.Add(inputBar);

            // Messages
            _messages = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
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

        private void ShowWelcome()
        {
            AddSystemCard(
                "Sẵn sàng vibe code A-Z trong Visual Studio 2022.\n" +
                "• Agent: tự đọc/sửa/tạo file, build, test, sửa lỗi tới khi xong (duyệt diff theo chế độ Ask/AutoEdit/FullAuto).\n" +
                "• Chat: hỏi đáp, giải thích code. Plan: lập kế hoạch trước khi làm.\n" +
                "• @duong/dan/file để đính kèm file. Bôi đen code rồi chuột phải: Giải thích / Sửa lỗi / Refactor / Viết test.\n" +
                "• Chưa cấu hình API thì bấm Cài đặt, nhập Base URL + key + model (gateway nội bộ, Qwen 3.8).");
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
                AddSystemCard("Chưa có Base URL. Bấm Cài đặt để nhập API trước khi chat.");
        }

        public void OpenSettings()
        {
            var dlg = new SettingsWindow(_settings, _storage);
            dlg.ShowDialog();
            _approvalCombo.SelectedIndex = (int)_settings.Approval;
            _status.Text = "Model: " + _settings.Model + " · " + ApiClient.NormalizeBaseUrl(_settings.BaseUrl);
        }

        public void NewChat()
        {
            SaveSession();
            _agent = NewAgent();
            _sessionId = null;
            _messages.Children.Clear();
            ShowWelcome();
            UpdateTokenLabel();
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
            _status.Text = "Đang làm việc…";
            _streamingCard = null; _streamingText = null; _streamingBuffer.Clear();
            try
            {
                await Task.Run(async () =>
                {
                    await _agent.RunAsync(task, OnAgentEvent, _cts.Token);
                });
                _status.Text = "Xong.";
            }
            catch (OperationCanceledException)
            {
                _status.Text = "Đã dừng.";
                AddSystemCard("Đã dừng theo yêu cầu. Thay đổi đã áp dụng vẫn giữ, bấm Undo để hoàn tác từng file.");
            }
            catch (Exception ex)
            {
                _status.Text = "Lỗi.";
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
                        _status.Text = "Đang suy luận…";
                        break;
                    case "tool_start":
                        _streamingCard = null; _streamingText = null; _streamingBuffer.Clear();
                        AddToolCard(ev.Text, null, false);
                        _status.Text = ev.Text + "…";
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
                        _status.Text = ev.Text + "…";
                        break;
                }
            }));
        }

        private void EnsureStreamingCard()
        {
            if (_streamingCard != null) return;
            _streamingText = Theme.Text("");
            _streamingCard = Theme.Card();
            _streamingCard.Child = _streamingText;
            _messages.Children.Add(_streamingCard);
        }

        private void AddUserCard(string text)
        {
            var card = Theme.Card();
            card.Background = Theme.Accent;
            card.BorderBrush = Theme.AccentDark;
            var tb = Theme.Text(text);
            tb.Foreground = Brushes.White;
            card.Child = tb;
            card.HorizontalAlignment = HorizontalAlignment.Right;
            card.MaxWidth = 720;
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddSystemCard(string text)
        {
            var card = Theme.Card();
            card.Child = Theme.Text(text, 12.5, false, true);
            _messages.Children.Add(card);
        }

        private void AddErrorCard(string text)
        {
            var card = Theme.Card();
            card.BorderBrush = Theme.Danger;
            var tb = Theme.Text("⚠ " + text);
            tb.Foreground = Theme.Danger;
            card.Child = tb;
            _messages.Children.Add(card);
            ScrollToEnd();
        }

        private void AddToolCard(string title, string body, bool isError)
        {
            var card = Theme.Card();
            card.Padding = new Thickness(10, 6, 10, 6);
            var panel = new StackPanel();
            var head = Theme.Text((isError ? "✖ " : "⚙ ") + title, 12.5, true);
            if (isError) head.Foreground = Theme.Danger;
            panel.Children.Add(head);
            if (!string.IsNullOrEmpty(body))
            {
                var expander = new Expander { Header = "Chi tiết", FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
                Theme.Fg(expander, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                var tb = new TextBlock
                {
                    Text = body,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 320
                };
                Theme.Fg(tb, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                expander.Content = new ScrollViewer { Content = tb, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                panel.Children.Add(expander);
            }
            card.Child = panel;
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

        private void RenderMarkdown(TextBlock target, string text)
        {
            target.Inlines.Clear();
            var parts = text.Split(new[] { "```" }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                var run = new Run(parts[i]);
                if (i % 2 == 1)
                {
                    run.FontFamily = new FontFamily("Consolas");
                    run.FontSize = 12;
                }
                target.Inlines.Add(run);
            }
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
                Title = "Lịch sử chat",
                Width = 560, Height = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            Theme.ToolWindow(dlg);
            var list = new ListBox { Margin = new Thickness(10) };
            Theme.Bg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundBrushKey);
            Theme.Fg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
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
                        var card = Theme.Card();
                        var tb = Theme.Text("");
                        RenderMarkdown(tb, m.Content);
                        card.Child = tb;
                        _messages.Children.Add(card);
                    }
                }
                dlg.Close();
            };
            dlg.Content = list;
            dlg.ShowDialog();
        }

        private void UpdateTokenLabel()
        {
            var u = _agent.TotalUsage;
            _tokenLabel.Text = u.TotalTokens > 0
                ? "Token: " + u.TotalTokens.ToString("N0") + " (vào " + u.PromptTokens.ToString("N0") + " · ra " + u.CompletionTokens.ToString("N0") + ")"
                : _settings.Model;
        }

        private void ScrollToEnd()
        {
            _scroll.ScrollToEnd();
        }
    }
}
