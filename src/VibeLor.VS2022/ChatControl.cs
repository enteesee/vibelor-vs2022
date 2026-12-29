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
using System.Windows.Threading;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Tool window chat/agent: streaming, tool card, diff, duyệt, token, lịch sử.
    /// Layout đáp ứng cả khung hẹp (~280-360px) lẫn rộng:
    /// header (logo + model có ellipsis + hàng nút WrapPanel) → toolbar WrapPanel →
    /// danh sách thẻ tin nhắn (tự cuộn thông minh không khóa khi người dùng đọc cũ) →
    /// ô nhập bo góc có placeholder + nút Gửi/Dừng → dòng trạng thái.</summary>
    internal class ChatControl : UserControl
    {
        private readonly Storage _storage;
        private readonly AiSettings _settings;
        private readonly VsHost _host;
        private Agent _agent;
        private CancellationTokenSource _cts;
        private int _activeRunId;
        private string _sessionId;
        private bool _autoScroll = true;
        private bool _suppressToolbarSync;

        private StackPanel _messages;
        private ScrollViewer _scroll;
        private TextBox _input;
        private TextBlock _placeholder;
        private Button _sendBtn, _stopBtn, _undoBtn, _checkpointBtn;
        private ComboBox _modeCombo, _approvalCombo;
        private TextBlock _status, _tokenLabel, _modelLabel;
        private Ellipse _statusDot;
        private TextBlock _streamingText;
        private Border _streamingCard;
        private readonly StringBuilder _streamingBuffer = new StringBuilder();
        private readonly DispatcherTimer _renderTimer;
        private bool _streamDirty;

        public ChatControl(Storage storage, AiSettings settings, VsHost host)
        {
            _storage = storage;
            _settings = settings;
            _host = host;
            _agent = NewAgent();
            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _renderTimer.Tick += (s, e) => FlushStreamingRender();
            Unloaded += OnUnloaded;
            Theme.ToolWindow(this);
            Build();
            ShowWelcome();
        }

        private Agent NewAgent() { return new Agent(_settings, _host, new UiApprovalHandler()); }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _renderTimer.Stop();
        }

        private void Build()
        {
            var root = new DockPanel();

            // ----- Header: hàng 1 thương hiệu + model (ellipsis), hàng 2 nút tác vụ WrapPanel -----
            var header = new StackPanel { Margin = new Thickness(10, 8, 8, 2) };
            var brandRow = new Grid();
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var logo = Theme.Logo();
            Grid.SetColumn(logo, 0);
            brandRow.Children.Add(logo);

            var titles = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var appTitle = Theme.Text("VibeLor", 14, true);
            appTitle.TextWrapping = TextWrapping.NoWrap;
            titles.Children.Add(appTitle);
            _modelLabel = Theme.Text(ModelCaption(), 11, false, true);
            _modelLabel.TextWrapping = TextWrapping.NoWrap;
            _modelLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            _modelLabel.ToolTip = ModelCaption();
            titles.Children.Add(_modelLabel);
            Grid.SetColumn(titles, 1);
            brandRow.Children.Add(titles);
            header.Children.Add(brandRow);

            var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            var historyBtn = Theme.GhostButton("Lịch sử");
            historyBtn.ToolTip = "Mở lại phiên chat cũ (lưu trên máy này)";
            historyBtn.Click += (s, e) => ShowHistory();
            _checkpointBtn = Theme.GhostButton("Checkpoint");
            _checkpointBtn.ToolTip = "Khôi phục toàn bộ file về trạng thái trước lượt agent gần nhất";
            _checkpointBtn.Click += (s, e) => RestoreCheckpoint();
            _undoBtn = Theme.GhostButton("Undo");
            _undoBtn.ToolTip = "Hoàn tác thay đổi file gần nhất của agent";
            _undoBtn.Click += (s, e) => Undo();
            var newBtn = Theme.GhostButton("Chat mới");
            newBtn.ToolTip = "Bắt đầu phiên mới (phiên cũ vẫn lưu trong Lịch sử)";
            newBtn.Click += (s, e) => NewChat();
            var settingsBtn = Theme.GhostButton("Cài đặt");
            settingsBtn.ToolTip = "Base URL, API key, model, quyền agent…";
            settingsBtn.Click += (s, e) => OpenSettings();
            actions.Children.Add(historyBtn);
            actions.Children.Add(_checkpointBtn);
            actions.Children.Add(_undoBtn);
            actions.Children.Add(newBtn);
            actions.Children.Add(settingsBtn);
            header.Children.Add(actions);

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // ----- Toolbar: WrapPanel để tự xuống hàng gọn ở tool window hẹp (~280-360px) -----
            var toolbar = new WrapPanel { Margin = new Thickness(10, 3, 10, 2) };
            var modeGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center };
            modeGroup.Children.Add(ToolbarLabel("Chế độ"));
            _modeCombo = Theme.Combo(new[] { "Agent", "Chat", "Plan" },
                _settings.Mode == AgentMode.Chat ? 1 : _settings.Mode == AgentMode.Plan ? 2 : 0, 78);
            _modeCombo.Margin = new Thickness(0);
            _modeCombo.ToolTip = "Agent: tự sửa/build/test. Chat: hỏi đáp. Plan: chỉ lập kế hoạch.";
            _modeCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressToolbarSync || _modeCombo.SelectedIndex < 0) return;
                _settings.Mode = _modeCombo.SelectedIndex == 1 ? AgentMode.Chat
                    : _modeCombo.SelectedIndex == 2 ? AgentMode.Plan : AgentMode.Agent;
                _storage.SaveSettings(_settings);
            };
            modeGroup.Children.Add(_modeCombo);
            toolbar.Children.Add(modeGroup);

            var approvalGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 10, 2), VerticalAlignment = VerticalAlignment.Center };
            approvalGroup.Children.Add(ToolbarLabel("Duyệt"));
            _approvalCombo = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto", "Custom" },
                Math.Max(0, Math.Min(3, (int)_settings.Approval)), 96);
            _approvalCombo.Margin = new Thickness(0);
            _approvalCombo.ToolTip = "Ask: hỏi trước mọi thay đổi. AutoEdit: tự sửa/tạo file. FullAuto: tự làm hết. Custom: tick từng loại trong Cài đặt (không tick = hỏi trước từng thay đổi).";
            _approvalCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressToolbarSync || _approvalCombo.SelectedIndex < 0) return;
                _settings.ApplyApprovalPreset((ApprovalMode)_approvalCombo.SelectedIndex);
                _storage.SaveSettings(_settings);
            };
            approvalGroup.Children.Add(_approvalCombo);
            toolbar.Children.Add(approvalGroup);

            _tokenLabel = Theme.Text("", 11.5, false, true);
            _tokenLabel.VerticalAlignment = VerticalAlignment.Center;
            _tokenLabel.Margin = new Thickness(0, 4, 0, 2);
            toolbar.Children.Add(_tokenLabel);

            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);

            var divider = Theme.Divider();
            divider.Margin = new Thickness(10, 4, 10, 0);
            DockPanel.SetDock(divider, Dock.Top);
            root.Children.Add(divider);

            // ----- Trạng thái (Grid 2 cột để chữ dài không bị tràn biên phải) -----
            var statusBar = new Grid { Margin = new Thickness(12, 2, 10, 6) };
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _statusDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = Theme.Success,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(_statusDot, 0);
            statusBar.Children.Add(_statusDot);
            _status = Theme.Text("Sẵn sàng.", 11.5, false, true);
            _status.TextWrapping = TextWrapping.NoWrap;
            _status.TextTrimming = TextTrimming.CharacterEllipsis;
            _status.VerticalAlignment = VerticalAlignment.Center;
            _status.ToolTip = "Sẵn sàng.";
            Grid.SetColumn(_status, 1);
            statusBar.Children.Add(_status);
            DockPanel.SetDock(statusBar, Dock.Bottom);
            root.Children.Add(statusBar);

            // ----- Ô nhập -----
            var inputCard = Theme.Card();
            inputCard.Margin = new Thickness(10, 4, 10, 2);
            inputCard.Padding = new Thickness(10, 8, 10, 8);
            var inputStack = new StackPanel();

            var inputBar = new Grid();
            inputBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputHost = new Grid();
            _input = Theme.Input(true);
            _input.MinHeight = 44;
            _input.MaxHeight = 140;
            _input.Padding = new Thickness(4, 4, 4, 4);
            _input.BorderThickness = new Thickness(0);
            _input.Background = Brushes.Transparent;
            _input.ToolTip = "Nhập yêu cầu. Enter gửi, Shift+Enter xuống dòng. @duong/dan/file hoặc @thu-muc để đính kèm.";
            _input.TextChanged += (s, e) => UpdateInputState();
            _input.PreviewKeyDown += OnInputPreviewKeyDown;
            inputHost.Children.Add(_input);

            _placeholder = Theme.Text("Nhập yêu cầu… (@file hoặc @thu-muc để đính kèm)", 12.5, false, true);
            _placeholder.Opacity = 0.52;
            _placeholder.Margin = new Thickness(6, 4, 4, 4);
            _placeholder.IsHitTestVisible = false;
            inputHost.Children.Add(_placeholder);

            Grid.SetColumn(inputHost, 0);
            inputBar.Children.Add(inputHost);

            var actionButtons = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 0) };
            _sendBtn = Theme.Button("Gửi", true);
            _sendBtn.Margin = new Thickness(0);
            _sendBtn.Padding = new Thickness(14, 6, 14, 7);
            _sendBtn.ToolTip = "Gửi yêu cầu (Enter)";
            _sendBtn.Click += OnSendClick;
            _stopBtn = Theme.Button("Dừng");
            _stopBtn.Margin = new Thickness(0);
            _stopBtn.Padding = new Thickness(14, 6, 14, 7);
            _stopBtn.Foreground = Theme.Danger;
            _stopBtn.BorderBrush = Theme.Danger;
            _stopBtn.Visibility = Visibility.Collapsed;
            _stopBtn.ToolTip = "Dừng agent đang chạy";
            _stopBtn.Click += OnStopClick;
            actionButtons.Children.Add(_sendBtn);
            actionButtons.Children.Add(_stopBtn);
            Grid.SetColumn(actionButtons, 1);
            inputBar.Children.Add(actionButtons);

            inputStack.Children.Add(inputBar);
            var hint = Theme.Text("Enter gửi · Shift+Enter xuống dòng · @file/@thu-muc đính kèm · Ctrl+Alt+I mở VibeLor",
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
            _scroll.ScrollChanged += OnMessagesScrollChanged;
            root.Children.Add(_scroll);
            Content = root;
            UpdateTokenLabel();
            UpdateInputState();
        }

        private void OnSendClick(object sender, RoutedEventArgs e)
        {
            FireAndObserve(SendAsync());
        }

        private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                FireAndObserve(SendAsync());
            }
        }

        private void OnStopClick(object sender, RoutedEventArgs e)
        {
            if (_cts == null) return;
            _stopBtn.IsEnabled = false;
            SetStatus("Đang dừng…", Theme.Warning);
            try { _cts.Cancel(); } catch { }
        }

        private static void FireAndObserve(Task task)
        {
            var ignored = task.ContinueWith(t => { var ex = t.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        private void OnMessagesScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.ExtentHeightChange == 0)
            {
                // Người dùng chủ động cuộn: chỉ bật lại tự cuộn khi họ kéo về sát cuối (<=24px).
                _autoScroll = (_scroll.VerticalOffset + _scroll.ViewportHeight >= _scroll.ExtentHeight - 24);
            }
            else if (_autoScroll)
            {
                _scroll.ScrollToEnd();
            }
        }

        private void UpdateInputState()
        {
            bool hasText = !string.IsNullOrEmpty(_input.Text);
            _placeholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            bool running = _cts != null;
            _sendBtn.IsEnabled = !running && !string.IsNullOrWhiteSpace(_input.Text);
            _undoBtn.IsEnabled = !running;
            _checkpointBtn.IsEnabled = !running;
        }

        private static TextBlock ToolbarLabel(string text)
        {
            var tb = Theme.Text(text, 11.5, false, true);
            tb.TextWrapping = TextWrapping.NoWrap;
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

        private void RefreshModelCaption()
        {
            string caption = ModelCaption();
            _modelLabel.Text = caption;
            _modelLabel.ToolTip = caption;
        }

        private void SetStatus(string text, Brush dot)
        {
            _status.Text = text;
            _status.ToolTip = text;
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
                string promptText = suggestion;
                var chip = Theme.Chip(promptText);
                chip.Click += (s, e) =>
                {
                    _input.Text = promptText;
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
            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            bool? saved = dlg.ShowDialog();
            if (saved != true) return;
            _suppressToolbarSync = true;
            try
            {
                _approvalCombo.SelectedIndex = Math.Max(0, Math.Min(3, (int)_settings.Approval));
            }
            finally { _suppressToolbarSync = false; }
            RefreshModelCaption();
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
                SetStatus("Chưa cấu hình Base URL.", Theme.Warning);
            else
                SetStatus("Model: " + _settings.Model + " · " + ApiClient.NormalizeBaseUrl(_settings.BaseUrl), Theme.Success);
        }

        private void CancelActiveRun()
        {
            _activeRunId++;
            _renderTimer.Stop();
            _streamDirty = false;
            _streamingCard = null;
            _streamingText = null;
            _streamingBuffer.Clear();
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
            }
        }

        public void NewChat()
        {
            CancelActiveRun();
            SaveSession();
            _agent = NewAgent();
            _sessionId = null;
            _messages.Children.Clear();
            _autoScroll = true;
            ShowWelcome();
            UpdateTokenLabel();
            SetStatus("Sẵn sàng.", Theme.Success);
            UpdateInputState();
            _input.Focus();
        }

        public async Task SendPromptAsync(string prompt)
        {
            if (_cts != null)
            {
                AddSystemCard("Agent đang chạy lượt trước — bấm Dừng trước khi gửi yêu cầu mới.");
                return;
            }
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
            _autoScroll = true;
            AddUserCard(task);

            int runId = ++_activeRunId;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _sendBtn.Visibility = Visibility.Collapsed;
            _stopBtn.Visibility = Visibility.Visible;
            _stopBtn.IsEnabled = true;
            UpdateInputState();
            SetStatus("Đang làm việc…", Theme.Accent);
            _streamingCard = null;
            _streamingText = null;
            _streamingBuffer.Clear();
            _streamDirty = false;

            var currentAgent = _agent;
            try
            {
                await Task.Run(async () =>
                {
                    await currentAgent.RunAsync(task, ev => OnAgentEvent(runId, ev), cts.Token);
                });
                if (runId == _activeRunId)
                {
                    FlushStreamingRender();
                    SetStatus("Xong.", Theme.Success);
                }
            }
            catch (OperationCanceledException)
            {
                if (runId == _activeRunId)
                {
                    FlushStreamingRender();
                    SetStatus("Đã dừng.", Theme.Warning);
                    AddSystemCard("Đã dừng theo yêu cầu. Thay đổi đã áp dụng vẫn giữ, bấm Undo hoặc Checkpoint để hoàn tác.");
                }
            }
            catch (Exception ex)
            {
                if (runId == _activeRunId)
                {
                    FlushStreamingRender();
                    SetStatus("Lỗi.", Theme.Danger);
                    AddErrorCard(ex.Message);
                }
            }
            finally
            {
                _renderTimer.Stop();
                cts.Dispose();
                if (_cts == cts) _cts = null;
                if (runId == _activeRunId)
                {
                    _sendBtn.Visibility = Visibility.Visible;
                    _stopBtn.Visibility = Visibility.Collapsed;
                    _stopBtn.IsEnabled = true;
                    UpdateInputState();
                    SaveSession();
                    UpdateTokenLabel();
                    ScrollToEndIfPinned();
                    if (IsKeyboardFocusWithin) _input.Focus();
                }
                else
                {
                    // Phiên đã bị đổi (Chat mới / Lịch sử) trong lúc chạy: đảm bảo nút về đúng trạng thái rảnh.
                    if (_cts == null)
                    {
                        _sendBtn.Visibility = Visibility.Visible;
                        _stopBtn.Visibility = Visibility.Collapsed;
                        _stopBtn.IsEnabled = true;
                        UpdateInputState();
                    }
                }
            }
        }

        private void OnAgentEvent(int runId, AgentEvent ev)
        {
            var op = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (runId != _activeRunId) return;
                switch (ev.Kind)
                {
                    case "text":
                        EnsureStreamingCard();
                        _streamingBuffer.Append(ev.Text);
                        _streamDirty = true;
                        if (!_renderTimer.IsEnabled) _renderTimer.Start();
                        break;
                    case "reasoning":
                        SetStatus("Đang suy luận…", Theme.Accent);
                        break;
                    case "tool_start":
                        FlushStreamingRender();
                        _streamingCard = null;
                        _streamingText = null;
                        _streamingBuffer.Clear();
                        AddToolCard(ev.Text, null, false, null);
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                    case "tool_result":
                        AddToolResult(ev.Result);
                        break;
                    case "usage":
                        UpdateTokenLabel();
                        break;
                    case "error":
                        FlushStreamingRender();
                        AddErrorCard(ev.Text);
                        break;
                    case "step":
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                    case "done":
                        FlushStreamingRender();
                        break;
                }
            }));
            if (op == null) return;
        }

        private void FlushStreamingRender()
        {
            if (!_streamDirty || _streamingText == null)
            {
                _renderTimer.Stop();
                return;
            }
            _streamDirty = false;
            string snapshot = _streamingBuffer.ToString();
            RenderMarkdown(_streamingText, snapshot);
            if (_streamingCard != null)
                _streamingCard.ContextMenu = Theme.CopyMenu(() => snapshot);
            ScrollToEndIfPinned();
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
            ScrollToEndIfPinned();
        }

        private void AddUserCard(string text)
        {
            var card = Theme.Card();
            card.Background = Theme.Accent;
            card.BorderBrush = Theme.AccentDark;
            card.CornerRadius = new CornerRadius(12, 12, 3, 12);
            card.Margin = new Thickness(28, 4, 10, 4);
            card.ContextMenu = Theme.CopyMenu(() => text);
            var panel = new StackPanel();
            var role = Theme.Text("BẠN", 10.5, true);
            role.Foreground = Brushes.White;
            role.Opacity = 0.88;
            role.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(role);
            var tb = Theme.Text(text);
            tb.Foreground = Brushes.White;
            panel.Children.Add(tb);
            card.Child = panel;
            card.HorizontalAlignment = HorizontalAlignment.Right;
            card.MaxWidth = 720;
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        private void AddSystemCard(string text)
        {
            var card = Theme.AccentCard(Theme.Warning);
            card.ContextMenu = Theme.CopyMenu(() => text);
            Theme.SetAccentCardContent(card, Theme.Text(text, 12.5, false, true));
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        private void AddErrorCard(string text)
        {
            var card = Theme.AccentCard(Theme.Danger);
            card.ContextMenu = Theme.CopyMenu(() => text);
            var tb = Theme.Text("⚠ " + text);
            tb.Foreground = Theme.Danger;
            Theme.SetAccentCardContent(card, tb);
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        private void AddToolCard(string title, string body, bool isError, FileChange change)
        {
            var card = Theme.AccentCard(isError ? Theme.Danger : Theme.Accent);
            card.ContextMenu = Theme.CopyMenu(() => string.IsNullOrEmpty(body) ? title : title + "\n" + body);
            var panel = new StackPanel();

            var headRow = new WrapPanel { Orientation = Orientation.Horizontal };
            var head = Theme.Text((isError ? "✖ " : "⚙ ") + title, 12.5, true);
            if (isError) head.Foreground = Theme.Danger;
            headRow.Children.Add(head);

            if (change != null && !string.IsNullOrEmpty(change.Diff))
            {
                int added, removed;
                Theme.CountDiffStats(change.Diff, out added, out removed);
                if (added > 0 || removed > 0)
                {
                    var stats = new TextBlock
                    {
                        FontSize = 11.5,
                        FontFamily = Theme.UiFont,
                        Margin = new Thickness(8, 2, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    stats.Inlines.Add(new Run("+" + added) { Foreground = Theme.Success, FontWeight = FontWeights.SemiBold });
                    stats.Inlines.Add(new Run("  −" + removed) { Foreground = Theme.Danger, FontWeight = FontWeights.SemiBold });
                    headRow.Children.Add(stats);
                }
            }
            panel.Children.Add(headRow);

            if (!string.IsNullOrEmpty(body))
            {
                bool isDiff = change != null && !string.IsNullOrEmpty(change.Diff);
                var tb = new TextBlock
                {
                    FontFamily = Theme.CodeFont,
                    FontSize = 11.5,
                    TextWrapping = isDiff ? TextWrapping.NoWrap : TextWrapping.Wrap,
                    LineHeight = 16,
                    Padding = new Thickness(2, 2, 2, 2)
                };
                Theme.Fg(tb, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                if (isDiff) Theme.RenderDiffLines(tb, body, false);
                else tb.Text = body;

                var innerScroll = new ScrollViewer
                {
                    Content = tb,
                    MaxHeight = 280,
                    Margin = new Thickness(0, 4, 0, 0),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = isDiff ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
                };
                Theme.ForwardMouseWheelToParent(innerScroll, _scroll);

                var expander = Theme.DetailExpander(isDiff ? "Xem diff" : "Chi tiết", innerScroll);
                panel.Children.Add(expander);
            }
            Theme.SetAccentCardContent(card, panel);
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        private void AddToolResult(ToolResult result)
        {
            if (result == null) return;
            string title = result.IsError ? "Lỗi tool" : "Kết quả";
            if (result.Change != null)
                title = (result.Change.Deleted ? "Đã xóa " : "Đã sửa ") + result.Change.Path;
            string body = result.Change != null ? result.Change.Diff : result.Output;
            AddToolCard(title, body, result.IsError, result.Change);
        }

        /// <summary>Markdown nhẹ cho streaming: khối ```code```, **đậm**, `code` nội dòng,
        /// tiêu đề # (chỉ khi sau dấu # có khoảng trắng). Đủ đọc, không cần thư viện ngoài.</summary>
        private void RenderMarkdown(TextBlock target, string text)
        {
            target.Inlines.Clear();
            var parts = text.Split(new[] { "```" }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                if (i % 2 == 1)
                {
                    string code = parts[i].Replace("\r\n", "\n");
                    int nl = code.IndexOf('\n');
                    if (nl == 0)
                        code = code.Substring(1);
                    else if (nl > 0 && code.Substring(0, nl).Trim().IndexOf(' ') < 0)
                        code = code.Substring(nl + 1);
                    var run = new Run(code.TrimEnd('\n') + "\n")
                    {
                        FontFamily = Theme.CodeFont,
                        FontSize = 12,
                        Background = Theme.CodeBlockBg
                    };
                    target.Inlines.Add(run);
                }
                else
                {
                    AddInlineMarkdown(target, parts[i]);
                }
            }
        }

        private static bool IsMarkdownHeading(string line, out string headingText)
        {
            headingText = line;
            if (string.IsNullOrEmpty(line) || line[0] != '#') return false;
            int hashes = 0;
            while (hashes < line.Length && hashes < 6 && line[hashes] == '#') hashes++;
            if (hashes < line.Length && line[hashes] == ' ')
            {
                headingText = line.Substring(hashes + 1).Trim();
                return true;
            }
            return false;
        }

        private void AddInlineMarkdown(TextBlock target, string text)
        {
            foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line;
                bool heading = IsMarkdownHeading(rawLine, out line);
                AddBoldAndCode(target, line, heading);
                target.Inlines.Add(new LineBreak());
            }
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
            if (_cts != null)
            {
                AddSystemCard("Hãy dừng agent trước khi hoàn tác file.");
                return;
            }
            try
            {
                _agent.Tools.UndoLastChange();
                AddSystemCard("Đã hoàn tác thay đổi file gần nhất.");
            }
            catch (Exception ex) { AddErrorCard(ex.Message); }
        }

        private void RestoreCheckpoint()
        {
            if (_cts != null)
            {
                AddSystemCard("Hãy dừng agent trước khi khôi phục checkpoint.");
                return;
            }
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
                Width = 560,
                Height = 500,
                MinWidth = 360,
                MinHeight = 300,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            Theme.ToolWindow(dlg);

            var root = new DockPanel { Margin = new Thickness(12) };
            var title = Theme.SectionTitle("Lịch sử chat");
            DockPanel.SetDock(title, Dock.Top);
            root.Children.Add(title);
            var hint = Theme.Hint("Nhấp đúp hoặc chọn rồi bấm Enter/Mở để mở lại phiên. Lịch sử chỉ lưu trên máy này.");
            DockPanel.SetDock(hint, Dock.Top);
            root.Children.Add(hint);

            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var closeBtn = Theme.Button("Đóng");
            closeBtn.IsCancel = true;
            var openBtn = Theme.Button("Mở", true);
            openBtn.IsDefault = true;
            openBtn.Margin = new Thickness(0);
            footer.Children.Add(closeBtn);
            footer.Children.Add(openBtn);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var list = new ListBox
            {
                FontFamily = Theme.UiFont,
                FontSize = 12.5,
                BorderThickness = new Thickness(1)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            Theme.Bg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundBrushKey);
            Theme.Fg(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            Theme.BorderBrush(list, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
            foreach (var s in sessions)
            {
                var row = Theme.Text(s.Updated.ToString("dd/MM HH:mm") + "  ·  " + s.Title, 12.5);
                row.Padding = new Thickness(4, 3, 4, 3);
                list.Items.Add(row);
            }
            if (list.Items.Count > 0) list.SelectedIndex = 0;

            Action openSelected = () =>
            {
                int idx = list.SelectedIndex;
                if (idx < 0 || idx >= sessions.Count) return;
                var session = sessions[idx];
                CancelActiveRun();
                _agent = NewAgent();
                _agent.History.AddRange(_storage.LoadSession(session.Id));
                _sessionId = session.Id;
                _messages.Children.Clear();
                _autoScroll = true;
                foreach (var m in _agent.History)
                {
                    if (m.Role == "user") AddUserCard(ToolExecutor.Truncate(m.Content, 2000));
                    else if (m.Role == "assistant" && !string.IsNullOrEmpty(m.Content))
                    {
                        string contentText = m.Content;
                        var panel = new StackPanel();
                        panel.Children.Add(Theme.RoleHeader("VibeLor", Theme.Accent));
                        var tb = Theme.Text("");
                        RenderMarkdown(tb, contentText);
                        panel.Children.Add(tb);
                        var card = Theme.Card();
                        card.ContextMenu = Theme.CopyMenu(() => contentText);
                        card.Child = panel;
                        _messages.Children.Add(card);
                    }
                }
                UpdateTokenLabel();
                UpdateInputState();
                SetStatus("Đã mở phiên: " + session.Title, Theme.Success);
                ScrollToEndIfPinned();
                dlg.Close();
            };

            openBtn.Click += (s, e) => openSelected();
            closeBtn.Click += (s, e) => dlg.Close();
            list.MouseDoubleClick += (s, e) => openSelected();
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

        private void ScrollToEndIfPinned()
        {
            if (_autoScroll) _scroll.ScrollToEnd();
        }
    }
}
