using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        private Storage _storage;
        private AiSettings _settings;
        private VsHost _host;
        private Agent _agent;
        private CancellationTokenSource _cts;
        private AiSettings _pendingSettings; // cài đặt lưu giữa lượt chạy, áp khi lượt kết thúc
        private bool _settingsDialogOpen; // dialog Cài đặt đang mở: không ghi đè settings.json
        private int _activeRunId;
        private string _sessionId;
        private bool _autoScroll = true;
        private bool _suppressToolbarSync;

        private StackPanel _messages;
        private ScrollViewer _scroll;
        private TextBox _input;
        private TextBlock _placeholder;
        private WrapPanel _mentionBar;
        // Đính kèm ảnh/file text của bản nháp đang soạn (khay chip trên ô
        // nhập). Gửi/queue xong mới xóa; queue đầy thì giữ nguyên cả chữ
        // lẫn đính kèm. Sửa mục hàng đợi thì đính kèm nháp được cất tạm
        // (_stashedDraftAttachments) và trả lại khi lưu/hủy/xóa mục đang sửa.
        private WrapPanel _attachBar;
        private TextBlock _attachHint;
        private Border _inputCard;
        private readonly List<ChatAttachment> _draftAttachments = new List<ChatAttachment>();
        private List<ChatAttachment> _stashedDraftAttachments;
        private bool _welcomeDismissed; // đóng hướng dẫn: không hiện lại trong phiên, chat mới hiện lại bản gọn
        private Border _welcomeCard;
        private static readonly Brush ChipCloseBg = FrozenBrush(Color.FromArgb(0xB8, 0x14, 0x14, 0x18));
        private static readonly Brush ViewerBg = FrozenBrush(Color.FromRgb(0x14, 0x14, 0x16));

        private static Brush FrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        // Hàng đợi tin nhắn: AI đang xử lý mà gửi tiếp thì vào queue, hiện
        // ngay trên ô nhập (mỗi mục 1 dòng đầu, sửa/xóa/đẩy lên đầu được),
        // lượt xong tự chạy mục tiếp theo; Dừng/lỗi thì queue tạm dừng chờ
        // bấm Tiếp tục (góp ý Gemini Neon 30/12/2026).
        private readonly PromptQueue _queue = new PromptQueue();
        private Border _queueTray;
        private StackPanel _queueList;
        private TextBlock _queueHeader;
        private Button _queueResumeBtn, _queueClearBtn;
        private string _stashedDraft; // bản nháp cất tạm khi sửa mục hàng đợi
        private bool _sendIconIsCheck; // icon nút Gửi đang là dấu tick Lưu
        private Button _sendBtn, _stopBtn, _undoBtn, _checkpointBtn, _historyBtn, _newBtn, _settingsBtn, _gitBtn;
        private ComboBox _modeCombo, _approvalCombo, _modelCombo;
        private Button _scrollDownBtn;
        private StackPanel _streamingPanel;
        private string _modelsLoadedFor = "";
        private bool _loadingModels;
        private TextBlock _status, _tokenLabel, _modelLabel;
        private TokenStats _tokenStats = new TokenStats(); // thống kê bền vững, bấm nhãn token để xem
        private Ellipse _statusDot;
        private RichTextBox _streamingText; // chữ chọn/copy từng đoạn được ngay khi đang stream
        private Border _streamingCard;
        private readonly StringBuilder _streamingBuffer = new StringBuilder();
        private readonly StringBuilder _pendingStreamText = new StringBuilder();
        private readonly object _pendingLock = new object();
        private bool _streamDispatchScheduled;
        private readonly DispatcherTimer _renderTimer;
        private bool _streamDirty;
        private DateTime _runStartedUtc, _lastEventUtc;
        private string _statusBase = "Sẵn sàng.";

        public ChatControl(Storage storage, AiSettings settings, VsHost host)
        {
            _storage = storage;
            _settings = settings;
            _host = host;
            _agent = NewAgent();
            try { _tokenStats = _storage.LoadTokenStats(); } catch { _tokenStats = new TokenStats(); }
            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _renderTimer.Tick += (s, e) => { FlushStreamingRender(); TickHeartbeat(); };
            Unloaded += OnUnloaded;
            Theme.ToolWindow(this);
            Build();
            ShowWelcome();
        }

        private Agent NewAgent() { return new Agent(_settings, _host, new UiApprovalHandler(_settings, _storage), new UiChoiceHandler()); }

        /// <summary>Tool window có thể được VS dựng trước khi package init xong (orphan):
        /// khi package sẵn sàng thì gắn storage/settings/host thật vào, giữ nguyên lịch sử.</summary>
        public void AttachPackage(Storage storage, AiSettings settings, VsHost host)
        {
            if (storage == null || settings == null) return;
            if (ReferenceEquals(_storage, storage) && ReferenceEquals(_settings, settings) && ReferenceEquals(_host, host)) return;
            var history = _agent != null ? new System.Collections.Generic.List<ChatMessage>(_agent.History) : null;
            var usage = _agent != null ? _agent.TotalUsage : null;
            var lastUsage = _agent != null ? _agent.LastUsage : null;
            long requests = _agent != null ? _agent.RequestsWithUsage : 0;
            _storage = storage;
            _settings = settings;
            _host = host;
            _agent = NewAgent();
            if (history != null) _agent.History.AddRange(history);
            if (usage != null) _agent.TotalUsage = usage;
            if (lastUsage != null) _agent.LastUsage = lastUsage;
            _agent.RequestsWithUsage = requests;
            try { _tokenStats = _storage.LoadTokenStats(); } catch { }
            _suppressToolbarSync = true;
            try
            {
                if (_modeCombo != null)
                    _modeCombo.SelectedIndex = _settings.Mode == AgentMode.Chat ? 1 : _settings.Mode == AgentMode.Plan ? 2 : 0;
                if (_approvalCombo != null)
                    _approvalCombo.SelectedIndex = Math.Max(0, Math.Min(3, (int)_settings.Approval));
            }
            finally { _suppressToolbarSync = false; }
            RefreshModelCaption();
            UpdateTokenLabel();
            UpdateInputState();
        }

        private void SaveSettingsSafe()
        {
            try { _storage.SaveSettings(_settings); }
            catch (Exception ex) { SetStatus("Không lưu được cài đặt: " + ex.Message, Theme.Danger); }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _renderTimer.Stop();
        }

        private void Build()
        {
            var root = new DockPanel();

            // ----- Header gọn: logo + tên/gateway, hàng nút tác vụ nhỏ -----
            var header = new StackPanel { Margin = new Thickness(12, 10, 10, 4) };
            var brandRow = new Grid();
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var logo = Theme.Logo();
            Grid.SetColumn(logo, 0);
            brandRow.Children.Add(logo);

            var titles = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var appTitle = Theme.Text("VibeLor", 15, true);
            appTitle.TextWrapping = TextWrapping.NoWrap;
            titles.Children.Add(appTitle);
            _modelLabel = Theme.Text(ModelCaption(), 11, false, true);
            _modelLabel.TextWrapping = TextWrapping.NoWrap;
            _modelLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            _modelLabel.ToolTip = ModelCaption();
            titles.Children.Add(_modelLabel);
            Grid.SetColumn(titles, 1);
            brandRow.Children.Add(titles);

            _settingsBtn = Theme.GhostButton("Cài đặt");
            _settingsBtn.ToolTip = "Base URL, API key, model, quyền agent…";
            _settingsBtn.VerticalAlignment = VerticalAlignment.Center;
            _settingsBtn.Click += (s, e) => OpenSettings();
            Grid.SetColumn(_settingsBtn, 2);
            brandRow.Children.Add(_settingsBtn);
            header.Children.Add(brandRow);

            var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            _newBtn = Theme.GhostButton("Chat mới");
            _newBtn.ToolTip = "Bắt đầu phiên mới (phiên cũ vẫn lưu trong Lịch sử)";
            _newBtn.Click += (s, e) => NewChat();
            _historyBtn = Theme.GhostButton("Lịch sử");
            _historyBtn.ToolTip = "Mở lại phiên chat cũ (lưu trên máy này)";
            _historyBtn.Click += (s, e) => ShowHistory();
            _undoBtn = Theme.GhostButton("Undo");
            _undoBtn.ToolTip = "Hoàn tác thay đổi file gần nhất của agent";
            _undoBtn.Click += (s, e) => Undo();
            _checkpointBtn = Theme.GhostButton("Checkpoint");
            _checkpointBtn.ToolTip = "Khôi phục toàn bộ file về trạng thái trước lượt agent gần nhất";
            _checkpointBtn.Click += (s, e) => RestoreCheckpoint();
            _gitBtn = Theme.GhostButton("Git");
            _gitBtn.ToolTip = "Panel Git: pull code mới nhất, merge, push, commit, branch, stash… mọi thao tác ghi qua hộp duyệt";
            _gitBtn.Click += (s, e) => OpenGit();
            actions.Children.Add(_gitBtn);
            actions.Children.Add(_newBtn);
            actions.Children.Add(_historyBtn);
            actions.Children.Add(_undoBtn);
            actions.Children.Add(_checkpointBtn);
            header.Children.Add(actions);

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var divider = Theme.Divider();
            divider.Margin = new Thickness(12, 2, 12, 0);
            DockPanel.SetDock(divider, Dock.Top);
            root.Children.Add(divider);

            // ----- Trạng thái: chấm + chữ trái, token phải -----
            var statusBar = new Grid { Margin = new Thickness(14, 2, 12, 7) };
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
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
            // Nút Dừng task đang chạy nằm ở thanh trạng thái, KHÔNG chiếm chỗ
            // nút Gửi nữa (user chốt queue 30/12/2026): nút Gửi luôn hiện để
            // gửi tiếp vào hàng đợi, Dừng tách riêng tránh bấm nhầm. Chỉ hiện
            // khi đang xử lý.
            _stopBtn = Theme.GhostButton("Dừng");
            _stopBtn.Foreground = Theme.Danger;
            _stopBtn.FontWeight = FontWeights.SemiBold;
            _stopBtn.FontSize = 11.5;
            _stopBtn.Padding = new Thickness(8, 1, 8, 2);
            _stopBtn.Margin = new Thickness(8, 0, 0, 0);
            _stopBtn.VerticalAlignment = VerticalAlignment.Center;
            _stopBtn.Visibility = Visibility.Collapsed;
            _stopBtn.ToolTip = "Dừng task đang chạy (Ctrl+Break) — hàng đợi giữ nguyên, tạm dừng chờ Tiếp tục";
            _stopBtn.Click += OnStopClick;
            Grid.SetColumn(_stopBtn, 2);
            statusBar.Children.Add(_stopBtn);
            _tokenLabel = Theme.Text("", 11, false, true);
            _tokenLabel.VerticalAlignment = VerticalAlignment.Center;
            _tokenLabel.Margin = new Thickness(10, 0, 0, 0);
            _tokenLabel.TextWrapping = TextWrapping.NoWrap;
            _tokenLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            _tokenLabel.MaxWidth = 300;
            _tokenLabel.Cursor = Cursors.Hand;
            _tokenLabel.MouseLeftButtonUp += (s2, e2) => ShowTokenStats();
            Grid.SetColumn(_tokenLabel, 3);
            statusBar.Children.Add(_tokenLabel);
            DockPanel.SetDock(statusBar, Dock.Bottom);
            root.Children.Add(statusBar);

            // ----- Composer ghim đáy kiểu Cline/Copilot (làm lại 1.2.17, bản cũ
            // trông như form hành chính: hộp trống cao + 3 dropdown rời + nút Gửi
            // lạc góc): MỘT thẻ liền mạch — chip @file/lệnh tắt (chỉ hiện khi gõ)
            // → ô nhập tự giãn → vạch ngăn mảnh → toolbar trong thẻ: nút @ /,
            // pill model/chế độ/duyệt, nút gửi tròn góc phải. Không dòng hint
            // thừa (gợi ý nằm ở placeholder + tooltip từng nút). -----
            var inputCard = _inputCard = Theme.Card();
            inputCard.Margin = new Thickness(10, 4, 10, 2);
            inputCard.Padding = new Thickness(12, 10, 12, 8);
            inputCard.CornerRadius = new CornerRadius(16);
            // Kéo-thả file/ảnh từ Explorer thả vào thẻ composer là đính kèm
            // luôn (viền accent báo chỗ thả được).
            inputCard.AllowDrop = true;
            inputCard.PreviewDragOver += OnComposerDragOver;
            inputCard.PreviewDragLeave += OnComposerDragLeave;
            inputCard.PreviewDrop += OnComposerDrop;
            var inputStack = new StackPanel();

            // Khay hàng đợi ngay trên ô nhập: header "Hàng đợi (n)" + Tiếp tục
            // (khi tạm dừng) / Xóa hết, danh sách tối đa ~3 dòng cuộn dọc, mỗi
            // mục chỉ hiện dòng đầu + nút sửa/xóa/đẩy lên đầu. Rỗng thì ẩn hẳn.
            _queueTray = new Border
            {
                Background = Theme.SurfaceAltBrush,
                BorderBrush = Theme.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var queueStack = new StackPanel();
            var queueHead = new Grid();
            queueHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            queueHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            queueHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _queueHeader = Theme.Text("Hàng đợi", 11, true, true);
            _queueHeader.TextWrapping = TextWrapping.NoWrap;
            _queueHeader.TextTrimming = TextTrimming.CharacterEllipsis;
            _queueHeader.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_queueHeader, 0);
            queueHead.Children.Add(_queueHeader);
            _queueResumeBtn = Theme.GhostButton("Tiếp tục");
            _queueResumeBtn.Foreground = Theme.Accent;
            _queueResumeBtn.FontWeight = FontWeights.SemiBold;
            _queueResumeBtn.FontSize = 11;
            _queueResumeBtn.Padding = new Thickness(7, 1, 7, 2);
            _queueResumeBtn.Margin = new Thickness(0);
            _queueResumeBtn.Visibility = Visibility.Collapsed;
            _queueResumeBtn.ToolTip = "Chạy tiếp hàng đợi từ mục đầu tiên";
            _queueResumeBtn.Click += (s, e) => ResumeQueue();
            Grid.SetColumn(_queueResumeBtn, 1);
            queueHead.Children.Add(_queueResumeBtn);
            _queueClearBtn = Theme.GhostButton("Xóa hết");
            _queueClearBtn.FontSize = 11;
            _queueClearBtn.Padding = new Thickness(7, 1, 7, 2);
            _queueClearBtn.Margin = new Thickness(0);
            _queueClearBtn.Visibility = Visibility.Collapsed;
            _queueClearBtn.ToolTip = "Xóa toàn bộ tin đang chờ trong hàng đợi";
            _queueClearBtn.Click += (s, e) => ClearQueue();
            Grid.SetColumn(_queueClearBtn, 2);
            queueHead.Children.Add(_queueClearBtn);
            queueStack.Children.Add(queueHead);
            _queueList = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
            var queueScroll = new ScrollViewer
            {
                Content = _queueList,
                MaxHeight = 84,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            queueStack.Children.Add(queueScroll);
            _queueTray.Child = queueStack;
            inputStack.Children.Add(_queueTray);

            // Khay đính kèm: chip thumbnail ảnh / chip file text, trên hàng
            // mention + ô nhập; rỗng thì ẩn hẳn không tốn chiều cao. Dòng
            // hint vision chỉ hiện khi có ảnh (model/gateway có nhận không).
            _attachBar = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 2),
                Visibility = Visibility.Collapsed
            };
            inputStack.Children.Add(_attachBar);
            _attachHint = Theme.Text("", 10.5, false, true);
            _attachHint.LineHeight = 14;
            _attachHint.Margin = new Thickness(2, 0, 0, 7);
            _attachHint.Visibility = Visibility.Collapsed;
            inputStack.Children.Add(_attachHint);

            _mentionBar = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 7),
                Visibility = Visibility.Collapsed
            };
            inputStack.Children.Add(_mentionBar);

            var inputHost = new Grid();
            _input = Theme.Input(true);
            _input.FontSize = 13;
            _input.MinHeight = 40;
            _input.MaxHeight = 168;
            _input.Padding = new Thickness(2, 3, 2, 3);
            _input.BorderThickness = new Thickness(0);
            _input.Background = Brushes.Transparent;
            _input.ToolTip = "Enter gửi · Shift+Enter xuống dòng · Ctrl+V dán ảnh/file · kéo-thả file vào đây để đính kèm · @duong/dan/file đính kèm ngữ cảnh · /fix /test /review /explain /comment";
            _input.TextChanged += (s, e) => UpdateInputState();
            _input.PreviewKeyDown += OnInputPreviewKeyDown;
            // Chuột phải > Paste cũng phải ăn ảnh/file như Ctrl+V.
            DataObject.AddPastingHandler(_input, OnInputPasting);
            _input.GotKeyboardFocus += (s, e) => inputCard.BorderBrush = Theme.Accent;
            _input.LostKeyboardFocus += (s, e) => inputCard.BorderBrush = Theme.BorderSoftBrush;
            inputHost.Children.Add(_input);

            _placeholder = Theme.Text("Mô tả việc cần làm, hoặc hỏi VibeLor…", 13, false, true);
            _placeholder.Margin = new Thickness(4, 4, 4, 4);
            _placeholder.IsHitTestVisible = false;
            inputHost.Children.Add(_placeholder);
            inputStack.Children.Add(inputHost);

            var composerDivider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 8, 0, 8),
                Background = Theme.BorderSoftBrush,
                Opacity = 0.55
            };
            inputStack.Children.Add(composerDivider);

            var composerBar = new Grid();
            composerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            composerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            composerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var quickButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                // Neo đáy: khi pill xuống hàng ở khung hẹp, @ / vẫn thẳng hàng
                // với hàng pill cuối và nút Gửi/Dừng ở góc phải.
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 0)
            };
            var attachBtn = Theme.GhostButton("+");
            attachBtn.Width = 24;
            attachBtn.Height = 28;
            attachBtn.Padding = new Thickness(0);
            attachBtn.Margin = new Thickness(0, 0, 2, 0);
            attachBtn.FontSize = 15;
            attachBtn.FontWeight = FontWeights.SemiBold;
            attachBtn.Foreground = Theme.MutedBrush;
            attachBtn.ToolTip = "Đính kèm ảnh/file text (hoặc Ctrl+V dán ảnh chụp màn hình, kéo-thả file vào ô nhập)";
            attachBtn.Click += (s, e) => OpenAttachPicker();
            quickButtons.Children.Add(attachBtn);
            var mentionBtn = Theme.GhostButton("@");
            mentionBtn.Width = 24;
            mentionBtn.Height = 28;
            mentionBtn.Padding = new Thickness(0);
            mentionBtn.Margin = new Thickness(0, 0, 2, 0);
            mentionBtn.FontSize = 13;
            mentionBtn.FontWeight = FontWeights.SemiBold;
            mentionBtn.Foreground = Theme.MutedBrush;
            mentionBtn.ToolTip = "Đính kèm file/thư mục vào ngữ cảnh (@duong/dan/file)";
            mentionBtn.Click += (s, e) => InsertMentionMark();
            quickButtons.Children.Add(mentionBtn);
            var slashBtn = Theme.GhostButton("/");
            slashBtn.Width = 24;
            slashBtn.Height = 28;
            slashBtn.Padding = new Thickness(0);
            slashBtn.Margin = new Thickness(0);
            slashBtn.FontSize = 13;
            slashBtn.FontWeight = FontWeights.SemiBold;
            slashBtn.Foreground = Theme.MutedBrush;
            slashBtn.ToolTip = "Lệnh tắt: /fix sửa lỗi · /test viết test · /review rà soát · /explain giải thích · /comment viết chú thích";
            slashBtn.Click += (s, e) => InsertSlashMark();
            quickButtons.Children.Add(slashBtn);
            Grid.SetColumn(quickButtons, 0);
            composerBar.Children.Add(quickButtons);

            var pickers = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _modelCombo = Theme.Combo(92);
            _modelCombo.MaxWidth = 140;
            _modelCombo.FontSize = 11;
            _modelCombo.Height = 28;
            _modelCombo.Margin = new Thickness(0, 0, 4, 0);
            _modelCombo.ToolTip = "Chọn model từ danh sách gateway trả về (bấm để xổ list; đổi model áp dụng ngay lượt sau)";
            _modelCombo.SelectionChanged += OnModelComboSelectionChanged;
            _modelCombo.DropDownOpened += (s, e) =>
            {
                if (!_loadingModels &&
                    !string.Equals(_modelsLoadedFor, ApiClient.NormalizeBaseUrl(_settings.BaseUrl), StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(_settings.BaseUrl))
                    FireAndObserve(LoadChatModelsAsync());
            };
            pickers.Children.Add(_modelCombo);

            _modeCombo = Theme.Combo(new[] { "Agent", "Chat", "Plan" },
                _settings.Mode == AgentMode.Chat ? 1 : _settings.Mode == AgentMode.Plan ? 2 : 0, 60);
            _modeCombo.FontSize = 11;
            _modeCombo.Height = 28;
            _modeCombo.Margin = new Thickness(0, 0, 4, 0);
            _modeCombo.ToolTip = "Agent: tự sửa/build/test. Chat: hỏi đáp. Plan: chỉ lập kế hoạch.";
            _modeCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressToolbarSync || _modeCombo.SelectedIndex < 0) return;
                _settings.Mode = _modeCombo.SelectedIndex == 1 ? AgentMode.Chat
                    : _modeCombo.SelectedIndex == 2 ? AgentMode.Plan : AgentMode.Agent;
                SaveSettingsSafe();
            };
            pickers.Children.Add(_modeCombo);

            _approvalCombo = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto", "Custom" },
                Math.Max(0, Math.Min(3, (int)_settings.Approval)), 74);
            _approvalCombo.FontSize = 11;
            _approvalCombo.Height = 28;
            _approvalCombo.Margin = new Thickness(0, 0, 4, 0);
            _approvalCombo.ToolTip = "Duyệt thay đổi — Ask: hỏi trước mọi thay đổi. AutoEdit: tự sửa/tạo file. FullAuto: tự làm hết. Custom: tick từng loại trong Cài đặt.";
            _approvalCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressToolbarSync || _approvalCombo.SelectedIndex < 0) return;
                _settings.ApplyApprovalPreset((ApprovalMode)_approvalCombo.SelectedIndex);
                SaveSettingsSafe();
            };
            pickers.Children.Add(_approvalCombo);
            Grid.SetColumn(pickers, 1);
            composerBar.Children.Add(pickers);
            // Nút Gửi ô vuông bo góc kiểu logo 28x28, thẳng hàng với hàng pill
            // gọn 28px. LUÔN hiện (queue 30/12/2026): đang xử lý bấm Gửi là
            // tin vào hàng đợi; nút Dừng task nằm ở thanh trạng thái bên dưới,
            // tách riêng tránh bấm nhầm. Đang sửa mục hàng đợi thì icon đổi
            // dấu tick Lưu.
            _sendBtn = Theme.CircleIconButton(Theme.SendArrowIcon(), true);
            _sendBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _sendBtn.Margin = new Thickness(4, 0, 0, 0);
            _sendBtn.ToolTip = "Gửi yêu cầu (Enter) · Shift+Enter xuống dòng · đang xử lý thì gửi vào hàng đợi";
            _sendBtn.Click += OnSendClick;
            Grid.SetColumn(_sendBtn, 2);
            composerBar.Children.Add(_sendBtn);
            inputStack.Children.Add(composerBar);

            inputCard.Child = inputStack;
            DockPanel.SetDock(inputCard, Dock.Bottom);
            root.Children.Add(inputCard);

            // ----- Tin nhắn + nút nổi cuộn xuống cuối khi đang đọc lại phía trên -----
            _messages = new StackPanel { Margin = new Thickness(0, 4, 0, 10) };
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _messages
            };
            _scroll.ScrollChanged += OnMessagesScrollChanged;
            var messagesHost = new Grid();
            messagesHost.Children.Add(_scroll);
            _scrollDownBtn = Theme.Button("Xuống cuối");
            _scrollDownBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _scrollDownBtn.VerticalAlignment = VerticalAlignment.Bottom;
            _scrollDownBtn.Margin = new Thickness(0, 0, 18, 12);
            _scrollDownBtn.Padding = new Thickness(10, 4, 10, 5);
            _scrollDownBtn.Visibility = Visibility.Collapsed;
            _scrollDownBtn.Click += (s, e) => { _autoScroll = true; _scroll.ScrollToEnd(); };
            messagesHost.Children.Add(_scrollDownBtn);
            root.Children.Add(messagesHost);
            Content = root;
            RefreshModelComboFromCache();
            UpdateTokenLabel();
            UpdateInputState();
        }

        private void OnSendClick(object sender, RoutedEventArgs e)
        {
            SubmitInput();
        }

        private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Ctrl+Break / Shift+Esc: dừng task đang chạy (Esc đơn để VS trả
            // focus về editor, không cướp). Đang sửa mục hàng đợi: Esc hủy sửa.
            if ((e.Key == Key.Cancel && (Keyboard.Modifiers & ModifierKeys.Control) != 0) ||
                (e.Key == Key.Escape && (Keyboard.Modifiers & ModifierKeys.Shift) != 0))
            {
                e.Handled = true;
                OnStopClick(this, e);
                return;
            }
            if (e.Key == Key.Escape && _queue.EditingId != null)
            {
                e.Handled = true;
                CancelQueueEdit();
                return;
            }
            // Ô nhập trống + ↑: sửa nhanh mục vừa queue cuối cùng (vừa Enter
            // xong nhớ ra thiếu ý/gõ sai — không phải rời bàn phím).
            if (e.Key == Key.Up && string.IsNullOrWhiteSpace(_input.Text) &&
                _queue.Count > 0 && _queue.EditingId == null)
            {
                e.Handled = true;
                EditQueueItem(_queue.Items[_queue.Count - 1].Id);
                return;
            }
            // Ctrl+V có ảnh/file trong clipboard thì đính kèm thay vì dán
            // chữ; chỉ có text thì để TextBox dán bình thường.
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (TryPasteAttachments()) { e.Handled = true; return; }
            }
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                SubmitInput();
            }
        }

        /// <summary>Gửi từ ô nhập: đang sửa mục hàng đợi thì lưu bản sửa; đang
        /// xử lý thì tin vào hàng đợi; rảnh thì chạy ngay (kể cả khi hàng đợi
        /// đang tạm dừng — tin mới chạy trước để chấn chỉnh, queue cũ chờ
        /// bấm Tiếp tục). Chữ trống mà có đính kèm vẫn gửi được (Core tự
        /// đặt câu mặc định cho model).</summary>
        private void SubmitInput()
        {
            if (_queue.EditingId != null)
            {
                CommitQueueEdit();
                return;
            }
            string task = PromptShortcuts.Expand(_input.Text.Trim());
            if (task.Length == 0 && _draftAttachments.Count == 0) return;
            var attachments = AttachmentRules.CloneList(_draftAttachments);
            if (_cts != null)
            {
                // Queue đầy thì EnqueuePrompt trả false: giữ nguyên chữ +
                // đính kèm trong ô nhập, không nuốt tin.
                if (EnqueuePrompt(task, attachments)) ClearDraftAttachments();
                return;
            }
            _input.Text = "";
            ClearDraftAttachments();
            FireAndObserve(RunLoopAsync(task, attachments));
        }

        private void ClearDraftAttachments()
        {
            if (_draftAttachments.Count == 0) { RefreshAttachBar(); return; }
            _draftAttachments.Clear();
            RefreshAttachBar();
            UpdateInputState();
        }

        /// <summary>Đưa tin vào hàng đợi khi đang xử lý. Đầy (10) thì giữ nguyên
        /// chữ + đính kèm trong ô nhập + báo rõ, không nuốt tin. Trả về true
        /// khi đã vào hàng đợi (caller mới được xóa draft đính kèm).</summary>
        private bool EnqueuePrompt(string task, List<ChatAttachment> attachments = null,
            bool clearInput = true)
        {
            var item = _queue.Enqueue(task, attachments);
            if (item == null)
            {
                SetStatus("Hàng đợi đã đầy (" + PromptQueue.MaxItems + "/" + PromptQueue.MaxItems +
                    ") — chờ lượt hiện tại xong hoặc xóa bớt mục.", Theme.Warning);
                return false;
            }
            if (clearInput) _input.Text = "";
            RefreshQueueTray();
            UpdateInputState();
            SetStatus("Đã vào hàng đợi (#" + _queue.Count + ") — chạy sau lượt hiện tại, sửa/xóa ngay trên ô nhập.", Theme.Accent);
            if (clearInput) _input.Focus();
            return true;
        }

        /// <summary>Dựng lại khay hàng đợi trên ô nhập: header trạng thái +
        /// từng mục 1 dòng đầu (mục đầu nền nhấn + nhãn Tiếp, mục đang sửa
        /// viền nhấn + nhãn Đang sửa) kèm nút đẩy lên đầu/sửa/xóa.</summary>
        private void RefreshQueueTray()
        {
            if (_queueTray == null) return;
            _queueList.Children.Clear();
            if (_queue.Count == 0)
            {
                _queueTray.Visibility = Visibility.Collapsed;
                return;
            }
            _queueTray.Visibility = Visibility.Visible;
            int editingIdx = _queue.IndexOf(_queue.EditingId);
            _queueHeader.Text = editingIdx >= 0
                ? "Đang sửa mục #" + (editingIdx + 1) + " — Enter lưu · Esc hủy"
                : _queue.IsPaused
                    ? "Hàng đợi tạm dừng (" + _queue.Count + ")" +
                      (string.IsNullOrEmpty(_queue.PauseReason) ? "" : " — " + _queue.PauseReason)
                    : "Hàng đợi (" + _queue.Count + (_queue.IsFull ? "/" + PromptQueue.MaxItems + " — đầy" : "") + ")";
            _queueHeader.Foreground = _queue.IsPaused && editingIdx < 0 ? Theme.Warning : Theme.MutedBrush;
            _queueResumeBtn.Visibility = _queue.IsPaused && _cts == null
                ? Visibility.Visible : Visibility.Collapsed;
            _queueClearBtn.Visibility = _queue.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < _queue.Count; i++)
            {
                var item = _queue.Items[i];
                bool isHead = i == 0;
                bool isEditing = item.Id == _queue.EditingId;
                var row = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(7, 2, 2, 2),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = isHead ? Theme.AccentSoftBg : Brushes.Transparent,
                    BorderBrush = isEditing ? Theme.Accent : Brushes.Transparent,
                    BorderThickness = new Thickness(1)
                };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var num = Theme.Text(isEditing ? "Sửa" : isHead ? "Tiếp" : (i + 1).ToString(),
                    10, true, !isHead && !isEditing);
                if (isHead || isEditing) num.Foreground = Theme.Accent;
                num.Width = 30;
                num.VerticalAlignment = VerticalAlignment.Center;
                num.TextWrapping = TextWrapping.NoWrap;
                Grid.SetColumn(num, 0);
                grid.Children.Add(num);

                int extraLines;
                string preview = PromptQueue.FirstLinePreview(item.Text, 90, out extraLines);
                int attachCount = item.Attachments != null ? item.Attachments.Count : 0;
                if (preview.Length == 0 && attachCount > 0) preview = "(chỉ đính kèm)";
                if (extraLines > 0) preview += "  (+" + extraLines + " dòng)";
                if (attachCount > 0) preview += "  · " + attachCount + " đính kèm";
                var label = Theme.Text(preview, 12);
                label.TextWrapping = TextWrapping.NoWrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.VerticalAlignment = VerticalAlignment.Center;
                string tip = item.Text.Length > 600 ? item.Text.Substring(0, 600) + "…" : item.Text;
                if (attachCount > 0)
                {
                    var names = new List<string>();
                    foreach (var att in item.Attachments)
                        names.Add(att != null && !string.IsNullOrEmpty(att.Name) ? att.Name : "(không tên)");
                    tip = (tip.Length > 0 ? tip + "\n" : "") +
                          "Đính kèm: " + string.Join(", ", names.ToArray());
                }
                label.ToolTip = tip;
                Grid.SetColumn(label, 1);
                grid.Children.Add(label);

                var buttons = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Opacity = 0.55,
                    VerticalAlignment = VerticalAlignment.Center
                };
                string id = item.Id;
                if (!isHead)
                {
                    var upBtn = Theme.SmallIconButton(Theme.ArrowUpIcon(), "Đẩy lên đầu hàng đợi (chạy tiếp theo)");
                    upBtn.Click += (s, e) => { _queue.MoveToFront(id); RefreshQueueTray(); };
                    buttons.Children.Add(upBtn);
                }
                var editBtn = Theme.SmallIconButton(Theme.PencilIcon(),
                    "Sửa mục này (nội dung hiện trong ô nhập, giữ nguyên vị trí)");
                editBtn.Click += (s, e) => EditQueueItem(id);
                buttons.Children.Add(editBtn);
                var delBtn = Theme.SmallIconButton(Theme.CloseIcon(), "Xóa mục này khỏi hàng đợi");
                delBtn.Click += (s, e) => DeleteQueueItem(id);
                buttons.Children.Add(delBtn);
                Grid.SetColumn(buttons, 2);
                grid.Children.Add(buttons);

                row.Child = grid;
                row.MouseEnter += (s, e) => buttons.Opacity = 1;
                row.MouseLeave += (s, e) => buttons.Opacity = 0.55;
                row.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2) EditQueueItem(id);
                };
                _queueList.Children.Add(row);
            }
        }

        /// <summary>Sửa một mục hàng đợi: nội dung + đính kèm của mục hiện
        /// trong ô nhập/khay chip, bản nháp đang gõ dở (chữ + đính kèm) được
        /// cất tạm và trả lại nguyên vẹn khi lưu/hủy/xóa mục đang sửa —
        /// không hỏi popup, không mất chữ, không mất file đã đính kèm.</summary>
        private void EditQueueItem(string id)
        {
            if (_queue.EditingId == id) { _input.Focus(); return; }
            var item = _queue.Find(id);
            if (item == null) return;
            if (_queue.EditingId != null)
            {
                // Đang sửa mục khác: lưu bản sửa hiện tại (kèm đính kèm)
                // trước khi chuyển; nháp gốc vẫn đang cất tạm, giữ nguyên.
                _queue.CommitEdit(PromptShortcuts.Expand(_input.Text.Trim()),
                    AttachmentRules.CloneList(_draftAttachments));
            }
            else
            {
                _stashedDraft = _input.Text;
                _stashedDraftAttachments = AttachmentRules.CloneList(_draftAttachments);
            }
            string text = _queue.BeginEdit(id);
            if (text == null) return;
            _draftAttachments.Clear();
            _draftAttachments.AddRange(AttachmentRules.CloneList(item.Attachments));
            RefreshAttachBar();
            _input.Text = text;
            RefreshQueueTray();
            UpdateInputState();
            _input.Focus();
            _input.CaretIndex = _input.Text.Length;
        }

        private void CommitQueueEdit()
        {
            string edited = PromptShortcuts.Expand(_input.Text.Trim());
            var attachments = AttachmentRules.CloneList(_draftAttachments);
            _queue.CommitEdit(edited, attachments);
            RestoreStashedDraft();
            RefreshQueueTray();
            UpdateInputState();
            SetStatus(edited.Length == 0 && attachments.Count == 0
                ? "Đã xóa mục hàng đợi (sửa thành rỗng)."
                : "Đã lưu bản sửa vào hàng đợi.", Theme.Success);
            // Rảnh + queue không tạm dừng (vd sửa mục đầu lúc queue chờ chạy):
            // lưu xong là chạy tiếp luôn.
            KickQueueIfIdle();
        }

        private void CancelQueueEdit()
        {
            _queue.CancelEdit();
            RestoreStashedDraft();
            RefreshQueueTray();
            UpdateInputState();
            KickQueueIfIdle();
        }

        private void RestoreStashedDraft()
        {
            _draftAttachments.Clear();
            if (_stashedDraftAttachments != null)
                _draftAttachments.AddRange(_stashedDraftAttachments);
            _stashedDraftAttachments = null;
            RefreshAttachBar();
            _input.Text = _stashedDraft ?? "";
            _stashedDraft = null;
            _input.Focus();
            _input.CaretIndex = _input.Text.Length;
        }

        private void DeleteQueueItem(string id)
        {
            bool wasEditing = _queue.EditingId == id;
            _queue.Remove(id);
            if (wasEditing) RestoreStashedDraft();
            RefreshQueueTray();
            UpdateInputState();
            KickQueueIfIdle();
        }

        private void ClearQueue()
        {
            bool wasEditing = _queue.EditingId != null;
            _queue.Clear();
            if (wasEditing) RestoreStashedDraft();
            RefreshQueueTray();
            UpdateInputState();
            SetStatus("Đã xóa hàng đợi.", Theme.Warning);
        }

        /// <summary>Tiếp tục hàng đợi sau tạm dừng (Dừng/lỗi): chạy mục đầu
        /// ngay nếu đang rảnh.</summary>
        private void ResumeQueue()
        {
            _queue.Resume();
            RefreshQueueTray();
            KickQueueIfIdle();
        }

        private void KickQueueIfIdle()
        {
            if (_cts != null) return;
            QueuedPrompt next;
            if (_queue.TryDequeueNext(out next))
            {
                RefreshQueueTray();
                FireAndObserve(RunLoopAsync(next.Text, next.Attachments));
            }
        }

        private void OnStopClick(object sender, RoutedEventArgs e)
        {
            if (_cts == null) return;
            _stopBtn.IsEnabled = false;
            SetStatus("Đang dừng…", Theme.Warning);
            try { _cts.Cancel(); } catch { }
        }

        private void FireAndObserve(Task task)
        {
            var ignored = task.ContinueWith(t =>
            {
                var ex = t.Exception != null ? t.Exception.GetBaseException() : null;
                if (ex != null)
                    Dispatcher.BeginInvoke(new Action(() => AddErrorCard(ex.Message)));
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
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
            if (_scrollDownBtn != null)
                _scrollDownBtn.Visibility = _autoScroll ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Nút @ ở toolbar composer: chèn "@" tại con trỏ (thêm dấu cách
        /// trước nếu đang dính vào chữ) rồi trả focus về ô nhập để gõ đường dẫn.</summary>
        private void InsertMentionMark()
        {
            if (_input == null) return;
            int caret = Math.Max(0, Math.Min(_input.CaretIndex, _input.Text.Length));
            string insert = caret > 0 && !char.IsWhiteSpace(_input.Text[caret - 1]) ? " @" : "@";
            _input.Text = _input.Text.Insert(caret, insert);
            _input.Focus();
            _input.CaretIndex = caret + insert.Length;
        }

        /// <summary>Nút / ở toolbar composer: lệnh tắt chỉ ăn ở đầu prompt
        /// (PromptShortcuts.Expand), nên chèn "/" lên đầu và đặt con trỏ ngay sau
        /// để gõ fix/test/review/explain/comment; đã có "/" ở đầu thì chỉ focus.</summary>
        private void InsertSlashMark()
        {
            if (_input == null) return;
            if (!_input.Text.TrimStart().StartsWith("/"))
                _input.Text = "/" + _input.Text.TrimStart();
            _input.Focus();
            _input.CaretIndex = Math.Min(1, _input.Text.Length);
        }

        // ---------- Đính kèm ảnh/file text (nút + / Ctrl+V / kéo-thả) ----------

        /// <summary>Nút + ở composer: chọn nhiều file một lúc, thêm từng file
        /// qua AttachmentRules; file lỗi gom thành một dòng trạng thái cảnh
        /// báo (tooltip giữ đủ chi tiết), không popup chặn tay.</summary>
        private void OpenAttachPicker()
        {
            const string imageFilter = "*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp";
            const string textFilter =
                "*.txt;*.md;*.log;*.json;*.xml;*.xaml;*.cs;*.csproj;*.sln;*.config;" +
                "*.props;*.targets;*.cpp;*.h;*.c;*.hpp;*.java;*.py;*.js;*.ts;*.tsx;" +
                "*.jsx;*.html;*.css;*.csv;*.ini;*.yml;*.yaml;*.toml;*.sh;*.ps1;*.bat;*.sql";
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Đính kèm ảnh / file text",
                Multiselect = true,
                CheckFileExists = true,
                Filter = "Ảnh và file text/code|" + imageFilter + ";" + textFilter +
                         "|Ảnh|" + imageFilter +
                         "|File text/code|" + textFilter +
                         "|Tất cả file|*.*"
            };
            var owner = Window.GetWindow(this);
            bool? picked = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            if (picked == true) AddAttachmentFiles(dlg.FileNames);
            if (_input != null) _input.Focus();
        }

        /// <summary>Thêm các file trên đĩa vào draft đính kèm (dùng chung cho
        /// nút +, dán file từ clipboard, kéo-thả). Trả về số file thêm được.</summary>
        private int AddAttachmentFiles(IEnumerable<string> paths)
        {
            var errors = new List<string>();
            int added = 0;
            if (paths != null)
            {
                foreach (string path in paths)
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    try
                    {
                        string error;
                        var att = AttachmentRules.FromFile(path, out error);
                        if (att == null)
                            errors.Add(error ?? ("Không đính kèm được \"" +
                                System.IO.Path.GetFileName(path) + "\"."));
                        else if (TryAddDraft(att, errors)) added++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add("Không đính kèm được \"" + System.IO.Path.GetFileName(path) +
                            "\": " + ex.Message);
                    }
                }
            }
            ReportAttachResult(added, errors);
            return added;
        }

        private bool TryAddDraft(ChatAttachment att, List<string> errors)
        {
            string error = AttachmentRules.TryAdd(_draftAttachments, att);
            if (error != null) { errors.Add(error); return false; }
            return true;
        }

        /// <summary>Báo kết quả đính kèm một dòng ở thanh trạng thái: lỗi gom
        /// hết vào một dòng warning (tooltip xem đủ), thành công báo số lượng
        /// + bước tiếp theo tùy trạng thái (đang sửa queue / đang chạy).</summary>
        private void ReportAttachResult(int added, List<string> errors)
        {
            if (added > 0) RefreshAttachBar();
            UpdateInputState();
            if (errors != null && errors.Count > 0)
            {
                SetStatus("Không đính kèm được " + errors.Count + " tệp: " +
                    string.Join(" · ", errors.ToArray()), Theme.Warning);
            }
            else if (added > 0)
            {
                string next = _queue.EditingId != null
                    ? "Enter để lưu vào mục hàng đợi đang sửa."
                    : _cts != null
                        ? "Enter để đưa vào hàng đợi cùng tin nhắn."
                        : "gõ mô tả rồi Enter, hoặc gửi luôn.";
                SetStatus("Đã đính kèm " + added + " tệp (" + _draftAttachments.Count +
                    "/" + AttachmentRules.MaxCount + ") — " + next, Theme.Success);
            }
        }

        /// <summary>Dựng lại khay chip đính kèm trên ô nhập. Chỉ gọi khi thêm/
        /// gỡ/nạp đính kèm (không gọi mỗi phím gõ để khỏi giải mã thumbnail
        /// lại); dòng hint vision làm mới riêng ở RefreshAttachHint.</summary>
        private void RefreshAttachBar()
        {
            if (_attachBar == null) return;
            _attachBar.Children.Clear();
            foreach (var att in _draftAttachments)
            {
                if (att == null) continue;
                _attachBar.Children.Add(att.IsImage
                    ? BuildImageThumb(att, true, true)
                    : TextFileChip(att, true));
            }
            _attachBar.Visibility = _attachBar.Children.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            RefreshAttachHint();
        }

        /// <summary>Dòng hint dưới khay khi có ảnh: nói thẳng model có thấy
        /// ảnh không theo cài đặt + heuristic tên model, để người dùng không
        /// tưởng ảnh đã được model xem khi thực ra bị bỏ qua.</summary>
        private void RefreshAttachHint()
        {
            if (_attachHint == null) return;
            bool hasImage = false;
            foreach (var att in _draftAttachments)
                if (att != null && att.IsImage) { hasImage = true; break; }
            if (!hasImage)
            {
                _attachHint.Visibility = Visibility.Collapsed;
                return;
            }
            _attachHint.Text = _settings != null && !_settings.SendImagesToModel
                ? "Đang tắt gửi ảnh cho model trong Cài đặt — ảnh chỉ hiện ở đây, model không thấy."
                : AttachmentRules.ModelLikelyVision(_settings != null ? _settings.Model : null)
                    ? "Ảnh gửi kèm dạng vision cho model."
                    : "Ảnh sẽ gửi dạng vision — model không hỗ trợ thì VibeLor tự bỏ ảnh và báo.";
            _attachHint.Visibility = Visibility.Visible;
        }

        private void RemoveDraftAttachment(ChatAttachment att)
        {
            _draftAttachments.Remove(att);
            RefreshAttachBar();
            UpdateInputState();
            if (_input != null) _input.Focus();
        }

        private static string AttachmentTooltip(ChatAttachment att)
        {
            string tip = string.IsNullOrEmpty(att.Name) ? "(không tên)" : att.Name;
            if (att.Width > 0 && att.Height > 0)
                tip += " · " + att.Width + "×" + att.Height;
            tip += " · " + AttachmentRules.FormatSize(att.SizeBytes);
            return tip;
        }

        /// <summary>Thumbnail ảnh bo góc: draft 52x52 cắt đầy khung (kèm nút ×
        /// góc trên-phải), thẻ user cao tối đa ~110px giữ tỉ lệ. Bấm vào xem
        /// lớn. Ảnh WPF không giải mã được (vd WebP) hiện ô placeholder chữ
        /// "Ảnh" thay vì vỡ layout — dữ liệu vẫn gửi cho model bình thường.</summary>
        private UIElement BuildImageThumb(ChatAttachment att, bool square, bool removable)
        {
            EnsureImageSize(att);
            var border = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Background = Theme.SurfaceAltBrush,
                BorderBrush = Theme.BorderFaintBrush,
                Cursor = Cursors.Hand,
                ToolTip = AttachmentTooltip(att) + " — bấm xem lớn",
                SnapsToDevicePixels = true
            };
            ApplyRoundedClip(border, 9);
            int decodeWidth = square ? 156 : 480;
            if (att.Width > 0) decodeWidth = Math.Min(decodeWidth, att.Width);
            var bitmap = DecodeImage(att.DataBase64, decodeWidth);
            if (bitmap != null)
            {
                var image = new Image
                {
                    Source = bitmap,
                    Stretch = square ? Stretch.UniformToFill : Stretch.Uniform
                };
                if (square) { image.Width = 52; image.Height = 52; }
                else { image.MaxWidth = 240; image.MaxHeight = 110; }
                border.Child = image;
            }
            else
            {
                if (square) { border.Width = 52; border.Height = 52; }
                var label = Theme.Text("Ảnh", 11, true, true);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                label.Margin = new Thickness(10, 6, 10, 6);
                border.Child = label;
            }
            border.MouseLeftButtonUp += (s2, e2) =>
            {
                ShowImageViewer(att);
                e2.Handled = true;
            };
            if (!removable)
            {
                border.Margin = new Thickness(0, 0, 6, 6);
                border.VerticalAlignment = VerticalAlignment.Top;
                return border;
            }
            var host = new Grid
            {
                Width = 52,
                Height = 52,
                Margin = new Thickness(0, 0, 6, 6),
                VerticalAlignment = VerticalAlignment.Top
            };
            host.Children.Add(border);
            var close = Theme.Button("");
            close.Content = Theme.CloseIcon(Brushes.White);
            close.Width = 18;
            close.Height = 18;
            close.Padding = new Thickness(0);
            close.Margin = new Thickness(0, 3, 3, 0);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Background = ChipCloseBg;
            close.BorderBrush = Brushes.Transparent;
            close.BorderThickness = new Thickness(0);
            close.ToolTip = "Gỡ ảnh đính kèm";
            close.Click += (s2, e2) => RemoveDraftAttachment(att);
            host.Children.Add(close);
            return host;
        }

        /// <summary>Chip file text/code: badge đuôi file + tên (ellipsis) +
        /// dung lượng; draft có nút × gỡ, thẻ user thì không.</summary>
        private Border TextFileChip(ChatAttachment att, bool removable)
        {
            string ext = System.IO.Path.GetExtension(att.Name ?? "").TrimStart('.').ToUpperInvariant();
            if (ext.Length == 0) ext = "FILE";
            if (ext.Length > 8) ext = ext.Substring(0, 8);
            var badgeText = Theme.Text(ext, 10, true);
            badgeText.Foreground = Theme.Accent;
            badgeText.LineHeight = 13;
            badgeText.TextWrapping = TextWrapping.NoWrap;
            var badge = new Border
            {
                Background = Theme.AccentSoftBg,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 2, 6, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = badgeText
            };

            var name = Theme.Text(string.IsNullOrEmpty(att.Name) ? "(không tên)" : att.Name, 11.5);
            name.LineHeight = 15;
            name.MaxWidth = 150;
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var size = Theme.Text(AttachmentRules.FormatSize(att.SizeBytes), 10.5, false, true);
            size.LineHeight = 13;
            size.TextWrapping = TextWrapping.NoWrap;
            var texts = new StackPanel
            {
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            texts.Children.Add(name);
            texts.Children.Add(size);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);
            Grid.SetColumn(texts, 1);
            grid.Children.Add(texts);
            if (removable)
            {
                var close = Theme.SmallIconButton(Theme.CloseIcon(), "Gỡ file đính kèm");
                close.Width = 20;
                close.Height = 20;
                close.Margin = new Thickness(3, 0, 0, 0);
                close.VerticalAlignment = VerticalAlignment.Center;
                close.Click += (s2, e2) => RemoveDraftAttachment(att);
                Grid.SetColumn(close, 2);
                grid.Children.Add(close);
            }

            string tip = AttachmentTooltip(att);
            if (!string.IsNullOrEmpty(att.TextContent))
                tip += " · " + att.TextContent.Length.ToString("N0") + " ký tự";
            return new Border
            {
                Background = Theme.SurfaceAltBrush,
                BorderBrush = Theme.BorderFaintBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 5, 5, 5),
                Margin = new Thickness(0, 0, 6, 6),
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = tip,
                Child = grid
            };
        }

        /// <summary>Ảnh cũ đã bị Core gỡ dữ liệu khỏi lịch sử: chip placeholder
        /// nói rõ thay vì thumbnail vỡ.</summary>
        private Border StrippedImageChip(ChatAttachment att)
        {
            var label = Theme.Text("Ảnh: " +
                (string.IsNullOrEmpty(att.Name) ? "(không tên)" : att.Name) +
                " (đã gỡ khỏi lịch sử để tiết kiệm token)", 11.5, false, true);
            label.LineHeight = 15;
            label.MaxWidth = 260;
            return new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Theme.BorderFaintBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 5, 8, 6),
                Margin = new Thickness(0, 0, 6, 6),
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = label.Text,
                Child = label
            };
        }

        /// <summary>Clip nội dung theo đúng bo góc của Border (ClipToBounds chỉ
        /// cắt chữ nhật, góc ảnh vẫn vuông thò ra ngoài viền bo).</summary>
        private static void ApplyRoundedClip(Border border, double radius)
        {
            border.SizeChanged += (s2, e2) =>
            {
                if (border.ActualWidth > 0 && border.ActualHeight > 0)
                    border.Clip = new RectangleGeometry(
                        new Rect(0, 0, border.ActualWidth, border.ActualHeight),
                        radius, radius);
            };
        }

        /// <summary>Đọc kích thước thật của ảnh từ header (không giải mã toàn
        /// bộ pixel) để tooltip hiện đúng W×H kể cả ảnh đính kèm từ file
        /// (Core để Width/Height = 0 ở đường đó).</summary>
        private static void EnsureImageSize(ChatAttachment att)
        {
            if (att == null || (att.Width > 0 && att.Height > 0) ||
                string.IsNullOrEmpty(att.DataBase64)) return;
            try
            {
                byte[] bytes = Convert.FromBase64String(att.DataBase64);
                using (var stream = new MemoryStream(bytes))
                {
                    var decoder = BitmapDecoder.Create(stream,
                        BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (decoder.Frames.Count > 0)
                    {
                        att.Width = decoder.Frames[0].PixelWidth;
                        att.Height = decoder.Frames[0].PixelHeight;
                    }
                }
            }
            catch { /* định dạng WPF không đọc được (WebP): giữ 0, tooltip bỏ qua kích thước */ }
        }

        private static BitmapImage DecodeImage(string base64, int decodePixelWidth)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                var image = new BitmapImage();
                using (var stream = new MemoryStream(bytes))
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    if (decodePixelWidth > 0) image.DecodePixelWidth = decodePixelWidth;
                    image.StreamSource = stream;
                    image.EndInit();
                }
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        /// <summary>Cửa sổ xem ảnh lớn: modal, nền tối, ảnh Fit trong khung,
        /// Esc hoặc click vào ảnh để đóng, tiêu đề + caption là tên file.</summary>
        private void ShowImageViewer(ChatAttachment att)
        {
            EnsureImageSize(att);
            var bitmap = DecodeImage(att.DataBase64, 0);
            if (bitmap == null)
            {
                SetStatus("Không mở được ảnh \"" +
                    (string.IsNullOrEmpty(att.Name) ? "(không tên)" : att.Name) +
                    "\" để xem lớn (định dạng này WPF không giải mã được, vd WebP) — ảnh vẫn gửi cho model bình thường.",
                    Theme.Warning);
                return;
            }
            double maxW = Math.Max(340, SystemParameters.WorkArea.Width - 80);
            double maxH = Math.Max(280, SystemParameters.WorkArea.Height - 80);
            double scale = Math.Min(1.0, Math.Min(
                (maxW - 24) / Math.Max(1, bitmap.PixelWidth),
                (maxH - 66) / Math.Max(1, bitmap.PixelHeight)));
            var dlg = new Window
            {
                Title = string.IsNullOrEmpty(att.Name) ? "Ảnh đính kèm" : att.Name,
                Width = Math.Max(340, bitmap.PixelWidth * scale + 24),
                Height = Math.Max(280, bitmap.PixelHeight * scale + 66),
                MinWidth = 320,
                MinHeight = 240,
                Background = ViewerBg,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            var root = new DockPanel();
            var caption = Theme.Text(AttachmentTooltip(att) + "  ·  Esc/click ảnh để đóng",
                11, false, true);
            caption.Foreground = Brushes.WhiteSmoke;
            caption.Opacity = 0.85;
            caption.TextWrapping = TextWrapping.NoWrap;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(12, 7, 12, 10);
            DockPanel.SetDock(caption, Dock.Bottom);
            root.Children.Add(caption);
            var image = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(12, 12, 12, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Click để đóng (Esc)"
            };
            image.MouseLeftButtonDown += (s2, e2) => dlg.Close();
            caption.MouseLeftButtonDown += (s2, e2) => dlg.Close();
            root.Children.Add(image);
            dlg.Content = root;
            dlg.PreviewKeyDown += (s2, e2) =>
            {
                if (e2.Key == Key.Escape) { e2.Handled = true; dlg.Close(); }
            };
            dlg.ShowDialog();
            if (_input != null) _input.Focus();
        }

        // ---------- Dán (Ctrl+V / chuột phải Paste) + kéo-thả ----------

        /// <summary>Ctrl+V: clipboard có ảnh thì đính kèm ảnh, có file thì
        /// đính kèm file, chỉ có text thì trả false để dán chữ bình thường.
        /// Clipboard đang bận (app khác giữ) thì báo warning thay vì ném lỗi.</summary>
        private bool TryPasteAttachments()
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    var source = Clipboard.GetImage();
                    if (source != null)
                    {
                        AddPastedImage(source);
                        return true;
                    }
                }
                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection files = Clipboard.GetFileDropList();
                    if (files != null && files.Count > 0)
                    {
                        var paths = new List<string>();
                        foreach (string file in files) paths.Add(file);
                        AddAttachmentFiles(paths);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatus("Không dán được từ clipboard (có thể đang bận): " + ex.Message,
                    Theme.Warning);
                return true;
            }
            return false;
        }

        /// <summary>Chuột phải > Paste / Shift+Insert: cùng luật với Ctrl+V,
        /// kiểm tra DataObject trước khi TextBox dán chữ.</summary>
        private void OnInputPasting(object sender, DataObjectPastingEventArgs e)
        {
            try
            {
                if (e.DataObject.GetDataPresent(DataFormats.Bitmap))
                {
                    var source = e.DataObject.GetData(DataFormats.Bitmap) as BitmapSource;
                    if (source != null)
                    {
                        e.CancelCommand();
                        AddPastedImage(source);
                        return;
                    }
                }
                if (e.DataObject.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = e.DataObject.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                    {
                        e.CancelCommand();
                        AddAttachmentFiles(files);
                    }
                }
            }
            catch (Exception ex)
            {
                e.CancelCommand();
                SetStatus("Không dán được từ clipboard (có thể đang bận): " + ex.Message,
                    Theme.Warning);
            }
        }

        /// <summary>Ảnh dán từ clipboard: cạnh dài quá 2048px thì thu nhỏ,
        /// encode PNG; PNG nặng hơn 4MB thì encode lại JPEG chất lượng 85
        /// (đổi Bgr24 bỏ kênh alpha) để không phình token/dung lượng gửi.</summary>
        private void AddPastedImage(BitmapSource source)
        {
            var errors = new List<string>();
            int added = 0;
            try
            {
                BitmapSource scaled = source;
                int width = source.PixelWidth;
                int height = source.PixelHeight;
                int longest = Math.Max(width, height);
                if (longest > 2048)
                {
                    double scale = 2048.0 / longest;
                    scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                    width = Math.Max(1, (int)Math.Round(width * scale));
                    height = Math.Max(1, (int)Math.Round(height * scale));
                }
                byte[] bytes = EncodeBitmap(new PngBitmapEncoder(), scaled);
                string ext = "png";
                string mime = "image/png";
                if (bytes.Length > 4 * 1024 * 1024)
                {
                    var rgb = new FormatConvertedBitmap(scaled, PixelFormats.Bgr24, null, 0);
                    bytes = EncodeBitmap(new JpegBitmapEncoder { QualityLevel = 85 }, rgb);
                    ext = "jpg";
                    mime = "image/jpeg";
                }
                string name = "anh-dan-" + DateTime.Now.ToString("HHmmss") + "." + ext;
                string error;
                var att = AttachmentRules.FromImageBytes(name, bytes, mime,
                    width, height, out error);
                if (att == null) errors.Add(error ?? "Không đính kèm được ảnh vừa dán.");
                else if (TryAddDraft(att, errors)) added++;
            }
            catch (Exception ex)
            {
                errors.Add("Không đính kèm được ảnh vừa dán: " + ex.Message);
            }
            ReportAttachResult(added, errors);
        }

        private static byte[] EncodeBitmap(BitmapEncoder encoder, BitmapSource source)
        {
            encoder.Frames.Add(BitmapFrame.Create(source));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }

        private void OnComposerDragOver(object sender, DragEventArgs e)
        {
            // Chỉ nhận kéo-thả FILE vào composer; kéo chữ vào ô nhập vẫn để
            // TextBox xử lý như cũ, không chặn.
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            if (_inputCard != null) _inputCard.BorderBrush = Theme.Accent;
        }

        private void OnComposerDragLeave(object sender, DragEventArgs e)
        {
            // Rê qua phần tử con trong thẻ cũng bắn DragLeave: còn nằm trong
            // khung thẻ thì giữ viền accent, tránh nhấp nháy.
            if (_inputCard != null)
            {
                Point p = e.GetPosition(_inputCard);
                if (p.X >= 0 && p.Y >= 0 &&
                    p.X <= _inputCard.ActualWidth && p.Y <= _inputCard.ActualHeight)
                    return;
            }
            RestoreComposerBorder();
        }

        private void OnComposerDrop(object sender, DragEventArgs e)
        {
            RestoreComposerBorder();
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            if (files != null && files.Length > 0) AddAttachmentFiles(files);
            if (_input != null) _input.Focus();
        }

        private void RestoreComposerBorder()
        {
            if (_inputCard == null) return;
            _inputCard.BorderBrush = _input != null && _input.IsKeyboardFocused
                ? Theme.Accent : Theme.BorderSoftBrush;
        }

        /// <summary>Chip ngữ cảnh trên ô nhập: mỗi @file/@thu-muc đang gõ hiện 1
        /// chip (đúng regex ExpandMentions của Agent, trùng thì gộp), lệnh tắt ở
        /// đầu prompt hiện chip tên lệnh. Không có gì thì hàng chip ẩn hẳn —
        /// composer không tốn chiều cao khi gõ thường.</summary>
        private void RefreshMentionChips()
        {
            if (_mentionBar == null || _input == null) return;
            _mentionBar.Children.Clear();
            string text = _input.Text ?? "";
            // Prompt dán cực dài: chỉ quét phần đầu cho chip (mention thật vẫn
            // được Agent nạp đủ), tránh regex + dựng chip mỗi phím gõ gây lag.
            string scan = text.Length > 20000 ? text.Substring(0, 20000) : text;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int hidden = 0;
            foreach (System.Text.RegularExpressions.Match m in
                System.Text.RegularExpressions.Regex.Matches(scan, @"@([\w\.\-/\\]+)"))
            {
                string mention = m.Groups[1].Value.TrimEnd('.', '/', '\\');
                if (mention.Length == 0 || !seen.Add(mention)) continue;
                if (_mentionBar.Children.Count >= 8) { hidden++; continue; }
                string label = "@" + mention;
                if (label.Length > 42) label = "@…" + label.Substring(label.Length - 40);
                _mentionBar.Children.Add(MentionChip(label));
            }
            if (hidden > 0) _mentionBar.Children.Add(MentionChip("+" + hidden + " @nữa"));
            string head = text.TrimStart();
            int sp = head.IndexOfAny(new[] { ' ', '\t', '\n', '\r' });
            string first = (sp < 0 ? head : head.Substring(0, sp)).ToLowerInvariant();
            if (first == "/fix" || first == "/test" || first == "/review" ||
                first == "/explain" || first == "/comment")
                _mentionBar.Children.Insert(0, MentionChip(first));
            _mentionBar.Visibility = _mentionBar.Children.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private Border MentionChip(string label)
        {
            var text = Theme.Text(label, 11, false);
            text.FontFamily = Theme.CodeFont;
            text.Foreground = Theme.Accent;
            text.TextWrapping = TextWrapping.NoWrap;
            return new Border
            {
                Background = Theme.AccentSoftBg,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 2, 8, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Child = text
            };
        }

        private void UpdateInputState()
        {
            bool hasText = !string.IsNullOrEmpty(_input.Text);
            bool hasAttach = _draftAttachments.Count > 0;
            _placeholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            RefreshMentionChips();
            // Chỉ làm mới dòng hint vision (rẻ) ở đây để đổi model/cài đặt là
            // hint đúng ngay; dựng lại chip chỉ khi thêm/gỡ đính kèm, tránh
            // giải mã thumbnail lại mỗi phím gõ.
            RefreshAttachHint();
            bool running = _cts != null;
            bool editing = _queue.EditingId != null;
            // Nút Gửi luôn bấm được khi có chữ HOẶC đính kèm: đang xử lý thì
            // gửi vào hàng đợi, đang sửa mục hàng đợi thì lưu bản sửa (icon
            // dấu tick, kể cả sửa thành rỗng để xóa mục).
            _sendBtn.IsEnabled = editing || hasAttach ||
                !string.IsNullOrWhiteSpace(_input.Text);
            if (editing != _sendIconIsCheck)
            {
                _sendIconIsCheck = editing;
                _sendBtn.Content = editing ? (UIElement)Theme.CheckIcon() : Theme.SendArrowIcon();
            }
            _sendBtn.ToolTip = editing
                ? "Lưu bản sửa mục hàng đợi (Enter) · Esc hủy"
                : running
                    ? "Thêm vào hàng đợi (Enter) — chạy sau lượt hiện tại · Shift+Enter xuống dòng"
                    : "Gửi yêu cầu (Enter) · Shift+Enter xuống dòng";
            _placeholder.Text = hasAttach
                ? "Mô tả thêm về tệp đính kèm (không bắt buộc)…"
                : editing
                    ? "Đang sửa mục hàng đợi…"
                    : running
                        ? "AI đang xử lý — gõ tiếp, Enter để vào hàng đợi…"
                        : "Mô tả việc cần làm, hoặc hỏi VibeLor…";
            _undoBtn.IsEnabled = !running;
            if (_gitBtn != null) _gitBtn.IsEnabled = !running; // panel Git không chạy song song agent
            _checkpointBtn.IsEnabled = !running;
            // Cài đặt + Lịch sử KHÔNG khóa khi đang xử lý (user chốt 30/12/2026):
            // xem/sửa cài đặt thoải mái (lưu giữa lượt thì áp từ lượt sau), xem
            // lịch sử thoải mái (mở phiên khác mới hỏi dừng lượt hiện tại).
            if (_historyBtn != null) _historyBtn.IsEnabled = true;
            if (_settingsBtn != null) _settingsBtn.IsEnabled = true;
            if (_newBtn != null) _newBtn.IsEnabled = !running;
            if (_modeCombo != null) _modeCombo.IsEnabled = !running;
            if (_approvalCombo != null) _approvalCombo.IsEnabled = !running;
            if (_modelCombo != null) _modelCombo.IsEnabled = !running;
        }

        private string ModelCaption()
        {
            return string.IsNullOrWhiteSpace(_settings.BaseUrl)
                ? "Chưa cấu hình API — bấm Cài đặt"
                : ApiClient.NormalizeBaseUrl(_settings.BaseUrl);
        }

        private void RefreshModelCaption()
        {
            string caption = ModelCaption();
            _modelLabel.Text = caption;
            _modelLabel.ToolTip = caption;
            RefreshModelComboFromCache();
        }

        /// <summary>Nạp dropdown model từ cache (mở VS là chọn được ngay);
        /// chưa có cache thì chỉ hiện model đang chọn, xổ dropdown mới tải.</summary>
        private void RefreshModelComboFromCache()
        {
            if (_modelCombo == null) return;
            var items = new System.Collections.Generic.List<string>();
            if (_settings.CachedModels != null && _settings.CachedModels.Count > 0 &&
                string.Equals(ApiClient.NormalizeBaseUrl(_settings.CachedModelsBaseUrl),
                    ApiClient.NormalizeBaseUrl(_settings.BaseUrl), StringComparison.OrdinalIgnoreCase))
            {
                items = ApiClient.FilterChatModels(
                    new System.Collections.Generic.List<string>(_settings.CachedModels), _settings.Model);
                _modelsLoadedFor = ApiClient.NormalizeBaseUrl(_settings.BaseUrl);
            }
            SetModelComboItems(items);
        }

        private void SetModelComboItems(System.Collections.Generic.List<string> items)
        {
            if (_modelCombo == null) return;
            if (!string.IsNullOrWhiteSpace(_settings.Model) &&
                !items.Exists(m => string.Equals(m, _settings.Model, StringComparison.OrdinalIgnoreCase)))
                items.Insert(0, _settings.Model);
            _suppressToolbarSync = true;
            try
            {
                _modelCombo.Items.Clear();
                foreach (var m in items) _modelCombo.Items.Add(m);
                _modelCombo.SelectedItem = _settings.Model;
                if (_modelCombo.SelectedIndex < 0 && _modelCombo.Items.Count > 0)
                    _modelCombo.SelectedIndex = 0;
            }
            finally { _suppressToolbarSync = false; }
        }

        private void OnModelComboSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressToolbarSync) return;
            string picked = _modelCombo.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(picked) ||
                string.Equals(picked, _settings.Model, StringComparison.Ordinal)) return;
            _settings.Model = picked;
            SaveSettingsSafe();
            RefreshAttachHint();
            SetStatus("Đã đổi model: " + picked, Theme.Success);
        }

        /// <summary>Tải list model khi xổ dropdown lần đầu (hoặc sau khi đổi
        /// Base URL trong Cài đặt): chọn ngay trong chat, không phải vào Cài đặt
        /// gõ tay. Lỗi thì giữ list cũ + báo ở dòng trạng thái.</summary>
        private async Task LoadChatModelsAsync()
        {
            if (_loadingModels || string.IsNullOrWhiteSpace(_settings.BaseUrl)) return;
            _loadingModels = true;
            string baseUrlAtStart = ApiClient.NormalizeBaseUrl(_settings.BaseUrl);
            SetStatus("Đang tải danh sách model…", Theme.Accent);
            try
            {
                var client = new ApiClient(_settings);
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    var models = await client.ListModelsAsync(cts.Token);
                    if (ApiClient.NormalizeBaseUrl(_settings.BaseUrl) != baseUrlAtStart) return;
                    _settings.CachedModels = models;
                    _settings.CachedModelsBaseUrl = baseUrlAtStart;
                    _modelsLoadedFor = _settings.CachedModelsBaseUrl;
                    SaveSettingsSafe();
                    SetModelComboItems(ApiClient.FilterChatModels(models, _settings.Model));
                    SetStatus(models.Count == 0
                        ? "Gateway không trả model nào — vào Cài đặt gõ tay."
                        : "Gateway có " + models.Count + " model — bấm để chọn.", Theme.Success);
                }
            }
            catch (Exception ex)
            {
                SetStatus("Chưa tải được list model: " + ex.Message, Theme.Warning);
            }
            finally { _loadingModels = false; }
        }

        private void SetStatus(string text, Brush dot)
        {
            _statusBase = text;
            _status.Text = text;
            _status.ToolTip = text;
            _statusDot.Fill = dot;
        }

        /// Đồng hồ sống: đang chạy bao lâu, im lặng bao lâu — user biết AI còn sống hay đang chờ gateway.
        private void TickHeartbeat()
        {
            if (_cts == null || _status == null) return;
            int elapsed = (int)(DateTime.UtcNow - _runStartedUtc).TotalSeconds;
            int idle = (int)(DateTime.UtcNow - _lastEventUtc).TotalSeconds;
            int idleLimit = Math.Max(15, _settings.StreamIdleTimeoutSeconds);
            string alive = idle < 8 ? "model đang phản hồi"
                : idle < 30 ? "đang chờ chữ tiếp theo " + idle + "s"
                : "chưa có phản hồi mới " + idle + "s — còn " + Math.Max(0, idleLimit - idle) +
                  "s nữa sẽ báo timeout im lặng";
            _status.Text = _statusBase + "  •  " + elapsed + "s  •  " + alive +
                (_queue.Count > 0 ? "  •  hàng đợi " + _queue.Count : "");
            _status.ToolTip = _status.Text;
            if (_statusDot != null)
                _statusDot.Fill = idle >= 30 ? Theme.Warning : Theme.Accent;
        }

        /// <summary>Hướng dẫn đầu chat bản GỌN (user chốt 31/12/2026): 2 dòng
        /// + vài chip gợi ý nhỏ 1 hàng, nút X đóng hẳn trong phiên này
        /// (chat mới hiện lại) — nhường diện tích cho nội dung chat, không
        /// còn thẻ dài mô tả tính năng như bản cũ.</summary>
        private void ShowWelcome()
        {
            if (_welcomeDismissed || _messages == null) return;
            var card = Theme.MessageCard();
            card.Background = Theme.UserCardBg;
            card.Padding = new Thickness(12, 8, 6, 9);
            card.Margin = new Thickness(12, 6, 12, 2);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var texts = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var title = Theme.Text("Sẵn sàng — mô tả việc cần làm ở ô dưới rồi Enter.", 12.5, true);
            title.LineHeight = 17;
            texts.Children.Add(title);
            var sub = Theme.Text(
                "Nút + / Ctrl+V / kéo-thả để đính kèm ảnh, file · lệnh tắt /fix /test /review /explain /comment · đang xử lý vẫn gửi tiếp vào hàng đợi.",
                11.5, false, true);
            sub.LineHeight = 16;
            sub.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(sub);
            Grid.SetRow(texts, 0);
            Grid.SetColumn(texts, 0);
            grid.Children.Add(texts);

            var closeBtn = Theme.SmallIconButton(Theme.CloseIcon(),
                "Đóng hướng dẫn (không hiện lại trong phiên này; chat mới sẽ hiện lại)");
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            closeBtn.Click += (s2, e2) =>
            {
                _welcomeDismissed = true;
                if (_welcomeCard != null && _messages != null)
                    _messages.Children.Remove(_welcomeCard);
                _welcomeCard = null;
                if (_input != null) _input.Focus();
            };
            Grid.SetRow(closeBtn, 0);
            Grid.SetColumn(closeBtn, 1);
            grid.Children.Add(closeBtn);

            var chips = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            foreach (var suggestion in new[]
            {
                new[] { "Giải thích solution", "Giải thích solution này giúp tôi" },
                new[] { "Build + sửa lỗi", "Build solution, tìm và sửa lỗi nếu có" },
                new[] { "Viết test", "Viết test cho file đang mở" }
            })
            {
                string promptText = suggestion[1];
                var chip = Theme.Chip(suggestion[0]);
                chip.Padding = new Thickness(8, 2, 8, 3);
                chip.Margin = new Thickness(0, 0, 6, 0);
                var chipLabel = chip.Content as TextBlock;
                if (chipLabel != null) { chipLabel.FontSize = 11.5; chipLabel.LineHeight = 14; }
                chip.Click += (s2, e2) =>
                {
                    _input.Text = promptText;
                    _input.Focus();
                    _input.CaretIndex = _input.Text.Length;
                };
                chips.Children.Add(chip);
            }
            Grid.SetRow(chips, 1);
            Grid.SetColumnSpan(chips, 2);
            grid.Children.Add(chips);

            card.Child = grid;
            _welcomeCard = card;
            _messages.Children.Add(card);

            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
                AddSystemCard("Chưa có Base URL. Bấm Cài đặt để nhập API (gateway nội bộ, Qwen 3.8) trước khi chat.");
        }

        public void OpenGit()
        {
            var win = new GitWindow(_settings, _storage, _host);
            var owner = Application.Current != null ? Application.Current.MainWindow : null;
            if (owner != null && owner.IsLoaded)
            {
                win.Owner = owner;
                win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            win.ShowDialog();
        }

        public void OpenSettings()
        {
            // Đang xử lý vẫn mở Cài đặt được (user chốt 30/12/2026): sửa + lưu
            // thoải mái, nhưng áp dụng từ lượt tiếp theo — lượt đang chạy giữ
            // nguyên model/gateway/quyền duyệt cũ, không nhảy cấu hình giữa chừng.
            bool running = _cts != null;
            string workspaceRoot = "", activeFile = "";
            try
            {
                if (_host != null) { workspaceRoot = _host.WorkspaceRoot; activeFile = _host.ActiveFilePath; }
            }
            catch { /* chưa mở solution: mục file luật dự án tự ghi rõ */ }
            var dlg = new SettingsWindow(_settings, _storage, running, workspaceRoot, activeFile);
            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            _settingsDialogOpen = true;
            bool? saved;
            try { saved = dlg.ShowDialog(); }
            finally { _settingsDialogOpen = false; }
            if (saved != true) return;
            // Lượt chạy có thể đã kết thúc trong lúc dialog mở (modal vẫn
            // bơm message): running chụp trước dialog là cũ. Kiểm tra lại
            // _cts, nếu đã hết chạy thì áp draft ngay, không để pending
            // treo tới hết lượt sau mới áp / bị SaveSettingsSafe ghi đè.
            if (running && _cts == null && dlg.SavedDraft != null)
                _settings.CopyFrom(dlg.SavedDraft);
            else if (running)
            {
                _pendingSettings = dlg.SavedDraft;
                AddSystemCard("Đã lưu cài đặt — áp dụng từ lượt tiếp theo (rule đang bật: " +
                    UserRules.EnabledCount(dlg.SavedDraft.Rules) + "), lượt đang chạy giữ nguyên cấu hình cũ.");
                return;
            }
            RecreateAgentPreservingHistory();
            AddSystemCard("Đã lưu cài đặt. Rule đang bật: " + UserRules.EnabledCount(_settings.Rules) +
                "/" + (_settings.Rules != null ? _settings.Rules.Count : 0) +
                " — AI áp dụng các rule đang bật từ lượt tiếp theo.");
            SyncApprovalCombo();
            RefreshModelCaption();
            RefreshAttachHint();
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
                SetStatus("Chưa cấu hình Base URL.", Theme.Warning);
            else
                SetStatus("Model: " + _settings.Model + " · " + ApiClient.NormalizeBaseUrl(_settings.BaseUrl), Theme.Success);
        }

        /// <summary>Tạo lại agent để ApiClient/resolved endpoint cũ không còn dùng; giữ lịch sử + token.</summary>
        private void RecreateAgentPreservingHistory()
        {
            var history = new System.Collections.Generic.List<ChatMessage>(_agent.History);
            var usage = _agent.TotalUsage;
            var lastUsage = _agent.LastUsage;
            long requests = _agent.RequestsWithUsage;
            _agent = NewAgent();
            _agent.History.AddRange(history);
            _agent.TotalUsage = usage;
            _agent.LastUsage = lastUsage;
            _agent.RequestsWithUsage = requests;
        }

        private void SyncApprovalCombo()
        {
            if (_approvalCombo == null) return;
            _suppressToolbarSync = true;
            try
            {
                _approvalCombo.SelectedIndex = Math.Max(0, Math.Min(3, (int)_settings.Approval));
            }
            finally { _suppressToolbarSync = false; }
        }

        /// <summary>Áp cài đặt đã lưu giữa lượt chạy, gọi khi lượt kết thúc.</summary>
        private void ApplyPendingSettings()
        {
            if (_pendingSettings == null) return;
            _settings.CopyFrom(_pendingSettings);
            _pendingSettings = null;
            RecreateAgentPreservingHistory();
            SyncApprovalCombo();
            RefreshModelCaption();
            RefreshAttachHint();
            AddSystemCard("Cài đặt mới đã áp dụng: " + _settings.Model + " · " +
                ApiClient.NormalizeBaseUrl(_settings.BaseUrl) + ".");
        }

        private void CancelActiveRun()
        {
            _activeRunId++;
            _renderTimer.Stop();
            _streamDirty = false;
            _streamingCard = null;
            _streamingText = null;
            _streamingPanel = null;
            _streamingBuffer.Clear();
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
            }
        }

        public void NewChat()
        {
            if (_cts != null)
            {
                AddSystemCard("Agent đang chạy — bấm Dừng trước khi mở chat mới (hàng đợi giữ nguyên).");
                return;
            }
            // Hàng đợi gắn với phiên này: chat mới là xóa queue, hỏi trước
            // để không mất công gõ các tin đang chờ.
            if (_queue.Count > 0 && MessageBox.Show(
                    "Còn " + _queue.Count + " tin trong hàng đợi của phiên này. Mở chat mới sẽ xóa hàng đợi. Tiếp tục?",
                    "VibeLor — Chat mới", MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning) != MessageBoxResult.OK)
                return;
            CancelActiveRun();
            _queue.Clear();
            _stashedDraft = null;
            _stashedDraftAttachments = null;
            _draftAttachments.Clear();
            RefreshAttachBar();
            _welcomeDismissed = false;
            _welcomeCard = null;
            RefreshQueueTray();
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
            // Lệnh chuột phải khi đang xử lý: vào hàng đợi thay vì bị chặn.
            // Đang sửa mục hàng đợi cũng vậy — không ghi đè bản sửa/nháp.
            if (_cts != null || _queue.EditingId != null)
            {
                // Lệnh chuột phải không mang đính kèm nháp theo (giữ hành vi
                // cũ): đính kèm trong khay vẫn chờ tin gửi tay tiếp theo.
                EnqueuePrompt(PromptShortcuts.Expand(prompt.Trim()), null,
                    _queue.EditingId == null);
                return;
            }
            // Không ghi đè bản nháp user đang gõ dở
            string task = string.IsNullOrWhiteSpace(_input.Text)
                ? prompt : _input.Text.Trim() + "\n\n" + prompt;
            _input.Text = "";
            await RunLoopAsync(PromptShortcuts.Expand(task.Trim()));
        }

        /// <summary>Vòng chạy: chạy một lượt, thành công thì tự lấy mục đầu
        /// hàng đợi chạy tiếp (FIFO) tới khi hết. Bấm Dừng/lỗi thì queue
        /// chuyển tạm dừng — giữ nguyên chờ bấm Tiếp tục, không chạy mù.
        /// Đính kèm đi theo từng lượt (kể cả tin chỉ có đính kèm, chữ trống).</summary>
        private async Task RunLoopAsync(string firstTask,
            List<ChatAttachment> firstAttachments = null)
        {
            string task = firstTask;
            var attachments = firstAttachments;
            while (!string.IsNullOrWhiteSpace(task) ||
                   (attachments != null && attachments.Count > 0))
            {
                bool ok = await RunOneAsync(task, attachments);
                if (!ok)
                {
                    // Chưa cấu hình API: tin chưa chạy không được mất — đẩy
                    // lại đầu hàng đợi kèm đính kèm, cấu hình xong bấm Tiếp
                    // tục là chạy.
                    if (string.IsNullOrWhiteSpace(_settings.BaseUrl) ||
                        string.IsNullOrWhiteSpace(_settings.Model))
                    {
                        if (!_queue.RequeueFront(task, attachments))
                            AddSystemCard("Hàng đợi đã đầy nên tin chưa cấu hình API không đẩy lại được — cấu hình xong gửi lại giúp tôi.");
                    }
                    if (_queue.Count > 0)
                    {
                        RefreshQueueTray();
                        AddSystemCard("Hàng đợi tạm dừng (" + _queue.Count +
                            " tin đang chờ) — bấm Tiếp tục trên ô nhập để chạy tiếp, hoặc xóa/sửa các mục trước.");
                    }
                    return;
                }
                QueuedPrompt next;
                if (!_queue.TryDequeueNext(out next))
                {
                    if (_queue.IsHeadHeldForEdit)
                        SetStatus("Mục đầu hàng đợi đang được sửa — lưu/hủy xong sẽ chạy tiếp.", Theme.Warning);
                    RefreshQueueTray();
                    return;
                }
                RefreshQueueTray();
                task = next.Text;
                attachments = next.Attachments;
            }
        }

        /// <summary>Chạy đúng một lượt. Trả về true khi xong bình thường
        /// (queue được chạy tiếp), false khi dừng/lỗi/chưa cấu hình API.</summary>
        private async Task<bool> RunOneAsync(string task,
            List<ChatAttachment> attachments = null)
        {
            if (_cts != null) return false;
            if (string.IsNullOrWhiteSpace(task) &&
                (attachments == null || attachments.Count == 0)) return false;
            task = task ?? "";
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl) || string.IsNullOrWhiteSpace(_settings.Model))
            {
                AddSystemCard("Chưa cấu hình API. Mở Cài đặt, nhập Base URL + API key + model rồi thử lại.");
                _queue.Pause("chưa cấu hình API");
                OpenSettings();
                return false;
            }

            // Không đụng ô nhập ở đây: bản nháp đang gõ dở / bản sửa mục
            // hàng đợi phải sống qua các lượt queue tự chạy. Thẻ user giữ
            // bản clone riêng để xem ảnh lớn được kể cả khi Core gỡ dữ liệu
            // ảnh khỏi lịch sử cũ.
            _autoScroll = true;
            AddUserCard(task, AttachmentRules.CloneList(attachments));

            int runId = ++_activeRunId;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _stopBtn.Visibility = Visibility.Visible;
            _stopBtn.IsEnabled = true;
            if (!_renderTimer.IsEnabled) _renderTimer.Start();
            UpdateInputState();
            RefreshQueueTray();
            _runStartedUtc = DateTime.UtcNow;
            _lastEventUtc = DateTime.UtcNow;
            SetStatus(_queue.Count > 0
                ? "Đang làm việc… (hàng đợi còn " + _queue.Count + ")"
                : "Đang làm việc…", Theme.Accent);
            _streamingCard = null;
            _streamingText = null;
            _streamingPanel = null;
            _streamingBuffer.Clear();
            _streamDirty = false;

            var currentAgent = _agent;
            var runAttachments = AttachmentRules.CloneList(attachments);
            bool ok = false;
            try
            {
                await Task.Run(async () =>
                {
                    await currentAgent.RunAsync(task, ev => OnAgentEvent(runId, ev),
                        cts.Token, runAttachments);
                });
                ok = runId == _activeRunId;
                if (ok)
                {
                    FinalizeStreamingCard();
                    SetStatus(_queue.Count > 0 && !_queue.IsPaused
                        ? "Xong — chạy tiếp hàng đợi…"
                        : "Xong.", Theme.Success);
                }
            }
            catch (OperationCanceledException)
            {
                if (runId == _activeRunId)
                {
                    FinalizeStreamingCard();
                    SetStatus("Đã dừng.", Theme.Warning);
                    AddSystemCard("Đã dừng theo yêu cầu. Thay đổi đã áp dụng vẫn giữ, bấm Undo hoặc Checkpoint để hoàn tác.");
                    _queue.Pause("đã bấm Dừng");
                }
            }
            catch (Exception ex)
            {
                if (runId == _activeRunId)
                {
                    FinalizeStreamingCard();
                    SetStatus("Lỗi.", Theme.Danger);
                    AddErrorCard(ex.Message);
                    _queue.Pause("lượt trước lỗi");
                }
            }
            finally
            {
                _renderTimer.Stop();
                cts.Dispose();
                if (_cts == cts) _cts = null;
                ApplyPendingSettings();
                _stopBtn.Visibility = Visibility.Collapsed;
                _stopBtn.IsEnabled = true;
                UpdateInputState();
                RefreshQueueTray();
                if (runId == _activeRunId)
                {
                    SaveSession();
                    // Có cài đặt chờ áp (lưu giữa lượt) thì bản draft trên đĩa
                    // mới hơn _settings cũ: ghi đè ở đây là mất cài đặt vừa lưu.
                    if (_pendingSettings == null && !_settingsDialogOpen)
                        SaveSettingsSafe(); // lưu resolved_base_url học được trong lượt
                    UpdateTokenLabel();
                    ScrollToEndIfPinned();
                    if (IsKeyboardFocusWithin) _input.Focus();
                }
            }
            return ok;
        }

        private void DrainPendingStreamText()
        {
            string pending;
            lock (_pendingLock)
            {
                if (_pendingStreamText.Length == 0) return;
                pending = _pendingStreamText.ToString();
                _pendingStreamText.Clear();
            }
            EnsureStreamingCard();
            _streamingBuffer.Append(pending);
            _streamDirty = true;
            if (!_renderTimer.IsEnabled) _renderTimer.Start();
        }

        private void OnAgentEvent(int runId, AgentEvent ev)
        {
            _lastEventUtc = DateTime.UtcNow;
            if (ev.Kind == "text")
            {
                // Gộp chunk: không BeginInvoke từng token làm ngập dispatcher
                lock (_pendingLock)
                {
                    _pendingStreamText.Append(ev.Text);
                    if (_streamDispatchScheduled) return;
                    _streamDispatchScheduled = true;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    lock (_pendingLock) _streamDispatchScheduled = false;
                    if (runId != _activeRunId) { lock (_pendingLock) _pendingStreamText.Clear(); return; }
                    try { DrainPendingStreamText(); } catch { }
                }));
                return;
            }
            var op = Dispatcher.BeginInvoke(new Action(() =>
            {
              try
              {
                if (runId != _activeRunId) return;
                DrainPendingStreamText();
                switch (ev.Kind)
                {
                    case "text":
                        break;
                    case "reasoning":
                        SetStatus("Đang suy luận…", Theme.Accent);
                        break;
                    case "tool_start":
                        FinalizeStreamingCard();
                        AddToolAction(ev.Call != null ? ev.Call.Name : null, ev.Text);
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                    case "tool_result":
                        AddToolResult(ev.Result, ev.Call != null ? ev.Call.Name : null);
                        break;
                    case "usage":
                        // Cộng delta (đã khử trùng snapshot) vào thống kê bền
                        // vững ngay khi gateway trả usage: đóng VS giữa lượt
                        // cũng không mất số token đã tiêu.
                        try
                        {
                            _tokenStats = _storage.RecordTokenUsage(
                                _settings.Model, ev.UsageDelta, ev.UsageIsNewRequest);
                        }
                        catch { /* thống kê lỗi không được phá lượt chat */ }
                        UpdateTokenLabel();
                        break;
                    case "error":
                        FinalizeStreamingCard();
                        AddErrorCard(ev.Text);
                        break;
                    case "system":
                        if (!string.IsNullOrEmpty(ev.Text)) AddSystemCard(ev.Text);
                        break;
                    case "step":
                        SetStatus(ev.Text + "…", Theme.Accent);
                        break;
                    case "done":
                        FinalizeStreamingCard();
                        break;
                }
              }
              catch (Exception ex) { try { AddErrorCard(ex.Message); } catch { } }
            }));
            if (op == null) return;
        }

        private void FlushStreamingRender()
        {
            if (!_streamDirty || _streamingText == null)
            {
                // Đang chạy vẫn giữ timer cho heartbeat (đồng hồ sống), chỉ
                // dừng khi hết lượt — chờ gateway/tool dài vẫn phải tick.
                if (_cts == null) _renderTimer.Stop();
                return;
            }
            // Đang bôi đen chọn chữ để copy thì KHÔNG dựng lại document dưới
            // tay người dùng (dựng lại là mất vùng chọn giữa chừng) — giữ
            // nguyên hiển thị, bỏ chọn xong lượt tick sau tự render bù;
            // stream kết thúc thì FinalizeStreamingCard dựng bản đầy đủ.
            if (_streamingText.Selection != null && !_streamingText.Selection.IsEmpty)
                return;
            _streamDirty = false;
            string snapshot = _streamingBuffer.ToString();
            if (snapshot.Length > 60000)
            {
                // Trả lời rất dài: hiển thị đuôi dạng text thuần để không treo UI render markdown O(n^2)
                var para = Theme.Para();
                para.Inlines.Add(new Run("…(phần đầu đã cắt khi hiển thị)\n" + snapshot.Substring(snapshot.Length - 60000)));
                _streamingText.Document.Blocks.Clear();
                _streamingText.Document.Blocks.Add(para);
            }
            else RenderMarkdown(_streamingText, snapshot);
            ScrollToEndIfPinned();
        }

        private void EnsureStreamingCard()
        {
            if (_streamingCard != null) return;
            _streamingPanel = new StackPanel();
            _streamingPanel.Children.Add(Theme.RoleHeader("VibeLor", Theme.AccentGradient, "Trả lời"));
            _streamingText = Theme.SelectableText();
            Theme.ForwardMouseWheel(_streamingText, _scroll);
            _streamingText.ContextMenu = Theme.SelectionCopyMenu(_streamingText,
                () => _streamingBuffer.ToString(), "Sao chép toàn bộ câu trả lời");
            _streamingPanel.Children.Add(_streamingText);
            _streamingCard = Theme.MessageCard();
            _streamingCard.ContextMenu = Theme.CopyMenu(() => _streamingBuffer.ToString());
            _streamingCard.Child = _streamingPanel;
            _messages.Children.Add(_streamingCard);
            ScrollToEndIfPinned();
        }

        /// <summary>Stream xong: dựng lại thẻ AI thành block thật (đoạn văn +
        /// code block có header/copy/tô màu) thay cho text phẳng lúc đang stream.</summary>
        private void FinalizeStreamingCard()
        {
            DrainPendingStreamText();
            if (_streamingPanel == null || _streamingCard == null)
            {
                _streamingBuffer.Clear();
                return;
            }
            string snapshot = _streamingBuffer.ToString();
            var panel = _streamingPanel;
            var card = _streamingCard;
            _streamingPanel = null;
            _streamingCard = null;
            _streamingText = null;
            _streamingBuffer.Clear();
            _streamDirty = false;
            if (snapshot.Trim().Length == 0)
            {
                _messages.Children.Remove(card);
                return;
            }
            // Bỏ hộp stream phẳng (phần tử cuối), giữ RoleHeader ở đầu.
            while (panel.Children.Count > 1)
                panel.Children.RemoveAt(panel.Children.Count - 1);
            string shown = snapshot.Length > 60000
                ? snapshot.Substring(0, 60000) + "\n\n…(phần sau đã cắt khi hiển thị, chuột phải Sao chép để lấy toàn bộ)"
                : snapshot;
            RenderMarkdownBlocks(panel, shown);
            card.ContextMenu = Theme.CopyMenu(() => snapshot);
            ScrollToEndIfPinned();
        }

        /// <summary>Thẻ người dùng: nền tint accent rất nhạt trên nền chính
        /// (không hộp sáng), đính kèm hiện ngay dưới header (thumbnail ảnh
        /// bấm xem lớn + chip file text), chữ trống thì không render markdown
        /// rỗng. Lịch sử nạp lại truyền m.Attachments: ảnh đã gỡ dữ liệu
        /// hiện chip placeholder nói rõ.</summary>
        private void AddUserCard(string text, List<ChatAttachment> attachments = null)
        {
            var card = Theme.MessageCard();
            card.Background = Theme.UserCardBg;
            card.Padding = new Thickness(12, 9, 12, 10);
            card.Margin = new Thickness(12, 5, 12, 5);
            string copyText = text ?? "";
            card.ContextMenu = Theme.CopyMenu(() => copyText);
            var panel = new StackPanel();
            panel.Children.Add(Theme.RoleHeader("Bạn", Theme.Accent, "Yêu cầu"));
            if (attachments != null && attachments.Count > 0)
            {
                var bar = new WrapPanel
                {
                    Margin = new Thickness(0, 0, 0,
                        string.IsNullOrWhiteSpace(text) ? 0 : 2)
                };
                foreach (var att in attachments)
                {
                    if (att == null) continue;
                    if (att.IsImage && string.IsNullOrEmpty(att.DataBase64))
                        bar.Children.Add(StrippedImageChip(att));
                    else if (att.IsImage)
                        bar.Children.Add(BuildImageThumb(att, false, false));
                    else
                        bar.Children.Add(TextFileChip(att, false));
                }
                if (bar.Children.Count > 0) panel.Children.Add(bar);
            }
            if (!string.IsNullOrWhiteSpace(text))
                RenderMarkdownBlocks(panel, text);
            card.Child = panel;
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        /// <summary>Thông báo/lỗi gọn một dòng (chấm màu + nhãn đậm cùng họ
        /// màu + nội dung), không header vai trò cao như thẻ chat — đây là
        /// dòng phụ, không được tranh diện tích với trả lời/hành động.</summary>
        private void AddNoticeCard(string label, Brush color, string text, bool dangerText)
        {
            var card = Theme.AccentCard(color);
            card.Margin = new Thickness(12, 3, 12, 3);
            card.ContextMenu = Theme.CopyMenu(() => text);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = color,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 8, 0)
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);
            // Chọn/copy từng đoạn được như câu trả lời (lỗi dài hay cần copy
            // một đoạn để gửi đi hỏi).
            var tb = Theme.SelectableText();
            if (!dangerText) tb.Document.Foreground = Theme.MutedBrush;
            var para = Theme.Para();
            para.Inlines.Add(new Run(label + ": ") { Foreground = color, FontWeight = FontWeights.SemiBold });
            var body = new Run(DisplayText.Sanitize(text));
            if (dangerText) body.Foreground = Theme.Danger;
            para.Inlines.Add(body);
            tb.Document.Blocks.Add(para);
            Theme.ForwardMouseWheel(tb, _scroll);
            tb.ContextMenu = Theme.SelectionCopyMenu(tb, () => text);
            Grid.SetColumn(tb, 1);
            grid.Children.Add(tb);
            Theme.SetAccentCardContent(card, grid);
            _messages.Children.Add(card);
            ScrollToEndIfPinned();
        }

        private void AddSystemCard(string text)
        {
            AddNoticeCard("Thông báo", Theme.Warning, text, false);
        }

        private void AddErrorCard(string text)
        {
            AddNoticeCard("Lỗi", Theme.Danger, text, true);
        }

        /// <summary>Nhãn chức năng tiếng Việt cho từng tool, để nhận diện rõ
        /// AI đang thực hiện hành động gì (kèm tên tool gốc dạng chip mono).</summary>
        private static string ToolLabel(string toolName)
        {
            switch (toolName)
            {
                case "read_file": return "Đọc file";
                case "list_files": return "Liệt kê file";
                case "search_text": return "Tìm trong code";
                case "edit_file": return "Sửa file";
                case "write_file": return "Ghi file";
                case "create_file": return "Tạo file";
                case "delete_file": return "Xóa file";
                case "run_terminal": return "Chạy lệnh";
                case "build_solution": return "Build";
                case "run_tests": return "Chạy test";
                case "git_status": return "Git status";
                case "git_diff": return "Git diff";
                case "git_log": return "Git log";
                case "git_branch": return "Git branch";
                case "git_remote": return "Git remote";
                case "git_add": return "Git add";
                case "git_commit": return "Git commit";
                case "git_fetch": return "Git fetch";
                case "git_pull": return "Git pull";
                case "git_push": return "Git push";
                case "git_merge": return "Git merge";
                case "git_rebase": return "Git rebase";
                case "git_stash": return "Git stash";
                case "git_restore": return "Git restore";
                case "git_reset": return "Git reset";
                case "git_tag": return "Git tag";
                case "git_cherry_pick": return "Git cherry-pick";
                case "git_revert": return "Git revert";
                case "git_clean": return "Git clean";
                case "git_init": return "Git init";
                case "git_clone": return "Git clone";
                case "get_diagnostics": return "Đọc lỗi (Error List)";
                case "open_file": return "Mở file";
                case "ask_user_options": return "Hỏi chọn phương án";
                default: return string.IsNullOrEmpty(toolName) ? "Hành động" : toolName;
            }
        }

        // Khối hành động đang gom: các tool liên tiếp (1 prompt AI thường
        // chạy rất nhiều hành động) xếp chung một khối, mỗi hành động đúng
        // MỘT dòng ~26px — chấm trạng thái + tên hành động + file/lệnh rút
        // gọn + thống kê diff + Xong/Lỗi/Đang chạy + pill Chi tiết/Diff bấm
        // mới xổ nội dung. Bản cũ mỗi hành động một thẻ ~100px (badge + chip
        // tool + dòng chi tiết + dòng kết quả + expander chữ đen) tốn diện
        // tích và lạc tông màu (user chê 30/12/2026).
        private Border _actionGroupCard;
        private StackPanel _actionGroup;
        private TextBlock _pendingToolStatus;
        private TextBlock _pendingToolStats;
        private Ellipse _pendingToolDot;
        private Border _pendingToolToggleSlot;
        private Border _pendingToolBodyHost;

        /// <summary>Chi tiết rút gọn cạnh tên hành động: bỏ động từ trùng nhãn
        /// ("Sửa Forms/X.cs" -> "Forms/X.cs"), trùng nhãn/tên tool thì ẩn.</summary>
        private static string ToolDetail(string toolName, string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            string t = title.Trim();
            foreach (string prefix in new[]
            {
                "Đọc ", "Liệt kê ", "Tìm ", "Ghi ", "Tạo ", "Sửa ", "Xóa ",
                "Chạy: ", "Build ", "Chạy test ", "Hỏi chọn phương án: "
            })
            {
                if (t.StartsWith(prefix, StringComparison.Ordinal))
                {
                    t = t.Substring(prefix.Length).Trim();
                    break;
                }
            }
            if (t.Length == 0 ||
                string.Equals(t, toolName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, ToolLabel(toolName), StringComparison.OrdinalIgnoreCase))
                return null;
            return t;
        }

        private void AddToolAction(string toolName, string title)
        {
            // Gom vào khối hành động nếu nó vẫn là phần tử cuối của chat;
            // có thẻ chat/thông báo chen giữa thì mở khối mới.
            if (_actionGroup == null || _messages.Children.Count == 0 ||
                _messages.Children[_messages.Children.Count - 1] != _actionGroupCard)
            {
                _actionGroup = new StackPanel();
                // Khối hành động trong suốt hòa vào nền chat (không hộp sáng
                // + viền như bản cũ): chấm trạng thái + nhãn đậm + đường kẻ
                // mảnh giữa các dòng là đủ phân biệt.
                _actionGroupCard = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    Margin = new Thickness(12, 2, 12, 2),
                    SnapsToDevicePixels = true,
                    Child = _actionGroup
                };
                _messages.Children.Add(_actionGroupCard);
            }
            if (_actionGroup.Children.Count > 0)
            {
                _actionGroup.Children.Add(new Border
                {
                    Height = 1,
                    Background = Theme.BorderFaintBrush,
                    Opacity = 0.6,
                    Margin = new Thickness(17, 0, 2, 0)
                });
            }

            var item = new StackPanel();
            item.ContextMenu = Theme.CopyMenu(() => title);
            var row = new Grid { Margin = new Thickness(2, 3, 2, 3) };
            for (int i = 0; i < 6; i++)
                row.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
                });

            _pendingToolDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = Theme.Accent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_pendingToolDot, 0);
            row.Children.Add(_pendingToolDot);

            var label = Theme.Text(ToolLabel(toolName), 12, true);
            label.LineHeight = 16;
            label.VerticalAlignment = VerticalAlignment.Center;
            if (!string.IsNullOrEmpty(toolName)) label.ToolTip = toolName;
            Grid.SetColumn(label, 1);
            row.Children.Add(label);

            string detail = ToolDetail(toolName, title);
            if (detail != null)
            {
                var detailTb = Theme.Text(detail, 11, false, true);
                detailTb.FontFamily = Theme.CodeFont;
                detailTb.LineHeight = 15;
                detailTb.Margin = new Thickness(8, 0, 0, 0);
                detailTb.VerticalAlignment = VerticalAlignment.Center;
                detailTb.TextWrapping = TextWrapping.NoWrap;
                detailTb.TextTrimming = TextTrimming.CharacterEllipsis;
                detailTb.ToolTip = title;
                Grid.SetColumn(detailTb, 2);
                row.Children.Add(detailTb);
            }

            _pendingToolStats = new TextBlock
            {
                FontSize = 11,
                FontFamily = Theme.UiFont,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_pendingToolStats, 3);
            row.Children.Add(_pendingToolStats);

            _pendingToolStatus = Theme.Text("Đang chạy…", 11, true);
            _pendingToolStatus.LineHeight = 15;
            _pendingToolStatus.Foreground = Theme.Accent;
            _pendingToolStatus.Margin = new Thickness(8, 0, 0, 0);
            _pendingToolStatus.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_pendingToolStatus, 4);
            row.Children.Add(_pendingToolStatus);

            _pendingToolToggleSlot = new Border { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_pendingToolToggleSlot, 5);
            row.Children.Add(_pendingToolToggleSlot);

            item.Children.Add(row);
            _pendingToolBodyHost = new Border
            {
                Margin = new Thickness(17, 1, 2, 7),
                Visibility = Visibility.Collapsed
            };
            item.Children.Add(_pendingToolBodyHost);
            _actionGroup.Children.Add(item);
            ScrollToEndIfPinned();
        }

        private void AddToolResult(ToolResult result, string toolName)
        {
            if (result == null) return;
            string body = result.Change != null ? result.Change.Diff : result.Output;
            if (_pendingToolStatus == null)
                AddToolAction(toolName, result.Change != null ? result.Change.Path : "");
            var status = _pendingToolStatus;
            var stats = _pendingToolStats;
            var dot = _pendingToolDot;
            var toggleSlot = _pendingToolToggleSlot;
            var bodyHost = _pendingToolBodyHost;
            _pendingToolStatus = null;
            _pendingToolStats = null;
            _pendingToolDot = null;
            _pendingToolToggleSlot = null;
            _pendingToolBodyHost = null;

            status.Text = result.IsError ? "Lỗi" : "Xong";
            status.Foreground = result.IsError ? Theme.Danger : Theme.Success;
            dot.Fill = result.IsError ? Theme.Danger : Theme.Success;

            bool isDiff = result.Change != null && !string.IsNullOrEmpty(result.Change.Diff);
            if (isDiff)
            {
                int added, removed;
                Theme.CountDiffStats(result.Change.Diff, out added, out removed);
                if (added > 0 || removed > 0)
                {
                    stats.Inlines.Add(new Run("+" + added) { Foreground = Theme.Success, FontWeight = FontWeights.SemiBold });
                    stats.Inlines.Add(new Run(" −" + removed) { Foreground = Theme.Danger, FontWeight = FontWeights.SemiBold });
                }
            }

            if (!string.IsNullOrEmpty(body))
            {
                // Chi tiết/diff chọn/copy từng đoạn được như text thường.
                var tb = Theme.SelectableText(11.5, Theme.CodeFont, 16);
                tb.Padding = new Thickness(8, 6, 8, 7);
                tb.MaxHeight = 300;
                tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                tb.HorizontalScrollBarVisibility = isDiff ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                string shown = body.Length > 20000
                    ? body.Substring(0, 20000) + "\n…(đã cắt phần hiển thị, chuột phải Sao chép toàn bộ để lấy đủ)"
                    : body;
                var para = Theme.Para(11.5);
                para.LineHeight = 16;
                if (isDiff)
                {
                    Theme.RenderDiffLines(para.Inlines, shown, false);
                    tb.Document.PageWidth = LongestLineWidth(shown, 11.5);
                }
                else para.Inlines.Add(new Run(shown));
                tb.Document.Blocks.Add(para);
                Theme.ForwardMouseWheelAtBoundary(tb, _scroll);
                string wholeBody = body;
                tb.ContextMenu = Theme.SelectionCopyMenu(tb, () => wholeBody, "Sao chép toàn bộ chi tiết");
                bodyHost.Child = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Background = Theme.CodeBrush,
                    BorderBrush = Theme.BorderFaintBrush,
                    Padding = new Thickness(0),
                    Child = tb
                };

                System.Windows.Shapes.Path chevron;
                var toggle = Theme.DetailToggle(isDiff ? "Diff" : "Chi tiết", out chevron);
                toggle.Click += (s, e) =>
                {
                    bool open = bodyHost.Visibility != Visibility.Visible;
                    bodyHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    chevron.RenderTransform = new RotateTransform(open ? 90 : 0);
                };
                toggleSlot.Child = toggle;
                // Lỗi thì tự xổ để thấy lý do ngay, vẫn thu lại được bằng pill.
                if (result.IsError)
                {
                    bodyHost.Visibility = Visibility.Visible;
                    chevron.RenderTransform = new RotateTransform(90);
                }
            }
            ScrollToEndIfPinned();
        }

        /// <summary>Bề rộng trang cho code/diff không xuống dòng: ước lượng
        /// theo dòng dài nhất (Consolas ~0,62em/ký tự, lấy dư) để dòng dài
        /// cuộn ngang thay vì bị bẻ dòng như text thường.</summary>
        private static double LongestLineWidth(string text, double fontSize)
        {
            int longest = 0;
            foreach (string line in (text ?? "").Replace("\r\n", "\n").Split('\n'))
                if (line.Length > longest) longest = line.Length;
            return Math.Min(24000, longest * fontSize * 0.62 + 32);
        }

        /// <summary>Markdown nhẹ khi đang stream (1 đoạn văn chọn được, rẻ):
        /// khối ```code``` hiện font mono nền code, **đậm**, `code` nội dòng,
        /// tiêu đề #. Stream xong thì FinalizeStreamingCard dựng lại thành
        /// block thật.</summary>
        private void RenderMarkdown(RichTextBox target, string text)
        {
            var para = Theme.Para();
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
                        Background = Theme.CodeBrush
                    };
                    para.Inlines.Add(run);
                }
                else
                {
                    AddInlineMarkdown(para.Inlines, parts[i]);
                }
            }
            target.Document.Blocks.Clear();
            target.Document.Blocks.Add(para);
        }

        /// <summary>Dựng nội dung tin nhắn thành MỘT document chọn được:
        /// đoạn văn/tiêu đề/danh sách là Paragraph, CODE BLOCK thật (thẻ nền
        /// code, header ngôn ngữ + nút icon sao chép, cuộn ngang riêng, tô
        /// màu cú pháp) nhúng dạng BlockUIContainer — kéo dê chọn/copy từng
        /// đoạn như text thường, kéo qua nhiều đoạn văn trong cùng câu trả
        /// lời cũng được; trong code block chọn riêng từng đoạn code
        /// (user chốt 30/12/2026).</summary>
        private void RenderMarkdownBlocks(StackPanel panel, string text)
        {
            var box = Theme.SelectableText();
            Theme.ForwardMouseWheel(box, _scroll);
            string whole = text ?? "";
            box.ContextMenu = Theme.SelectionCopyMenu(box, () => whole, "Sao chép toàn bộ tin nhắn");
            var doc = box.Document;
            string[] lines = whole.Replace("\r\n", "\n").Split('\n');
            var paragraph = new System.Collections.Generic.List<string>();
            int i = 0;
            while (i < lines.Length)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("```"))
                {
                    FlushParagraph(doc, paragraph);
                    string lang = trimmed.Substring(3).Trim();
                    var code = new StringBuilder();
                    i++;
                    while (i < lines.Length && !lines[i].TrimStart().StartsWith("```"))
                    {
                        code.AppendLine(lines[i]);
                        i++;
                    }
                    i++; // bỏ dòng ``` đóng (nếu có)
                    doc.Blocks.Add(new BlockUIContainer(
                        BuildCodeBlock(lang, code.ToString().TrimEnd('\n', '\r')))
                    {
                        Margin = new Thickness(0, 3, 0, 8)
                    });
                    continue;
                }
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    FlushParagraph(doc, paragraph);
                    i++;
                    continue;
                }
                paragraph.Add(lines[i]);
                i++;
            }
            FlushParagraph(doc, paragraph);
            if (doc.Blocks.Count == 0) doc.Blocks.Add(Theme.Para());
            panel.Children.Add(box);
        }

        private void FlushParagraph(FlowDocument doc, System.Collections.Generic.List<string> lines)
        {
            if (lines.Count == 0) return;
            var para = Theme.Para();
            para.Margin = new Thickness(0, 1, 0, 5);
            for (int i = 0; i < lines.Count; i++)
            {
                string line;
                bool heading = IsMarkdownHeading(lines[i], out line);
                string shown = line;
                string t = shown.TrimStart();
                if (!heading && (t.StartsWith("- ") || t.StartsWith("* ")))
                    shown = "•  " + t.Substring(2);
                AddBoldAndCode(para.Inlines, shown, heading);
                if (i < lines.Count - 1) para.Inlines.Add(new LineBreak());
            }
            doc.Blocks.Add(para);
            lines.Clear();
        }

        private Border BuildCodeBlock(string lang, string code)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Background = Theme.CodeBrush,
                BorderBrush = Theme.BorderFaintBrush,
                Padding = new Thickness(0)
            };
            var stack = new StackPanel();

            var headRow = new Grid { Margin = new Thickness(10, 5, 6, 3) };
            headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var langLabel = Theme.Text(string.IsNullOrWhiteSpace(lang) ? "CODE" : lang.ToUpperInvariant(),
                10.5, true, true);
            langLabel.FontFamily = Theme.CodeFont;
            langLabel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(langLabel, 0);
            headRow.Children.Add(langLabel);
            string codeCopy = code;
            // Nút sao chép dạng icon (user chốt 30/12/2026): bấm xong icon đổi
            // dấu tick xanh + tooltip "Đã chép" 1,5 giây rồi về icon cũ.
            var copyBtn = Theme.SmallIconButton(Theme.CopyIcon(), "Sao chép code");
            // Không cướp focus bàn phím khỏi ô nhập/selection khi bấm copy.
            copyBtn.Focusable = false;
            DispatcherTimer revert = null;
            copyBtn.Click += (s, e) =>
            {
                // TryCopyText tự thử lại khi clipboard bị khóa chớp nhoáng;
                // vẫn không chép được thì báo rõ ở dòng trạng thái thay vì
                // im lặng (user yêu cầu chắc chắn nút copy dùng được
                // 31/12/2026 — gốc lỗi cũ là IsDocumentEnabled=false ép
                // nút disabled, xem Theme.SelectableText).
                if (!Theme.TryCopyText(codeCopy))
                {
                    copyBtn.ToolTip = "Chưa chép được — bấm lại";
                    SetStatus("Chưa chép được code (clipboard đang bận) — bấm lại nút sao chép.", Theme.Warning);
                    return;
                }
                copyBtn.Content = Theme.CheckIcon(Theme.Success);
                copyBtn.ToolTip = "Đã chép";
                if (revert != null) revert.Stop();
                revert = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                revert.Tick += (s2, e2) =>
                {
                    revert.Stop();
                    copyBtn.Content = Theme.CopyIcon();
                    copyBtn.ToolTip = "Sao chép code";
                };
                revert.Start();
            };
            Grid.SetColumn(copyBtn, 1);
            headRow.Children.Add(copyBtn);
            stack.Children.Add(headRow);

            var divider = Theme.Divider();
            divider.Margin = new Thickness(0);
            stack.Children.Add(divider);

            // Code chọn/copy từng đoạn được (kéo dê như text thường), dòng
            // dài cuộn ngang riêng trong hộp, không bẻ dòng.
            var tb = Theme.SelectableText(12, Theme.CodeFont, 17);
            tb.Padding = new Thickness(10, 7, 10, 9);
            tb.MaxHeight = 380;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.Document.PageWidth = LongestLineWidth(code, 12);
            var codePara = Theme.Para(12);
            codePara.LineHeight = 17;
            RenderCodeWithSyntax(codePara.Inlines, code, lang);
            tb.Document.Blocks.Add(codePara);
            Theme.ForwardMouseWheelAtBoundary(tb, _scroll);
            tb.ContextMenu = Theme.SelectionCopyMenu(tb, () => codeCopy, "Sao chép toàn bộ code");
            stack.Children.Add(tb);
            card.Child = stack;
            card.ContextMenu = Theme.CopyMenu(() => codeCopy);
            return card;
        }

        private static readonly Brush SyntaxKeyword = FrozenBrush(0x9D, 0x6B, 0xE8);
        private static readonly Brush SyntaxString = FrozenBrush(0xC0, 0x6A, 0x2B);
        private static readonly Brush SyntaxNumber = FrozenBrush(0x2E, 0x9E, 0x6B);

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>Tô màu cú pháp nhẹ bằng regex (từ khóa/chuỗi/số/chú thích),
        /// đủ phân biệt code với text thường, không cần thư viện ngoài.</summary>
        private static void RenderCodeWithSyntax(InlineCollection inlines, string code, string lang)
        {
            inlines.Clear();
            string l = (lang ?? "").ToLowerInvariant();
            bool hashComment = l == "python" || l == "py" || l == "bash" || l == "sh" ||
                               l == "powershell" || l == "ps1" || l == "yaml" || l == "yml" || l == "ruby";
            string pattern =
                "(?<comment>//[^\\n]*|/\\*[\\s\\S]*?\\*/" + (hashComment ? "|#[^\\n]*" : "") + ")" +
                "|(?<string>\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'|`(?:\\\\.|[^`\\\\])*`)" +
                "|(?<number>\\b\\d+(?:\\.\\d+)?\\b)" +
                "|(?<keyword>\\b(?:public|private|protected|internal|static|void|class|interface|struct|enum|namespace|using|return|if|else|for|foreach|while|do|switch|case|break|continue|new|var|let|const|function|async|await|try|catch|finally|throw|throws|extends|implements|abstract|virtual|override|sealed|readonly|event|delegate|get|set|this|base|super|null|true|false|def|import|from|export|default|in|of|typeof|instanceof|int|string|bool|double|float|long|short|byte|char|object|decimal|uint|ulong|void|yield|lock|unsafe|extern|operator|params|ref|out|is|as|typeof|sizeof|checked|unchecked|goto|sizeof|stackalloc|fixed|implicit|explicit|volatile|transient|synchronized|native|final|package|func|go|defer|chan|map|range|select|fn|mut|impl|trait|pub|match|where|when|then|end|begin|module|require|include|echo|print|printf|scanf|sizeof|typedef|union|signed|unsigned|register|auto|inline|restrict|_Bool|_Complex)\\b)";
            var regex = new System.Text.RegularExpressions.Regex(pattern);
            int pos = 0;
            foreach (System.Text.RegularExpressions.Match m in regex.Matches(code))
            {
                if (m.Index > pos)
                    inlines.Add(new Run(code.Substring(pos, m.Index - pos)));
                var run = new Run(m.Value);
                if (m.Groups["comment"].Success)
                {
                    run.Foreground = Theme.MutedBrush;
                    run.FontStyle = FontStyles.Italic;
                }
                else if (m.Groups["string"].Success) run.Foreground = SyntaxString;
                else if (m.Groups["number"].Success) run.Foreground = SyntaxNumber;
                else if (m.Groups["keyword"].Success)
                {
                    run.Foreground = SyntaxKeyword;
                    run.FontWeight = FontWeights.SemiBold;
                }
                inlines.Add(run);
                pos = m.Index + m.Length;
            }
            if (pos < code.Length)
                inlines.Add(new Run(code.Substring(pos)));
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

        private void AddInlineMarkdown(InlineCollection inlines, string text)
        {
            foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line;
                bool heading = IsMarkdownHeading(rawLine, out line);
                AddBoldAndCode(inlines, line, heading);
                inlines.Add(new LineBreak());
            }
            if (inlines.Count > 0)
            {
                var last = inlines.LastInline;
                if (last is LineBreak) inlines.Remove(last);
            }
        }

        private void AddBoldAndCode(InlineCollection inlines, string line, bool heading)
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
                    inlines.Add(MakeRun(line.Substring(pos), heading, false, false));
                    return;
                }
                if (next > pos)
                    inlines.Add(MakeRun(line.Substring(pos, next - pos), heading, false, false));
                if (isBold)
                {
                    int end = line.IndexOf("**", next + 2, StringComparison.Ordinal);
                    if (end < 0) { inlines.Add(MakeRun(line.Substring(next), heading, false, false)); return; }
                    inlines.Add(MakeRun(line.Substring(next + 2, end - next - 2), heading, true, false));
                    pos = end + 2;
                }
                else
                {
                    int end = line.IndexOf('`', next + 1);
                    if (end < 0) { inlines.Add(MakeRun(line.Substring(next), heading, false, false)); return; }
                    inlines.Add(MakeRun(line.Substring(next + 1, end - next - 1), heading, false, true));
                    pos = end + 1;
                }
            }
        }

        private static Run MakeRun(string text, bool heading, bool bold, bool code)
        {
            var run = new Run(code ? text : DisplayText.Sanitize(text));
            if (heading) { run.FontWeight = FontWeights.SemiBold; run.FontSize = 13.5; }
            if (bold) run.FontWeight = FontWeights.SemiBold;
            if (code)
            {
                run.FontFamily = Theme.CodeFont;
                run.FontSize = 12;
                run.Background = Theme.CodeBrush;
                run.Foreground = Theme.Accent;
            }
            return run;
        }

        private void Undo()
        {
            if (_cts != null)
            {
                AddSystemCard("Hãy dừng agent trước khi hoàn tác file.");
                return;
            }
            if (MessageBox.Show("Hoàn tác thay đổi file gần nhất của agent? Nếu bạn đã sửa tay file đó sau khi agent sửa, Undo sẽ bị chặn để không ghi đè.",
                    "VibeLor — Undo", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            var agent = _agent;
            FireAndObserve(Task.Run(() =>
            {
                agent.Tools.UndoLastChange();
                Dispatcher.BeginInvoke(new Action(() => AddSystemCard("Đã hoàn tác thay đổi file gần nhất.")));
            }));
        }

        private void RestoreCheckpoint()
        {
            if (_cts != null)
            {
                AddSystemCard("Hãy dừng agent trước khi khôi phục checkpoint.");
                return;
            }
            if (MessageBox.Show("Khôi phục toàn bộ file về trạng thái trước lượt agent gần nhất? Thay đổi bạn sửa tay sau đó trên các file này sẽ bị ghi đè.",
                    "VibeLor — Checkpoint", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var agent = _agent;
            FireAndObserve(Task.Run(() =>
            {
                var restored = agent.Tools.Checkpoints.Restore();
                string list = restored.Count > 20
                    ? string.Join(", ", restored.GetRange(0, 20)) + " …và " + (restored.Count - 20) + " file nữa"
                    : string.Join(", ", restored);
                Dispatcher.BeginInvoke(new Action(() => AddSystemCard("Đã khôi phục checkpoint: " + list + ".")));
            }));
        }

        private void SaveSession()
        {
            try
            {
                if (_agent.History.Count > 1)
                    _sessionId = _storage.SaveSession(_sessionId, _agent.History);
            }
            catch (Exception ex) { SetStatus("Không lưu được phiên chat: " + ex.Message, Theme.Danger); }
        }

        private void ShowHistory()
        {
            // Đang xử lý vẫn xem Lịch sử được (user chốt 30/12/2026). Chỉ khi
            // thật sự mở phiên khác mới hỏi dừng lượt hiện tại (ở openSelected).
            bool running = _cts != null;
            if (!running)
                SaveSession(); // lưu phiên hiện tại trước, mở lịch sử không mất phiên đang dở
            // SessionInfo là class lồng trong Storage (VibeLor.Core) — phải ghi đủ
            // Storage.SessionInfo, ghi trần là CS0246 chết build CI (1.2.7-1.2.14).
            System.Collections.Generic.List<Storage.SessionInfo> sessions;
            try { sessions = _storage.ListSessions(); }
            catch (Exception ex) { AddErrorCard("Không đọc được lịch sử: " + ex.Message); return; }
            if (sessions.Count == 0) { AddSystemCard("Chưa có lịch sử chat."); return; }
            var dlg = new Window
            {
                Title = "VibeLor — Lịch sử chat",
                Width = Math.Min(560, Math.Max(360, SystemParameters.WorkArea.Width - 40)),
                Height = Math.Min(500, Math.Max(300, SystemParameters.WorkArea.Height - 40)),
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
            var hint = Theme.Hint(running
                ? "Agent đang xử lý — xem lịch sử thoải mái; mở phiên khác sẽ hỏi dừng lượt hiện tại trước."
                : "Nhấp đúp hoặc chọn rồi bấm Enter/Mở để mở lại phiên. Lịch sử chỉ lưu trên máy này.");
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
                if ((_cts != null || _queue.Count > 0) && MessageBox.Show(
                        _cts != null
                            ? "Agent đang xử lý lượt hiện tại. Mở phiên này sẽ dừng lượt đó" +
                              (_queue.Count > 0 ? " và xóa hàng đợi (" + _queue.Count + " tin)" : "") + ". Tiếp tục?"
                            : "Còn " + _queue.Count + " tin trong hàng đợi của phiên này. Mở phiên khác sẽ xóa hàng đợi. Tiếp tục?",
                        "VibeLor — Lịch sử chat", MessageBoxButton.OKCancel,
                        MessageBoxImage.Warning) != MessageBoxResult.OK)
                    return;
                if (_cts != null)
                {
                    CancelActiveRun();
                    SaveSession(); // giữ phiên đang dở vào lịch sử trước khi chuyển
                }
                var session = sessions[idx];
                System.Collections.Generic.List<ChatMessage> loaded;
                try { loaded = _storage.LoadSession(session.Id); }
                catch (Exception ex) { AddErrorCard("Không mở được phiên: " + ex.Message); return; }
                CancelActiveRun();
                _queue.Clear();
                _stashedDraft = null;
                // Đang sửa mục queue mà chuyển phiên: đính kèm trong khay là
                // của mục queue phiên cũ (đã xóa), trả lại đính kèm nháp gốc.
                _draftAttachments.Clear();
                if (_stashedDraftAttachments != null)
                    _draftAttachments.AddRange(_stashedDraftAttachments);
                _stashedDraftAttachments = null;
                RefreshAttachBar();
                _welcomeCard = null;
                RefreshQueueTray();
                _agent = NewAgent();
                _agent.History.AddRange(loaded);
                _sessionId = session.Id;
                _messages.Children.Clear();
                _autoScroll = true;
                foreach (var m in _agent.History)
                {
                    if (m.Role == "user")
                        AddUserCard(ToolExecutor.Truncate(m.Content, 2000), m.Attachments);
                    else if (m.Role == "assistant" && !string.IsNullOrEmpty(m.Content))
                    {
                        string contentText = m.Content;
                        var panel = new StackPanel();
                        panel.Children.Add(Theme.RoleHeader("VibeLor", Theme.AccentGradient, "Trả lời"));
                        RenderMarkdownBlocks(panel, contentText);
                        var card = Theme.MessageCard();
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

        private static string FormatCompact(long n)
        {
            if (n >= 1000000) return (n / 1000000.0).ToString("0.##") + "tr";
            if (n >= 10000) return (n / 1000.0).ToString("0.#") + "k";
            return n.ToString("N0");
        }

        private static string BucketLine(string label, TokenUsageBucket b)
        {
            if (b == null) b = new TokenUsageBucket();
            string line = label + ": " + b.TotalTokens.ToString("N0") + " token" +
                " (vào " + b.PromptTokens.ToString("N0") +
                " · ra " + b.CompletionTokens.ToString("N0");
            if (b.CachedTokens > 0) line += " · cache " + b.CachedTokens.ToString("N0");
            line += ") · " + b.Requests.ToString("N0") + " lượt gọi";
            if (b.Requests > 0)
                line += " · trung bình " + (b.TotalTokens / b.Requests).ToString("N0") + "/lượt";
            return line;
        }

        private void UpdateTokenLabel()
        {
            var total = _agent.TotalUsage;
            var last = _agent.LastUsage;
            var today = _tokenStats.Day(DateTime.Now);
            if (total.EffectiveTotalTokens <= 0 && last.EffectiveTotalTokens <= 0 &&
                _tokenStats.Total.TotalTokens <= 0)
            { _tokenLabel.Text = ""; _tokenLabel.ToolTip = null; return; }
            // % context tính từ lượt gọi GẦN NHẤT, tuyệt đối không lấy tổng
            // cộng dồn cả phiên chia context window — agent chạy nhiều bước,
            // mỗi bước gửi lại lịch sử nên tổng phiên vượt context nhiều lần
            // là bình thường (bản cũ hiện 306% context, user báo 30/12/2026).
            string text = "Phiên " + FormatCompact(total.EffectiveTotalTokens) +
                " · Hôm nay " + FormatCompact(today.TotalTokens);
            double pct = _agent.LastUsage.ContextPercent(_settings.ContextWindow);
            if (_settings.ContextWindow > 0 && last.EffectiveTotalTokens > 0)
                text += " · context ~" + pct.ToString("0") + "%";
            _tokenLabel.Text = text;
            _tokenLabel.ToolTip =
                "Bấm để xem thống kê token đầy đủ.\n" +
                "Phiên này: vào " + total.PromptTokens.ToString("N0") +
                " · ra " + total.CompletionTokens.ToString("N0") +
                " · tổng " + total.EffectiveTotalTokens.ToString("N0") + " token" +
                " · " + _agent.RequestsWithUsage.ToString("N0") + " lượt gọi.\n" +
                BucketLine("Hôm nay", today) + "\n" +
                BucketLine("Tổng mọi thời gian", _tokenStats.Total) + "\n" +
                "Lượt gọi gần nhất: vào " + last.PromptTokens.ToString("N0") +
                " · ra " + last.CompletionTokens.ToString("N0") +
                " · tổng " + last.EffectiveTotalTokens.ToString("N0") +
                " / context window " + _settings.ContextWindow.ToString("N0") +
                " token = ~" + pct.ToString("0") + "% context.\n" +
                "Context window là trần của MỘT lượt gọi; tổng phiên cộng dồn " +
                "vượt 100% context là bình thường. Ngân sách lịch sử gửi mỗi " +
                "lượt tối đa ~" + _settings.HistoryBudgetTokens.ToString("N0") +
                " token (60% context, phần còn lại dự trữ output + tool)." +
                (pct > 100
                    ? "\nLượt gần nhất vượt 100%: Context window trong Cài đặt đang " +
                      "nhỏ hơn context thật của model — tăng lên cho khớp model."
                    : "");
        }

        /// <summary>Hộp thống kê token đã tiêu: phiên / hôm nay / 7 ngày /
        /// tổng mọi thời gian / theo model + giải thích context window.</summary>
        private void ShowTokenStats()
        {
            try { _tokenStats = _storage.LoadTokenStats(); } catch { }
            var total = _agent.TotalUsage;
            var last = _agent.LastUsage;
            double pct = last.ContextPercent(_settings.ContextWindow);
            var sb = new StringBuilder();
            sb.AppendLine("Phiên này: " + total.EffectiveTotalTokens.ToString("N0") + " token" +
                " (vào " + total.PromptTokens.ToString("N0") +
                " · ra " + total.CompletionTokens.ToString("N0") +
                (total.CachedTokens > 0 ? " · cache " + total.CachedTokens.ToString("N0") : "") +
                ") · " + _agent.RequestsWithUsage.ToString("N0") + " lượt gọi");
            sb.AppendLine(BucketLine("Hôm nay", _tokenStats.Day(DateTime.Now)));
            sb.AppendLine(BucketLine("7 ngày gần nhất", _tokenStats.LastDays(7, DateTime.Now)));
            sb.AppendLine(BucketLine("30 ngày gần nhất", _tokenStats.LastDays(30, DateTime.Now)));
            sb.AppendLine(BucketLine("Tổng mọi thời gian" +
                (string.IsNullOrEmpty(_tokenStats.Since) ? "" : " (từ " + _tokenStats.Since + ")"),
                _tokenStats.Total));
            if (_tokenStats.ByModel.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Theo model:");
                var models = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, TokenUsageBucket>>(_tokenStats.ByModel);
                models.Sort((a, b) => b.Value.TotalTokens.CompareTo(a.Value.TotalTokens));
                foreach (var kv in models) sb.AppendLine("  " + BucketLine(kv.Key, kv.Value));
            }
            sb.AppendLine();
            sb.AppendLine("Context window hiện tại: " + _settings.ContextWindow.ToString("N0") +
                " token — trần của MỘT lượt gọi API (prompt + output lượt đó), " +
                "không phải trần tổng phiên. Agent nhiều bước gửi lại lịch sử mỗi " +
                "bước nên tổng phiên vượt context nhiều lần là bình thường; " +
                "% context chỉ tính theo lượt gọi gần nhất.");
            if (last.EffectiveTotalTokens > 0)
                sb.AppendLine("Lượt gần nhất: " + last.EffectiveTotalTokens.ToString("N0") +
                    " / " + _settings.ContextWindow.ToString("N0") +
                    " token = ~" + pct.ToString("0") + "% context.");
            sb.AppendLine("Ngân sách lịch sử gửi mỗi lượt: tối đa ~" +
                _settings.HistoryBudgetTokens.ToString("N0") + " token ước lượng " +
                "(trần 60% context để tiết kiệm token; phần còn lại dự trữ " +
                "output tối đa " + _settings.EffectiveMaxOutputTokens.ToString("N0") +
                " + định nghĩa tool). Lịch sử vượt ngân sách sẽ tự nén/cắt phần cũ.");
            sb.AppendLine();
            sb.Append("Số liệu lấy từ usage gateway trả về (gồm chat/agent, gợi ý " +
                "inline và ping kiểm tra kết nối). Lượt gateway không trả usage " +
                "thì không đếm được. Thống kê chỉ lưu trên máy này.");

            var dlg = new Window
            {
                Title = "VibeLor — Thống kê token",
                Width = Math.Min(620, Math.Max(380, SystemParameters.WorkArea.Width - 40)),
                Height = Math.Min(520, Math.Max(320, SystemParameters.WorkArea.Height - 40)),
                MinWidth = 380,
                MinHeight = 320,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                dlg.Owner = owner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            Theme.ToolWindow(dlg);
            var root = new DockPanel { Margin = new Thickness(14) };
            var title = Theme.SectionTitle("Thống kê token đã tiêu");
            DockPanel.SetDock(title, Dock.Top);
            root.Children.Add(title);
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var resetBtn = Theme.Button("Đặt lại thống kê");
            resetBtn.Click += (s2, e2) =>
            {
                if (MessageBox.Show("Xóa toàn bộ thống kê token đã lưu trên máy này?",
                        "VibeLor — Thống kê token", MessageBoxButton.OKCancel,
                        MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                try { _tokenStats = _storage.ResetTokenStats(); } catch { }
                UpdateTokenLabel();
                dlg.Close();
            };
            var closeBtn = Theme.Button("Đóng", true);
            closeBtn.IsCancel = true;
            closeBtn.Margin = new Thickness(0);
            footer.Children.Add(resetBtn);
            footer.Children.Add(closeBtn);
            closeBtn.Click += (s2, e2) => dlg.Close();
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            var box = Theme.SelectableText(12.5);
            box.Document.Blocks.Add(new Paragraph(new Run(sb.ToString())));
            var scroll = new ScrollViewer { Content = box, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            root.Children.Add(scroll);
            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void ScrollToEndIfPinned()
        {
            if (_autoScroll) _scroll.ScrollToEnd();
        }
    }
}
