using System;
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
        private TextBox _baseUrl, _model, _proxyUrl, _extraHeaders, _skillsFolder;
        private TextBox _apiKeyVisible;
        private PasswordBox _apiKey;
        private ComboBox _reasoning, _proxyMode, _approval;
        private TextBox _maxTokens, _context, _temperature, _maxSteps;
        private CheckBox _inline, _nativeTools, _showKey, _showOnStartup;
        private CheckBox _autoEdit, _autoCreate, _autoDelete, _autoTerminal, _autoBuildTest;
        private bool _syncingApproval;
        private Button _testBtn, _modelsBtn, _saveBtn;
        private TextBlock _status;
        private CancellationTokenSource _opCts;
        private string _testedResolvedBaseUrl;

        public SettingsWindow(AiSettings settings, Storage storage)
        {
            _s = settings;
            _storage = storage;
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
            _modelsBtn.Click += (s, e) => FireAndObserve(LoadModelsAsync());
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
            _baseUrl = Field(api, "Base URL", _s.BaseUrl, "Ví dụ https://gateway-noi-bo/v1");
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
            _model = Field(api, "Model", _s.Model, "Ví dụ qwen3.8-flash — bấm Tải model để xem gateway có gì");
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
            _approval.HorizontalAlignment = HorizontalAlignment.Left;
            rights.Children.Add(_approval);
            var approvalHint = Theme.Hint("Ask = hỏi trước mọi thay đổi · AutoEdit = tự sửa/tạo file · FullAuto = tự làm hết (cân nhắc kỹ) · Custom = tick từng loại bên dưới. Loại nào không tick, agent phải hỏi confirm trước từng thay đổi loại đó.");
            approvalHint.Margin = new Thickness(0, 6, 0, 0);
            rights.Children.Add(approvalHint);
            rights.Children.Add(Label("Tự động duyệt (auto-approve) từng loại thay đổi"));
            _autoEdit = Theme.Check("Sửa file có sẵn (edit/ghi đè)", _s.AutoApproveEditFile);
            _autoCreate = Theme.Check("Tạo file mới", _s.AutoApproveCreateFile);
            _autoDelete = Theme.Check("Xóa file (cân nhắc kỹ)", _s.AutoApproveDeleteFile);
            _autoTerminal = Theme.Check("Chạy lệnh terminal (cân nhắc kỹ)", _s.AutoApproveTerminal);
            _autoBuildTest = Theme.Check("Build / chạy test", _s.AutoApproveBuildTest);
            foreach (var cb in new[] { _autoEdit, _autoCreate, _autoDelete, _autoTerminal, _autoBuildTest })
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
                    AutoApproveBuildTest = _autoBuildTest.IsChecked == true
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
                }
                finally { _syncingApproval = false; }
            };
            _inline = Theme.Check("Gợi ý code inline khi gõ (kiểu Copilot, Tab nhận / Esc bỏ — tốn token, mặc định tắt)",
                _s.InlineCompletion);
            rights.Children.Add(_inline);
            _showOnStartup = Theme.Check("Hiện VibeLor mặc định khi mở Visual Studio (không cần thì đóng tab; bỏ tick để không tự hiện)",
                _s.ShowOnStartup);
            rights.Children.Add(_showOnStartup);

            // ----- Thẻ 3: Mạng / riêng tư -----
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

            Content = root;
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
                NativeToolCalling = _nativeTools.IsChecked == true,
                Approval = (ApprovalMode)Math.Max(0, Math.Min(3, _approval.SelectedIndex)),
                AutoApproveEditFile = _autoEdit.IsChecked == true,
                AutoApproveCreateFile = _autoCreate.IsChecked == true,
                AutoApproveDeleteFile = _autoDelete.IsChecked == true,
                AutoApproveTerminal = _autoTerminal.IsChecked == true,
                AutoApproveBuildTest = _autoBuildTest.IsChecked == true,
                Mode = _s.Mode,
                InlineCompletion = _inline.IsChecked == true,
                ShowOnStartup = _showOnStartup.IsChecked == true,
                InlineDebounceMs = _s.InlineDebounceMs,
                TerminalTimeoutSeconds = _s.TerminalTimeoutSeconds,
                ProxyMode = (string)_proxyMode.SelectedItem,
                ProxyUrl = _proxyUrl.Text.Trim(),
                ExtraHeadersJson = _extraHeaders.Text.Trim(),
                SkillsFolder = _skillsFolder.Text.Trim(),
                Language = _s.Language
            };

            int n;
            if (int.TryParse(_maxTokens.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.MaxOutputTokens = Math.Max(256, Math.Min(65536, n));
            if (int.TryParse(_context.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.ContextWindow = Math.Max(8000, n);
            double d;
            string tempText = (_temperature.Text ?? "").Trim().Replace(',', '.');
            if (double.TryParse(tempText, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                draft.Temperature = Math.Max(0, Math.Min(2, d));
            if (int.TryParse(_maxSteps.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                draft.MaxAgentSteps = Math.Max(1, Math.Min(200, n));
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
            _s.NativeToolCalling = draft.NativeToolCalling;
            _s.Approval = draft.Approval;
            _s.AutoApproveEditFile = draft.AutoApproveEditFile;
            _s.AutoApproveCreateFile = draft.AutoApproveCreateFile;
            _s.AutoApproveDeleteFile = draft.AutoApproveDeleteFile;
            _s.AutoApproveTerminal = draft.AutoApproveTerminal;
            _s.AutoApproveBuildTest = draft.AutoApproveBuildTest;
            _s.InlineCompletion = draft.InlineCompletion;
            _s.ShowOnStartup = draft.ShowOnStartup;
            _s.ProxyMode = draft.ProxyMode;
            _s.ProxyUrl = draft.ProxyUrl;
            _s.ExtraHeadersJson = draft.ExtraHeadersJson;
            _s.SkillsFolder = draft.SkillsFolder;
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
            if (_proxyMode.SelectedIndex == 1)
            {
                string proxy = (_proxyUrl.Text ?? "").Trim();
                if (proxy.Length == 0 || !Uri.TryCreate(proxy, UriKind.Absolute, out uri))
                { error = "Lỗi: chọn proxy manual thì phải nhập Proxy URL hợp lệ."; return false; }
            }
            int n; double d;
            if (!int.TryParse(_maxTokens.Text.Trim(), out n) || n < 256 || n > 65536)
            { error = "Lỗi: Max output tokens phải là số 256–65536."; return false; }
            if (!int.TryParse(_context.Text.Trim(), out n) || n < 8000)
            { error = "Lỗi: Context window phải là số ≥ 8000."; return false; }
            if (!double.TryParse((_temperature.Text ?? "").Trim().Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d < 0 || d > 2)
            { error = "Lỗi: Temperature phải là số 0–2."; return false; }
            if (!int.TryParse(_maxSteps.Text.Trim(), out n) || n < 1 || n > 200)
            { error = "Lỗi: Số bước agent tối đa phải là số 1–200."; return false; }
            return true;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string err;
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
                CopyToLive(draft);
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
                if (!cts.IsCancellationRequested)
                {
                    _testedResolvedBaseUrl = draft.ResolvedBaseUrl;
                    SetStatus(result, false);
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

        private async Task LoadModelsAsync()
        {
            string err;
            if (!ValidateInputs(out err)) { SetStatus(err, true); return; }
            CancelPendingOp();
            var cts = new CancellationTokenSource();
            _opCts = cts;
            var draft = BuildDraft();
            SetBusy(true);
            SetStatus("Đang tải danh sách model…", false);
            try
            {
                var client = new ApiClient(draft);
                var models = await client.ListModelsAsync(cts.Token);
                if (!cts.IsCancellationRequested)
                {
                    _testedResolvedBaseUrl = draft.ResolvedBaseUrl;
                    SetStatus(models.Count == 0 ? "Gateway không trả model nào."
                        : "Model (" + models.Count + "): " + string.Join(", ", models), false);
                    if (models.Count > 0 && string.IsNullOrWhiteSpace(_model.Text))
                        _model.Text = models[0];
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
    }
}
