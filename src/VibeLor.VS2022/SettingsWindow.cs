using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Cài đặt API OpenAI-compatible như bản Report Studio.
    /// Key mã hóa DPAPI, chỉ gọi Base URL người dùng nhập, không telemetry.
    /// Layout: 3 thẻ section (API / Quyền agent / Mạng & riêng tư), footer 2 tầng (trạng thái + nút).</summary>
    internal class SettingsWindow : Window
    {
        private readonly AiSettings _s;
        private readonly Storage _storage;
        // Agent đang chạy: lưu draft xuống đĩa nhưng KHÔNG áp vào settings đang
        // chạy giữa lượt (đổi model/gateway/duyệt giữa chừng làm lượt hiện tại
        // nhảy cấu hình). ChatControl giữ SavedDraft, áp khi lượt kết thúc.
        private readonly bool _deferLiveApply;
        public AiSettings SavedDraft { get; private set; }
        private TextBox _baseUrl, _model, _proxyUrl, _extraHeaders, _skillsFolder;
        private TextBox _apiKeyVisible;
        private PasswordBox _apiKey;
        private ComboBox _reasoning, _proxyMode, _approval;
        private TextBox _maxTokens, _context, _temperature, _maxSteps, _firstByteTimeout, _idleTimeout;
        private CheckBox _inline, _nativeTools, _showKey, _showOnStartup, _sendImages;
        private CheckBox _autoEdit, _autoCreate, _autoDelete, _autoTerminal, _autoBuildTest, _autoGit;
        private bool _syncingApproval;
        private Button _testBtn, _modelsBtn, _saveBtn;
        private TextBlock _status;
        private CancellationTokenSource _opCts;
        private string _testedResolvedBaseUrl;
        // Hộp chọn model: list bấm chọn + tìm kiếm, vẫn nhập tay được khi
        // gateway chặn /models. Tự tải khi mở Cài đặt / đổi Base URL / key.
        private Border _modelPanel;
        private ListBox _modelListBox;
        private TextBox _modelSearch;
        private CheckBox _modelShowAll;
        private TextBlock _modelHint;
        private List<string> _allModels = new List<string>();
        private string _loadedForBaseUrl = "";
        private bool _autoLoadTried;
        private ComboBox _preset;
        private TextBlock _presetHint;
        private bool _syncingPreset;
        private Button[] _approvalPills;
        // Luật của tôi: thêm/sửa/xóa rule, tick bật/tắt từng rule; file luật
        // dự án của workspace đang mở cũng tick bật/tắt từng file.
        private readonly string _workspaceRoot;
        private readonly string _activeFilePath;
        private StackPanel _ruleList;
        private TextBlock _ruleCount, _ruleEmpty;
        private readonly List<RuleRow> _ruleRows = new List<RuleRow>();
        private readonly List<WorkspaceRuleRow> _workspaceRuleRows = new List<WorkspaceRuleRow>();

        private class RuleRow
        {
            public string Id;
            public Border Root;
            public CheckBox Enabled;
            public TextBox Title;
            public TextBox Content;
        }

        private class WorkspaceRuleRow
        {
            public string Key;
            public CheckBox Enabled;
        }

        public SettingsWindow(AiSettings settings, Storage storage, bool deferLiveApply = false,
            string workspaceRoot = "", string activeFilePath = "")
        {
            _s = settings;
            _storage = storage;
            _deferLiveApply = deferLiveApply;
            _workspaceRoot = workspaceRoot ?? "";
            _activeFilePath = activeFilePath ?? "";
            _testedResolvedBaseUrl = settings.ResolvedBaseUrl ?? "";
            Title = "VibeLor — Cài đặt";
            var work = SystemParameters.WorkArea;
            Width = Math.Min(660, Math.Max(440, work.Width - 40));
            Height = Math.Min(740, Math.Max(420, work.Height - 40));
            MinWidth = 440;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Closed += OnWindowClosed;
            Theme.ToolWindow(this);
            Build();
            // Có sẵn Base URL thì tự tải list model ngay khi mở (không chặn UI,
            // lỗi thì chỉ ghi hint — vẫn nhập tay được). Cache hiện trước.
            Loaded += (s, e) =>
            {
                if (_autoLoadTried) return;
                _autoLoadTried = true;
                if (!string.IsNullOrWhiteSpace(_baseUrl.Text))
                    FireAndObserve(LoadModelsAsync(false, true));
            };
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            CancelPendingOp();
        }

        private void CancelPendingOp()
        {
            if (_opCts != null)
            {
                try { _opCts.Cancel(); } catch { }
                _opCts.Dispose();
                _opCts = null;
            }
        }

        private void Build()
        {
            var root = new DockPanel { Margin = new Thickness(14, 12, 14, 14) };

            // Header
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 10) };
            header.Children.Add(Theme.Logo());
            var titles = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(Theme.Text("Cài đặt VibeLor", 15, true));
            titles.Children.Add(Theme.Text("API OpenAI-compatible · gateway nội bộ · Qwen 3.8", 11.5, false, true));
            header.Children.Add(titles);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Footer 2 tầng: dòng trạng thái toàn chiều rộng phía trên, hàng nút WrapPanel bên dưới
            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            _status = Theme.Text("", 12, false, true);
            _status.Margin = new Thickness(2, 0, 2, 8);
            _status.MaxHeight = 56;
            _status.TextTrimming = TextTrimming.CharacterEllipsis;
            _status.Visibility = Visibility.Collapsed;
            footer.Children.Add(_status);

            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _testBtn = Theme.Button("Kiểm tra kết nối");
            _testBtn.Margin = new Thickness(0, 0, 6, 4);
            _modelsBtn = Theme.Button("Tải model");
            _modelsBtn.Margin = new Thickness(0, 0, 6, 4);
            var cancel = Theme.Button("Hủy");
            cancel.Margin = new Thickness(0, 0, 6, 4);
            cancel.IsCancel = true;
            _saveBtn = Theme.Button("Lưu", true);
            _saveBtn.IsDefault = true;
            _saveBtn.Margin = new Thickness(0, 0, 0, 4);
            _testBtn.Click += (s, e) => FireAndObserve(TestAsync());
            _modelsBtn.Click += (s, e) => FireAndObserve(LoadModelsAsync(true, false));
            cancel.Click += (s, e) => { DialogResult = false; Close(); };
            _saveBtn.Click += OnSaveClick;
            buttons.Children.Add(_testBtn);
            buttons.Children.Add(_modelsBtn);
            buttons.Children.Add(cancel);
            buttons.Children.Add(_saveBtn);
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var panel = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = panel
            };
            root.Children.Add(scroll);

            // ----- Thẻ 1: API -----
            var api = Section(panel, "API", "Chỉ gọi Base URL bạn nhập — gateway nội bộ, DashScope, OpenRouter, OpenAI…");
            api.Children.Add(Label("Nhà cung cấp (preset)"));
            var presetLabels = new string[ApiClient.Presets.Count];
            int presetSelected = ApiClient.Presets.Count - 1;
            for (int i = 0; i < ApiClient.Presets.Count; i++)
            {
                presetLabels[i] = ApiClient.Presets[i].Label;
                if (ApiClient.Presets[i].BaseUrl.Length > 0 &&
                    string.Equals(ApiClient.NormalizeBaseUrl(ApiClient.Presets[i].BaseUrl),
                        ApiClient.NormalizeBaseUrl(_s.BaseUrl), StringComparison.OrdinalIgnoreCase))
                    presetSelected = i;
            }
            _preset = Theme.Combo(presetLabels, presetSelected, 320);
            _preset.HorizontalAlignment = HorizontalAlignment.Left;
            _preset.ToolTip = "Chọn preset để điền sẵn Base URL; gateway nội bộ thì chọn Tùy chỉnh rồi tự dán URL";
            api.Children.Add(_preset);
            _presetHint = Theme.Text(ApiClient.Presets[presetSelected].Note, 11.5, false, true);
            _presetHint.Margin = new Thickness(0, 4, 0, 0);
            api.Children.Add(_presetHint);
            _preset.SelectionChanged += (s2, e2) =>
            {
                if (_syncingPreset || _preset.SelectedIndex < 0) return;
                var preset = ApiClient.Presets[_preset.SelectedIndex];
                _presetHint.Text = preset.Note;
                if (preset.BaseUrl.Length > 0)
                {
                    _baseUrl.Text = preset.BaseUrl;
                    MaybeAutoLoadModels();
                }
            };
            _baseUrl = Field(api, "Base URL", _s.BaseUrl, "Ví dụ https://gateway-noi-bo/v1");
            _baseUrl.TextChanged += (s2, e2) =>
            {
                // Gõ URL khớp preset nào thì preset tự nhảy theo, không khớp = Tùy chỉnh.
                if (_preset == null) return;
                int match = ApiClient.Presets.Count - 1;
                for (int i = 0; i < ApiClient.Presets.Count; i++)
                    if (ApiClient.Presets[i].BaseUrl.Length > 0 &&
                        string.Equals(ApiClient.NormalizeBaseUrl(ApiClient.Presets[i].BaseUrl),
                            ApiClient.NormalizeBaseUrl(_baseUrl.Text), StringComparison.OrdinalIgnoreCase))
                        match = i;
                _syncingPreset = true;
                try { _preset.SelectedIndex = match; _presetHint.Text = ApiClient.Presets[match].Note; }
                finally { _syncingPreset = false; }
            };
            api.Children.Add(Label("API key"));
            _apiKey = Theme.Password();
            _apiKey.Password = _s.ApiKey ?? "";
            api.Children.Add(_apiKey);
            _apiKeyVisible = Theme.Input();
            _apiKeyVisible.Text = _s.ApiKey ?? "";
            _apiKeyVisible.Visibility = Visibility.Collapsed;
            api.Children.Add(_apiKeyVisible);
            _showKey = Theme.Check("Hiện key (mặc định ẩn; key lưu mã hóa DPAPI theo tài khoản Windows, không ghi log)", false);
            _showKey.Margin = new Thickness(0, 6, 0, 0);
            _showKey.Checked += (s, e) =>
            {
                _apiKeyVisible.Text = _apiKey.Password;
                _apiKey.Visibility = Visibility.Collapsed;
                _apiKeyVisible.Visibility = Visibility.Visible;
                _apiKeyVisible.Focus();
                _apiKeyVisible.CaretIndex = _apiKeyVisible.Text.Length;
            };
            _showKey.Unchecked += (s, e) =>
            {
                _apiKey.Password = _apiKeyVisible.Text;
                _apiKeyVisible.Visibility = Visibility.Collapsed;
                _apiKey.Visibility = Visibility.Visible;
                _apiKey.Focus();
            };
            api.Children.Add(_showKey);
            BuildModelPicker(api);
            // Đổi Base URL/key xong (rời ô) thì tự tải lại list model cho gateway mới.
            _baseUrl.LostFocus += (s, e) => MaybeAutoLoadModels();
            _apiKey.LostFocus += (s, e) => MaybeAutoLoadModels();
            _apiKeyVisible.LostFocus += (s, e) => MaybeAutoLoadModels();
            api.Children.Add(Label("Reasoning effort"));
            _reasoning = Theme.Combo(new[] { "low", "medium", "high", "(không gửi)" },
                _s.ReasoningEffort == "low" ? 0 : _s.ReasoningEffort == "high" ? 2
                : string.IsNullOrEmpty(_s.ReasoningEffort) ? 3 : 1, 160);
            _reasoning.HorizontalAlignment = HorizontalAlignment.Left;
            api.Children.Add(_reasoning);

            // 4 số liệu xếp 2 cột, căn đáy để textbox luôn thẳng hàng khi nhãn xuống 2 dòng.
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            _maxTokens = GridField(grid, 0, 0, "Max output tokens mỗi lượt", _s.MaxOutputTokens.ToString(CultureInfo.InvariantCulture));
            _context = GridField(grid, 0, 2, "Context window (token)", _s.ContextWindow.ToString(CultureInfo.InvariantCulture));
            _temperature = GridField(grid, 1, 0, "Temperature", _s.Temperature.ToString("0.00", CultureInfo.InvariantCulture));
            _maxSteps = GridField(grid, 1, 2, "Số bước agent tối đa", _s.MaxAgentSteps.ToString(CultureInfo.InvariantCulture));
            _firstByteTimeout = GridField(grid, 2, 0, "Timeout chờ phản hồi (giây)", _s.FirstByteTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            _idleTimeout = GridField(grid, 2, 2, "Timeout im lặng stream (giây)", _s.StreamIdleTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            api.Children.Add(grid);
            _nativeTools = Theme.Check(
                "Native tool-calling (tắt nếu gateway/model không hỗ trợ tools — tự dùng JSON fallback)",
                _s.NativeToolCalling);
            api.Children.Add(_nativeTools);

            // ----- Thẻ 2: Quyền agent -----
            var rights = Section(panel, "Quyền agent", "Mức tự chủ của agent khi sửa file và chạy lệnh.");
            rights.Children.Add(Label("Chế độ duyệt"));
            _approval = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto", "Custom" },
                Math.Max(0, Math.Min(3, (int)_s.Approval)), 160);
            var pillRow = new WrapPanel();
            _approvalPills = new Button[4];
            string[] pillLabels = { "Ask — hỏi trước", "AutoEdit — tự sửa", "FullAuto — tự hết", "Custom — tick tay" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var pill = Theme.Button(pillLabels[i]);
                pill.Margin = new Thickness(0, 0, 6, 6);
                pill.Padding = new Thickness(11, 5, 11, 6);
                pill.Click += (s2, e2) => { _approval.SelectedIndex = idx; RefreshApprovalPills(); };
                _approvalPills[i] = pill;
                pillRow.Children.Add(pill);
            }
            rights.Children.Add(pillRow);
            RefreshApprovalPills();
            var approvalHint = Theme.Hint("Ask = hỏi trước mọi thay đổi · AutoEdit = tự sửa/tạo file · FullAuto = tự làm hết (cân nhắc kỹ) · Custom = tick từng loại bên dưới. Loại nào không tick, agent phải hỏi confirm trước từng thay đổi loại đó.");
            approvalHint.Margin = new Thickness(0, 6, 0, 0);
            rights.Children.Add(approvalHint);
            rights.Children.Add(Label("Tự động duyệt (auto-approve) từng loại thay đổi"));
            _autoEdit = Theme.Check("Sửa file có sẵn (edit/ghi đè)", _s.AutoApproveEditFile);
            _autoCreate = Theme.Check("Tạo file mới", _s.AutoApproveCreateFile);
            _autoDelete = Theme.Check("Xóa file (cân nhắc kỹ)", _s.AutoApproveDeleteFile);
            _autoTerminal = Theme.Check("Chạy lệnh terminal (cân nhắc kỹ)", _s.AutoApproveTerminal);
            _autoBuildTest = Theme.Check("Build / chạy test", _s.AutoApproveBuildTest);
            _autoGit = Theme.Check("Git: add/commit/fetch/pull/merge/push… (thao tác nguy hiểm như force push, reset --hard, clean luôn hỏi riêng)", _s.AutoApproveGit);
            foreach (var cb in new[] { _autoEdit, _autoCreate, _autoDelete, _autoTerminal, _autoBuildTest, _autoGit })
            {
                cb.Margin = new Thickness(0, 2, 0, 2);
                cb.Checked += (s2, e2) => OnApprovalTickChanged();
                cb.Unchecked += (s2, e2) => OnApprovalTickChanged();
                rights.Children.Add(cb);
            }
            _approval.SelectionChanged += (s2, e2) =>
            {
                if (_syncingApproval || _approval.SelectedIndex < 0) return;
                var tmp = new AiSettings
                {
                    AutoApproveEditFile = _autoEdit.IsChecked == true,
                    AutoApproveCreateFile = _autoCreate.IsChecked == true,
                    AutoApproveDeleteFile = _autoDelete.IsChecked == true,
                    AutoApproveTerminal = _autoTerminal.IsChecked == true,
                    AutoApproveBuildTest = _autoBuildTest.IsChecked == true,
                    AutoApproveGit = _autoGit.IsChecked == true
                };
                tmp.ApplyApprovalPreset((ApprovalMode)_approval.SelectedIndex);
                _syncingApproval = true;
                try
                {
                    _autoEdit.IsChecked = tmp.AutoApproveEditFile;
                    _autoCreate.IsChecked = tmp.AutoApproveCreateFile;
                    _autoDelete.IsChecked = tmp.AutoApproveDeleteFile;
                    _autoTerminal.IsChecked = tmp.AutoApproveTerminal;
                    _autoBuildTest.IsChecked = tmp.AutoApproveBuildTest;
                    _autoGit.IsChecked = tmp.AutoApproveGit;
                }
                finally { _syncingApproval = false; }
                RefreshApprovalPills();
            };
            _inline = Theme.Check("Gợi ý code inline khi gõ (kiểu Copilot, Tab nhận / Esc bỏ — tốn token, mặc định tắt)",
                _s.InlineCompletion);
            rights.Children.Add(_inline);
            _showOnStartup = Theme.Check("Hiện VibeLor mặc định khi mở Visual Studio (không cần thì đóng tab; bỏ tick để không tự hiện)",
                _s.ShowOnStartup);
            rights.Children.Add(_showOnStartup);
            _sendImages = Theme.Check("Gửi ảnh đính kèm cho model (vision)",
                _s.SendImagesToModel);
            _sendImages.ToolTip = "Bật: ảnh đính kèm (nút +, Ctrl+V dán ảnh chụp màn hình, kéo-thả) gửi kèm dạng vision để model nhìn thấy. " +
                "Tắt khi gateway/model không hỗ trợ ảnh: ảnh chỉ hiện trong khung chat, model chỉ nhận dòng ghi chú có ảnh đính kèm. " +
                "Model từ chối ảnh giữa chừng thì VibeLor tự gửi lại không kèm ảnh và báo rõ.";
            rights.Children.Add(_sendImages);

            // ----- Thẻ 3: Luật của tôi (rule bật/tắt từng cái) -----
            BuildRulesSection(panel);

            // ----- Thẻ 4: Mạng / riêng tư -----
            var net = Section(panel, "Mạng / riêng tư", "Không telemetry, không analytics, không gửi dữ liệu đi nơi khác.");
            net.Children.Add(Label("Proxy"));
            _proxyMode = Theme.Combo(new[] { "system", "manual", "off" },
                _s.ProxyMode == "manual" ? 1 : _s.ProxyMode == "off" ? 2 : 0, 160);
            _proxyMode.HorizontalAlignment = HorizontalAlignment.Left;
            net.Children.Add(_proxyMode);
            _proxyUrl = Field(net, "Proxy URL (khi chọn manual)", _s.ProxyUrl, null);
            _proxyUrl.IsEnabled = _proxyMode.SelectedIndex == 1;
            _proxyMode.SelectionChanged += (s, e) => { _proxyUrl.IsEnabled = _proxyMode.SelectedIndex == 1; };
            _extraHeaders = Field(net, "Header phụ JSON (không ghi đè Authorization)", _s.ExtraHeadersJson, null);
            _skillsFolder = Field(net, "Thư mục skill .md bổ sung", _s.SkillsFolder,
                "Thả file .md vào đây để dạy agent thêm, không sửa code.");
            var note = Theme.Text("Key chỉ lưu trên máy này (DPAPI). Kiểm tra kết nối / Tải model cũng chỉ gọi Base URL ở trên.",
                12, false, true);
            note.Margin = new Thickness(0, 10, 0, 0);
            net.Children.Add(note);
            var resetBtn = Theme.Button("Khôi phục mặc định (giữ Base URL / key / model)");
            resetBtn.HorizontalAlignment = HorizontalAlignment.Left;
            resetBtn.Margin = new Thickness(0, 12, 0, 0);
            resetBtn.Click += (s2, e2) =>
            {
                var d = new AiSettings();
                _reasoning.SelectedIndex = 1;
                _maxTokens.Text = d.MaxOutputTokens.ToString(CultureInfo.InvariantCulture);
                _context.Text = d.ContextWindow.ToString(CultureInfo.InvariantCulture);
                _temperature.Text = d.Temperature.ToString("0.00", CultureInfo.InvariantCulture);
                _maxSteps.Text = d.MaxAgentSteps.ToString(CultureInfo.InvariantCulture);
                _firstByteTimeout.Text = d.FirstByteTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
                _idleTimeout.Text = d.StreamIdleTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
                _nativeTools.IsChecked = true;
                _inline.IsChecked = false;
                _showOnStartup.IsChecked = true;
                _sendImages.IsChecked = true;
                _proxyMode.SelectedIndex = 0;
                SetStatus("Đã khôi phục mặc định cho các mục kỹ thuật — bấm Lưu để áp dụng.", false);
            };
            net.Children.Add(resetBtn);

            Content = root;
        }

        /// <summary>Luật của tôi: thêm/sửa/xóa rule, tick bật/tắt TỪNG rule.
        /// Chỉ rule đang bật mới nạp vào system prompt mỗi lượt (AI áp dụng);
        /// rule tắt AI không thấy. File luật dự án (AGENTS.md/.vibelor/rules)
        /// của workspace đang mở cũng tick bật/tắt từng file ở dưới.</summary>
        private void BuildRulesSection(StackPanel panel)
        {
            var section = Section(panel, "Luật của tôi (Rules)",
                "Rule đang BẬT được nạp vào mỗi lượt để AI áp dụng (mọi solution). Tắt rule nào thì AI không thấy rule đó. " +
                "Đang chạy mà lưu thì áp dụng từ lượt tiếp theo.");
            _ruleCount = Theme.Text("", 12, true);
            _ruleCount.Foreground = Theme.Accent;
            section.Children.Add(_ruleCount);
            _ruleEmpty = Theme.Text(
                "Chưa có rule nào. Bấm + Thêm rule, ví dụ: \"Luôn viết chú thích tiếng Việt\" hoặc \"Không đổi tên biến public\".",
                12, false, true);
            _ruleEmpty.Margin = new Thickness(0, 6, 0, 2);
            section.Children.Add(_ruleEmpty);
            _ruleList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            section.Children.Add(_ruleList);
            foreach (var rule in UserRules.Normalize(_s.Rules))
                AddRuleRow(rule, false);

            var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var addBtn = Theme.Button("+ Thêm rule", true);
            addBtn.ToolTip = "Thêm một rule mới (mặc định bật)";
            addBtn.Click += (s2, e2) =>
            {
                var row = AddRuleRow(new UserRule { Enabled = true }, true);
                row.Title.Focus();
            };
            buttons.Children.Add(addBtn);
            var allOn = Theme.GhostButton("Bật tất cả");
            allOn.Click += (s2, e2) => { foreach (var r in _ruleRows) r.Enabled.IsChecked = true; RefreshRuleCount(); };
            buttons.Children.Add(allOn);
            var allOff = Theme.GhostButton("Tắt tất cả");
            allOff.Click += (s2, e2) => { foreach (var r in _ruleRows) r.Enabled.IsChecked = false; RefreshRuleCount(); };
            buttons.Children.Add(allOff);
            section.Children.Add(buttons);

            // File luật dự án của workspace đang mở: tick = bật (nạp), bỏ tick = tắt.
            section.Children.Add(Label("File luật dự án trong workspace (AGENTS.md / .vibelor/rules)"));
            var files = WorkspaceRules.Discover(_workspaceRoot, _activeFilePath);
            if (files.Count == 0)
            {
                var none = Theme.Text(string.IsNullOrEmpty(_workspaceRoot)
                    ? "Chưa mở solution nên chưa liệt kê được file luật dự án."
                    : "Workspace này chưa có AGENTS.md hay .vibelor/rules — tạo file đó trong repo là tự nạp, quay lại đây để bật/tắt.",
                    12, false, true);
                section.Children.Add(none);
            }
            else
            {
                var disabled = new HashSet<string>(
                    _s.DisabledWorkspaceRules ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    var cb = Theme.Check(file.Key, !disabled.Contains(file.Key));
                    cb.Margin = new Thickness(0, 2, 0, 2);
                    cb.ToolTip = file.Path + " — bỏ tick là AI không nạp file luật này";
                    var label = cb.Content as TextBlock;
                    if (label != null) label.FontFamily = Theme.CodeFont;
                    section.Children.Add(cb);
                    _workspaceRuleRows.Add(new WorkspaceRuleRow { Key = file.Key, Enabled = cb });
                }
                var hint = Theme.Text("Luật dự án gần file đang mở thắng khi mâu thuẫn với luật của tôi ở trên.",
                    11.5, false, true);
                hint.Margin = new Thickness(0, 6, 0, 0);
                section.Children.Add(hint);
            }
            RefreshRuleCount();
        }

        private RuleRow AddRuleRow(UserRule rule, bool focusNew)
        {
            var row = new RuleRow { Id = rule.Id ?? "" };
            var border = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Background = Theme.SurfaceAltBrush,
                BorderBrush = Theme.BorderSoftBrush,
                Padding = new Thickness(10, 8, 10, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            row.Root = border;
            var stack = new StackPanel();

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Enabled = Theme.Check("Bật", rule.Enabled);
            row.Enabled.Margin = new Thickness(0, 0, 10, 0);
            row.Enabled.VerticalAlignment = VerticalAlignment.Center;
            row.Enabled.ToolTip = "Bật: AI áp dụng rule này mỗi lượt. Tắt: AI không thấy rule này.";
            Grid.SetColumn(row.Enabled, 0);
            head.Children.Add(row.Enabled);
            row.Title = Theme.Input();
            row.Title.Text = rule.Title ?? "";
            row.Title.Background = Theme.SurfaceBrush;
            row.Title.ToolTip = "Tên rule ngắn gọn, ví dụ: Chú thích tiếng Việt";
            Grid.SetColumn(row.Title, 1);
            head.Children.Add(row.Title);
            var deleteBtn = Theme.SmallIconButton(Theme.CloseIcon(), "Xóa rule này");
            deleteBtn.Margin = new Thickness(6, 0, 0, 0);
            deleteBtn.VerticalAlignment = VerticalAlignment.Center;
            deleteBtn.Click += (s2, e2) =>
            {
                _ruleRows.Remove(row);
                _ruleList.Children.Remove(row.Root);
                RefreshRuleCount();
            };
            Grid.SetColumn(deleteBtn, 2);
            head.Children.Add(deleteBtn);
            stack.Children.Add(head);

            row.Content = Theme.Input(true);
            row.Content.Text = rule.Content ?? "";
            row.Content.Background = Theme.SurfaceBrush;
            row.Content.MinHeight = 52;
            row.Content.MaxHeight = 130;
            row.Content.Margin = new Thickness(0, 7, 0, 0);
            row.Content.ToolTip = "Nội dung rule AI phải tuân thủ, viết mệnh lệnh cụ thể. " +
                "Nạp tối đa " + UserRules.MaxRuleChars + " ký tự/rule cho vừa context.";
            stack.Children.Add(row.Content);

            row.Enabled.Checked += (s2, e2) => RefreshRuleCount();
            row.Enabled.Unchecked += (s2, e2) => RefreshRuleCount();
            border.Child = stack;
            _ruleRows.Add(row);
            _ruleList.Children.Add(border);
            RefreshRuleCount();
            return row;
        }

        private void RefreshRuleCount()
        {
            int on = 0;
            foreach (var r in _ruleRows)
            {
                bool enabled = r.Enabled.IsChecked == true;
                if (enabled) on++;
                // Rule tắt mờ đi để nhìn phát biết AI không áp dụng rule đó.
                r.Title.Opacity = enabled ? 1 : 0.55;
                r.Content.Opacity = enabled ? 1 : 0.55;
            }
            if (_ruleCount != null)
                _ruleCount.Text = _ruleRows.Count == 0
                    ? "Đang bật: 0 rule"
                    : "Đang bật: " + on + "/" + _ruleRows.Count + " rule — AI áp dụng các rule đang bật";
            if (_ruleEmpty != null)
                _ruleEmpty.Visibility = _ruleRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private List<UserRule> CollectRules()
        {
            var list = new List<UserRule>();
            foreach (var r in _ruleRows)
                list.Add(new UserRule
                {
                    Id = r.Id,
                    Title = r.Title.Text,
                    Content = r.Content.Text,
                    Enabled = r.Enabled.IsChecked == true
                });
            return UserRules.Normalize(list);
        }

        private List<string> CollectDisabledWorkspaceRules()
        {
            // Giữ trạng thái tắt của workspace khác, chỉ cập nhật file của
            // workspace đang mở theo tick hiện tại.
            var result = new List<string>(_s.DisabledWorkspaceRules ?? new List<string>());
            foreach (var row in _workspaceRuleRows)
            {
                result.RemoveAll(k => string.Equals(k, row.Key, StringComparison.OrdinalIgnoreCase));
                if (row.Enabled.IsChecked != true) result.Add(row.Key);
            }
            return result;
        }

        private bool ValidateRules(out string error)
        {
            error = null;
            foreach (var r in _ruleRows)
            {
                string title = (r.Title.Text ?? "").Trim();
                string content = (r.Content.Text ?? "").Trim();
                if (title.Length > 0 && content.Length == 0)
                {
                    error = "Lỗi: rule \"" + title + "\" chưa có nội dung — viết nội dung rule hoặc xóa rule đó.";
                    r.Content.Focus();
                    return false;
                }
            }
            return true;
        }

        private static StackPanel Section(StackPanel parent, string title, string description)
        {
            var card = Theme.Card();
            card.Margin = new Thickness(0, 0, 0, 10);
            card.Padding = new Thickness(14, 12, 14, 14);
            var panel = new StackPanel();
            panel.Children.Add(Theme.SectionTitle(title));
            panel.Children.Add(Theme.Hint(description));
            card.Child = panel;
            parent.Children.Add(card);
            return panel;
        }

        private static TextBlock Label(string text)
        {
            var t = Theme.Text(text, 12, true);
            t.Margin = new Thickness(0, 10, 0, 4);
            return t;
        }

        private TextBox Field(StackPanel panel, string label, string value, string hint)
        {
            panel.Children.Add(Label(label));
            var tb = Theme.Input();
            tb.Text = value ?? "";
            panel.Children.Add(tb);
            if (!string.IsNullOrEmpty(hint))
            {
                var h = Theme.Text(hint, 11.5, false, true);
                h.Margin = new Thickness(0, 4, 0, 0);
                panel.Children.Add(h);
            }
            return tb;
        }

        private TextBox GridField(Grid grid, int row, int col, string label, string value)
        {
            while (grid.RowDefinitions.Count <= row)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            cell.Children.Add(Label(label));
            var tb = Theme.Input();
            tb.Text = value ?? "";
            cell.Children.Add(tb);
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, col);
            grid.Children.Add(cell);
            return tb;
        }

        /// <summary>Ô Model: nhập tay được + nút xổ list model của gateway để bấm
        /// chọn (có ô tìm kiếm, ẩn model embedding/tts... trừ khi tick Hiện tất cả).
        /// Trước 1.2.16 chỉ có textbox, nút Tải model đổ danh sách vào dòng trạng
        /// thái bị cắt — user phải tự gõ tên model.</summary>
        private void BuildModelPicker(StackPanel api)
        {
            api.Children.Add(Label("Model"));
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _model = Theme.Input();
            _model.Text = _s.Model ?? "";
            _model.ToolTip = "Tên model gửi cho gateway. Bấm Chọn để xổ list model, hoặc gõ tay.";
            Grid.SetColumn(_model, 0);
            row.Children.Add(_model);
            var pickBtn = Theme.Button("Chọn");
            pickBtn.Margin = new Thickness(6, 0, 0, 0);
            pickBtn.ToolTip = "Xổ danh sách model gateway trả về để bấm chọn";
            pickBtn.Click += (s, e) =>
            {
                if (_modelPanel.Visibility == Visibility.Visible)
                {
                    _modelPanel.Visibility = Visibility.Collapsed;
                    return;
                }
                _modelPanel.Visibility = Visibility.Visible;
                if (_allModels.Count == 0) FireAndObserve(LoadModelsAsync(true, false));
                else { RefreshModelList(); _modelSearch.Focus(); }
            };
            Grid.SetColumn(pickBtn, 1);
            row.Children.Add(pickBtn);
            api.Children.Add(row);

            _modelHint = Theme.Text("", 11.5, false, true);
            _modelHint.Margin = new Thickness(0, 4, 0, 0);
            api.Children.Add(_modelHint);

            _modelPanel = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Background = Theme.SurfaceAltBrush,
                BorderBrush = Theme.BorderSoftBrush,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var panelStack = new StackPanel();
            _modelSearch = Theme.Input();
            _modelSearch.ToolTip = "Gõ để lọc model theo tên";
            _modelSearch.TextChanged += (s, e) => RefreshModelList();
            _modelSearch.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape)
                { _modelPanel.Visibility = Visibility.Collapsed; e.Handled = true; }
                else if (e.Key == System.Windows.Input.Key.Enter && _modelListBox.Items.Count > 0)
                { PickModel((string)_modelListBox.Items[0]); e.Handled = true; }
            };
            panelStack.Children.Add(_modelSearch);
            _modelListBox = Theme.StyledListBox();
            _modelListBox.MaxHeight = 220;
            _modelListBox.Margin = new Thickness(0, 6, 0, 0);
            _modelListBox.MouseDoubleClick += (s, e) =>
            {
                if (_modelListBox.SelectedItem is string m) PickModel(m);
            };
            _modelListBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter && _modelListBox.SelectedItem is string m)
                { PickModel(m); e.Handled = true; }
                else if (e.Key == System.Windows.Input.Key.Escape)
                { _modelPanel.Visibility = Visibility.Collapsed; e.Handled = true; }
            };
            // Bấm 1 lần là chọn luôn (list này chỉ để chọn, không cần nhấp đúp).
            _modelListBox.SelectionChanged += (s, e) =>
            {
                if (_modelPanel.Visibility == Visibility.Visible &&
                    _modelListBox.SelectedItem is string m &&
                    !string.Equals(m, _model.Text.Trim(), StringComparison.Ordinal))
                    PickModel(m);
            };
            panelStack.Children.Add(_modelListBox);
            _modelShowAll = Theme.Check("Hiện tất cả (kể cả embedding / whisper / tts / ảnh…)", false);
            _modelShowAll.Margin = new Thickness(0, 6, 0, 0);
            _modelShowAll.Checked += (s, e) => RefreshModelList();
            _modelShowAll.Unchecked += (s, e) => RefreshModelList();
            panelStack.Children.Add(_modelShowAll);
            _modelPanel.Child = panelStack;
            api.Children.Add(_modelPanel);

            // Cache lần trước hiện ngay, chưa cần chờ mạng.
            if (_s.CachedModels != null && _s.CachedModels.Count > 0 &&
                string.Equals(ApiClient.NormalizeBaseUrl(_s.CachedModelsBaseUrl),
                    ApiClient.NormalizeBaseUrl(_s.BaseUrl), StringComparison.OrdinalIgnoreCase))
            {
                _allModels = new List<string>(_s.CachedModels);
                _loadedForBaseUrl = ApiClient.NormalizeBaseUrl(_s.BaseUrl);
                _modelHint.Text = "Đã có " + _allModels.Count + " model (cache) — bấm Chọn để chọn, đang tải lại bản mới…";
            }
            else
                _modelHint.Text = "Bấm Chọn để tải list model từ gateway rồi bấm chọn; gateway chặn /models thì gõ tay tên model.";
        }

        private void PickModel(string model)
        {
            if (string.IsNullOrWhiteSpace(model)) return;
            _model.Text = model.Trim();
            _modelPanel.Visibility = Visibility.Collapsed;
            _modelHint.Text = "Đã chọn model: " + _model.Text;
            _model.Focus();
            _model.CaretIndex = _model.Text.Length;
        }

        private void RefreshModelList()
        {
            if (_modelListBox == null) return;
            var visible = _modelShowAll != null && _modelShowAll.IsChecked == true
                ? _allModels
                : ApiClient.FilterChatModels(_allModels, _model.Text.Trim());
            visible = ApiClient.FilterModels(visible, _modelSearch != null ? _modelSearch.Text : "");
            _modelListBox.Items.Clear();
            foreach (var m in visible) _modelListBox.Items.Add(m);
            if (visible.Count == 0 && _allModels.Count > 0)
                _modelHint.Text = "Không có model nào khớp từ khóa lọc.";
        }

        private void MaybeAutoLoadModels()
        {
            string baseUrl = ApiClient.NormalizeBaseUrl(_baseUrl.Text);
            if (baseUrl.Length == 0) return;
            if (string.Equals(baseUrl, _loadedForBaseUrl, StringComparison.OrdinalIgnoreCase) &&
                _allModels.Count > 0) return;
            FireAndObserve(LoadModelsAsync(false, true));
        }

        private void SetStatus(string text, bool isError)
        {
            _status.Text = text;
            _status.ToolTip = text;
            _status.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            _status.Opacity = 1;
            if (isError) _status.Foreground = Theme.Danger;
            else Theme.Fg(_status, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
        }

        private void SetBusy(bool busy)
        {
            _testBtn.IsEnabled = !busy;
            _modelsBtn.IsEnabled = !busy;
            _saveBtn.IsEnabled = !busy;
        }

        private static void FireAndObserve(Task task)
        {
            var ignored = task.ContinueWith(t => { var ex = t.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        private bool ValidateExtraHeaders(out string error)
        {
            error = null;
            string raw = (_extraHeaders.Text ?? "").Trim();
            if (raw.Length == 0) return true;
            try
            {
                JObject.Parse(raw);
                return true;
            }
            catch
            {
                error = "Lỗi: Header phụ không phải JSON object hợp lệ (ví dụ {\"X-Team\":\"abc\"}).";
                return false;
            }
        }

        private void OnApprovalTickChanged()
        {
            if (_syncingApproval || _approval == null) return;
            _syncingApproval = true;
            try { _approval.SelectedIndex = (int)ApprovalMode.Custom; }
            finally { _syncingApproval = false; }
            RefreshApprovalPills();
        }

        private void RefreshApprovalPills()
        {
            if (_approvalPills == null || _approval == null) return;
            for (int i = 0; i < _approvalPills.Length; i++)
            {
                bool selected = i == _approval.SelectedIndex;
                _approvalPills[i].Background = selected ? Theme.AccentGradient : Theme.SurfaceAltBrush;
                if (selected) _approvalPills[i].Foreground = System.Windows.Media.Brushes.White;
                else Theme.Fg(_approvalPills[i],
                    Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
                _approvalPills[i].BorderBrush = selected ? Theme.AccentDark : Theme.BorderSoftBrush;
                _approvalPills[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private AiSettings BuildDraft()
        {
            string newBase = ApiClient.NormalizeBaseUrl(_baseUrl.Text);
            string resolved = _testedResolvedBaseUrl ?? "";
            if (!string.Equals(newBase, ApiClient.NormalizeBaseUrl(_s.BaseUrl), StringComparison.OrdinalIgnoreCase) &&
                resolved.Length > 0 &&
                !resolved.StartsWith(newBase, StringComparison.OrdinalIgnoreCase))
                resolved = "";

            var draft = new AiSettings
            {
                BaseUrl = newBase,
                ResolvedBaseUrl = resolved,
                ApiKey = _showKey.IsChecked == true ? _apiKeyVisible.Text : _apiKey.Password,
                Model = _model.Text.Trim(),
                ReasoningEffort = _reasoning.SelectedIndex == 3 ? "" : (string)_reasoning.SelectedItem,
                MaxOutputTokens = _s.MaxOutputTokens,
                ContextWindow = _s.ContextWindow,
                Temperature = _s.Temperature,
                MaxAgentSteps = _s.MaxAgentSteps,
                FirstByteTimeoutSeconds = _s.FirstByteTimeoutSeconds,
                StreamIdleTimeoutSeconds = _s.StreamIdleTimeoutSeconds,
                NativeToolCalling = _nativeTools.IsChecked == true,
                Approval = (ApprovalMode)Math.Max(0, Math.Min(3, _approval.SelectedIndex)),
                AutoApproveEditFile = _autoEdit.IsChecked == true,
                AutoApproveCreateFile = _autoCreate.IsChecked == true,
                AutoApproveDeleteFile = _autoDelete.IsChecked == true,
                AutoApproveTerminal = _autoTerminal.IsChecked == true,
                AutoApproveBuildTest = _autoBuildTest.IsChecked == true,
                AutoApproveGit = _autoGit.IsChecked == true,
                Mode = _s.Mode,
                InlineCompletion = _inline.IsChecked == true,
                ShowOnStartup = _showOnStartup.IsChecked == true,
                SendImagesToModel = _sendImages.IsChecked == true,
                InlineDebounceMs = _s.InlineDebounceMs,
                TerminalTimeoutSeconds = _s.TerminalTimeoutSeconds,
                ProxyMode = (string)_proxyMode.SelectedItem,
                ProxyUrl = _proxyUrl.Text.Trim(),
                ExtraHeadersJson = _extraHeaders.Text.Trim(),
                SkillsFolder = _skillsFolder.Text.Trim(),
                Language = _s.Language,
                CachedModels = new List<string>(_allModels),
                CachedModelsBaseUrl = _loadedForBaseUrl,
                Rules = CollectRules(),
                DisabledWorkspaceRules = CollectDisabledWorkspaceRules()
            };

            int n;
            if (int.TryParse(_maxTokens.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.MaxOutputTokens = Math.Max(256, Math.Min(65536, n));
            if (int.TryParse(_context.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.ContextWindow = Math.Max(8000, Math.Min(2000000, n));
            double d;
            string tempText = (_temperature.Text ?? "").Trim().Replace(',', '.');
            if (double.TryParse(tempText, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                draft.Temperature = Math.Max(0, Math.Min(2, d));
            if (int.TryParse(_maxSteps.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.MaxAgentSteps = Math.Max(1, Math.Min(200, n));
            if (int.TryParse(_firstByteTimeout.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.FirstByteTimeoutSeconds = Math.Max(15, Math.Min(1800, n));
            if (int.TryParse(_idleTimeout.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.StreamIdleTimeoutSeconds = Math.Max(15, Math.Min(1800, n));
            return draft;
        }

        private void CopyToLive(AiSettings draft)
        {
            _s.BaseUrl = draft.BaseUrl;
            _s.ResolvedBaseUrl = draft.ResolvedBaseUrl;
            _s.ApiKey = draft.ApiKey;
            _s.Model = draft.Model;
            _s.ReasoningEffort = draft.ReasoningEffort;
            _s.MaxOutputTokens = draft.MaxOutputTokens;
            _s.ContextWindow = draft.ContextWindow;
            _s.Temperature = draft.Temperature;
            _s.MaxAgentSteps = draft.MaxAgentSteps;
            _s.FirstByteTimeoutSeconds = draft.FirstByteTimeoutSeconds;
            _s.StreamIdleTimeoutSeconds = draft.StreamIdleTimeoutSeconds;
            _s.NativeToolCalling = draft.NativeToolCalling;
            _s.Approval = draft.Approval;
            _s.AutoApproveEditFile = draft.AutoApproveEditFile;
            _s.AutoApproveCreateFile = draft.AutoApproveCreateFile;
            _s.AutoApproveDeleteFile = draft.AutoApproveDeleteFile;
            _s.AutoApproveTerminal = draft.AutoApproveTerminal;
            _s.AutoApproveBuildTest = draft.AutoApproveBuildTest;
            _s.AutoApproveGit = draft.AutoApproveGit;
            _s.InlineCompletion = draft.InlineCompletion;
            _s.ShowOnStartup = draft.ShowOnStartup;
            _s.SendImagesToModel = draft.SendImagesToModel;
            _s.ProxyMode = draft.ProxyMode;
            _s.ProxyUrl = draft.ProxyUrl;
            _s.ExtraHeadersJson = draft.ExtraHeadersJson;
            _s.SkillsFolder = draft.SkillsFolder;
            _s.CachedModels = draft.CachedModels;
            _s.CachedModelsBaseUrl = draft.CachedModelsBaseUrl;
            _s.Rules = draft.Rules;
            _s.DisabledWorkspaceRules = draft.DisabledWorkspaceRules;
            // Mode/Language/InlineDebounceMs/TerminalTimeoutSeconds draft đã mang
            // từ settings hiện tại nên không cần copy lại ở đây.
        }

        private bool ValidateInputs(out string error)
        {
            error = null;
            if (!ValidateExtraHeaders(out error)) return false;
            string baseUrl = (_baseUrl.Text ?? "").Trim();
            Uri uri;
            if (baseUrl.Length > 0 && (!Uri.TryCreate(baseUrl, UriKind.Absolute, out uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https")))
            { error = "Lỗi: Base URL phải là http:// hoặc https:// hợp lệ."; return false; }
            if (baseUrl.Length > 0 && string.IsNullOrWhiteSpace(_model.Text))
            { error = "Lỗi: chưa chọn model — bấm Chọn để xổ list model của gateway, hoặc gõ tay tên model."; return false; }
            if (_proxyMode.SelectedIndex == 1)
            {
                string proxy = (_proxyUrl.Text ?? "").Trim();
                if (proxy.Length == 0 || !Uri.TryCreate(proxy, UriKind.Absolute, out uri))
                { error = "Lỗi: chọn proxy manual thì phải nhập Proxy URL hợp lệ."; return false; }
            }
            int n; double d;
            if (!int.TryParse(_maxTokens.Text.Trim(), out n) || n < 256 || n > 65536)
            { error = "Lỗi: Max output tokens phải là số 256–65536."; return false; }
            if (!int.TryParse(_context.Text.Trim(), out n) || n < 8000 || n > 2000000)
            { error = "Lỗi: Context window phải là số 8000–2000000 (trần một lượt gọi, không phải tổng phiên)."; return false; }
            if (!double.TryParse((_temperature.Text ?? "").Trim().Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d < 0 || d > 2)
            { error = "Lỗi: Temperature phải là số 0–2."; return false; }
            if (!int.TryParse(_maxSteps.Text.Trim(), out n) || n < 1 || n > 200)
            { error = "Lỗi: Số bước agent tối đa phải là số 1–200."; return false; }
            if (!int.TryParse(_firstByteTimeout.Text.Trim(), out n) || n < 15 || n > 1800)
            { error = "Lỗi: Timeout chờ phản hồi phải là số 15–1800 giây."; return false; }
            if (!int.TryParse(_idleTimeout.Text.Trim(), out n) || n < 15 || n > 1800)
            { error = "Lỗi: Timeout im lặng stream phải là số 15–1800 giây."; return false; }
            return true;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string err;
            if (!ValidateRules(out err))
            {
                SetStatus(err, true);
                return;
            }
            if (!ValidateInputs(out err))
            {
                SetStatus(err, true);
                return;
            }
            CancelPendingOp();
            try
            {
                var draft = BuildDraft();
                _storage.SaveSettings(draft); // lưu bản draft trước, lỗi thì settings đang chạy không bị đổi nửa vời
                SavedDraft = draft;
                if (!_deferLiveApply) CopyToLive(draft);
            }
            catch (Exception ex)
            {
                SetStatus("Không lưu được cài đặt: " + ex.Message, true);
                return;
            }
            DialogResult = true;
            Close();
        }

        private async Task TestAsync()
        {
            string err;
            if (!ValidateInputs(out err)) { SetStatus(err, true); return; }
            CancelPendingOp();
            var cts = new CancellationTokenSource();
            _opCts = cts;
            var draft = BuildDraft();
            SetBusy(true);
            SetStatus("Đang kiểm tra kết nối…", false);
            try
            {
                var client = new ApiClient(draft);
                string result = await client.TestConnectionAsync(cts.Token);
                // Ping chat (khi /models bị chặn) cũng đốt token: cộng thống kê.
                try
                {
                    if (client.LastUsage != null && client.LastUsage.EffectiveTotalTokens > 0)
                        _storage.RecordTokenUsage(draft.Model, client.LastUsage, true);
                }
                catch { }
                if (!cts.IsCancellationRequested)
                {
                    _testedResolvedBaseUrl = draft.ResolvedBaseUrl;
                    SetStatus(result, false);
                    FireAndObserve(LoadModelsAsync(false, true));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested) SetStatus("Lỗi: " + ex.Message, true);
            }
            finally
            {
                if (_opCts == cts) { _opCts = null; SetBusy(false); }
                cts.Dispose();
            }
        }

        /// <summary>Tải list model từ gateway rồi nạp vào hộp chọn (không đổ
        /// danh sách vào dòng trạng thái nữa). silent = tự tải khi mở/đổi
        /// Base URL: lỗi chỉ ghi hint, không hiện lỗi đỏ làm user tưởng hỏng.</summary>
        private async Task LoadModelsAsync(bool openPanel, bool silent)
        {
            string err;
            if (!ValidateInputs(out err)) { if (!silent) SetStatus(err, true); return; }
            if (string.IsNullOrWhiteSpace(_baseUrl.Text))
            {
                if (!silent) SetStatus("Nhập Base URL trước rồi bấm Tải model.", true);
                return;
            }
            CancelPendingOp();
            var cts = new CancellationTokenSource();
            _opCts = cts;
            var draft = BuildDraft();
            SetBusy(true);
            if (!silent) SetStatus("Đang tải danh sách model…", false);
            _modelHint.Text = "Đang tải danh sách model từ gateway…";
            try
            {
                var client = new ApiClient(draft);
                var models = await client.ListModelsAsync(cts.Token);
                if (!cts.IsCancellationRequested)
                {
                    _testedResolvedBaseUrl = draft.ResolvedBaseUrl;
                    _allModels = models;
                    _loadedForBaseUrl = ApiClient.NormalizeBaseUrl(draft.BaseUrl);
                    RefreshModelList();
                    if (models.Count == 0)
                    {
                        _modelHint.Text = "Gateway không trả model nào — gõ tay tên model ở ô trên.";
                        if (!silent) SetStatus("Gateway không trả model nào.", false);
                    }
                    else
                    {
                        _modelHint.Text = "Gateway có " + models.Count + " model — bấm Chọn rồi bấm vào model muốn dùng.";
                        if (!silent) SetStatus("Đã tải " + models.Count + " model. Bấm vào model trong list để chọn.", false);
                        if (string.IsNullOrWhiteSpace(_model.Text))
                        {
                            var chatModels = ApiClient.FilterChatModels(models, "");
                            _model.Text = chatModels.Count > 0 ? chatModels[0] : models[0];
                        }
                        if (openPanel)
                        {
                            _modelPanel.Visibility = Visibility.Visible;
                            _modelSearch.Focus();
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested)
                {
                    _modelHint.Text = "Chưa tải được list model (" + ex.Message + ") — vẫn gõ tay tên model được.";
                    if (!silent) SetStatus("Lỗi tải model: " + ex.Message, true);
                }
            }
            finally
            {
                if (_opCts == cts) { _opCts = null; SetBusy(false); }
                cts.Dispose();
            }
        }
    }
}
