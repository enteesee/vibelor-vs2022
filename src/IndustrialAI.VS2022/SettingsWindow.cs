using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using IndustrialAI.Core;

namespace IndustrialAI.VS2022
{
    /// <summary>Cài đặt API OpenAI-compatible như Industrial Report Studio.
    /// Key mã hóa DPAPI, chỉ gọi Base URL người dùng nhập, không telemetry.</summary>
    internal class SettingsWindow : Window
    {
        private readonly AiSettings _s;
        private readonly Storage _storage;
        private TextBox _baseUrl, _model, _proxyUrl, _extraHeaders, _skillsFolder;
        private PasswordBox _apiKey;
        private ComboBox _reasoning, _proxyMode, _approval;
        private TextBox _maxTokens, _context, _temperature, _maxSteps;
        private CheckBox _inline, _nativeTools;
        private TextBlock _status;

        public SettingsWindow(AiSettings settings, Storage storage)
        {
            _s = settings; _storage = storage;
            Title = "Industrial AI — Cài đặt";
            Width = 640; Height = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);
            Build();
        }

        private void Build()
        {
            var root = new DockPanel { Margin = new Thickness(14) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var test = Theme.Button("Kiểm tra kết nối");
            var models = Theme.Button("Tải model");
            var cancel = Theme.Button("Hủy");
            var save = Theme.Button("Lưu", true);
            test.Click += async (s, e) => await TestAsync();
            models.Click += async (s, e) => await LoadModelsAsync();
            cancel.Click += (s, e) => Close();
            save.Click += (s, e) => { Apply(); _storage.SaveSettings(_s); Close(); };
            buttons.Children.Add(test); buttons.Children.Add(models);
            buttons.Children.Add(cancel); buttons.Children.Add(save);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            _status = Theme.Text("", 12, false, true);
            _status.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);

            var panel = new StackPanel();
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };
            root.Children.Add(scroll);

            panel.Children.Add(Theme.Text("API (OpenAI-compatible, gateway nội bộ)", 14, true));
            _baseUrl = Field(panel, "Base URL (ví dụ https://gateway-noi-bo/v1)", _s.BaseUrl);
            panel.Children.Add(Label("API key (mã hóa DPAPI theo tài khoản Windows, không ghi log)"));
            _apiKey = new PasswordBox { Password = _s.ApiKey ?? "", Padding = new Thickness(7, 5, 7, 5), FontSize = 12.5 };
            Theme.Bg(_apiKey, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundBrushKey);
            Theme.Fg(_apiKey, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            Theme.BorderBrush(_apiKey, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
            panel.Children.Add(_apiKey);
            _model = Field(panel, "Model (ví dụ qwen3.8-flash)", _s.Model);
            panel.Children.Add(Label("Reasoning effort"));
            _reasoning = Theme.Combo(new[] { "low", "medium", "high", "(không gửi)" },
                _s.ReasoningEffort == "low" ? 0 : _s.ReasoningEffort == "high" ? 2 : string.IsNullOrEmpty(_s.ReasoningEffort) ? 3 : 1);
            panel.Children.Add(_reasoning);
            _maxTokens = Field(panel, "Max output tokens mỗi lượt", _s.MaxOutputTokens.ToString());
            _context = Field(panel, "Context window (token)", _s.ContextWindow.ToString());
            _temperature = Field(panel, "Temperature", _s.Temperature.ToString("0.0"));
            _maxSteps = Field(panel, "Số bước agent tối đa", _s.MaxAgentSteps.ToString());
            _nativeTools = Check(panel, "Native tool-calling (tắt nếu gateway/model không hỗ trợ tools, dùng JSON fallback)", _s.NativeToolCalling);

            panel.Children.Add(Spacer());
            panel.Children.Add(Theme.Text("Quyền agent", 14, true));
            panel.Children.Add(Label("Chế độ duyệt (Ask = hỏi từng thay đổi; AutoEdit = tự sửa file, lệnh vẫn hỏi; FullAuto = tự làm hết)"));
            _approval = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto" }, (int)_s.Approval);
            panel.Children.Add(_approval);
            _inline = Check(panel, "Gợi ý code inline khi gõ (Copilot-like, tốn token)", _s.InlineCompletion);

            panel.Children.Add(Spacer());
            panel.Children.Add(Theme.Text("Mạng / riêng tư", 14, true));
            panel.Children.Add(Label("Proxy"));
            _proxyMode = Theme.Combo(new[] { "system", "manual", "off" },
                _s.ProxyMode == "manual" ? 1 : _s.ProxyMode == "off" ? 2 : 0);
            panel.Children.Add(_proxyMode);
            _proxyUrl = Field(panel, "Proxy URL (khi manual)", _s.ProxyUrl);
            _extraHeaders = Field(panel, "Header phụ JSON (không ghi đè Authorization)", _s.ExtraHeadersJson);
            _skillsFolder = Field(panel, "Thư mục skill .md bổ sung", _s.SkillsFolder);
            var note = Theme.Text("Chỉ gọi Base URL bạn nhập. Không telemetry, không gửi dữ liệu đi nơi khác. Key lưu mã hóa DPAPI trên máy này.", 12, false, true);
            note.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(note);
            Content = root;
        }

        private static TextBlock Label(string text)
        {
            var t = Theme.Text(text, 12, false, true);
            t.Margin = new Thickness(0, 10, 0, 3);
            return t;
        }
        private static FrameworkElement Spacer() { return new Border { Height = 16 }; }
        private TextBox Field(StackPanel panel, string label, string value)
        {
            panel.Children.Add(Label(label));
            var tb = Theme.Input();
            tb.Text = value ?? "";
            panel.Children.Add(tb);
            return tb;
        }
        private CheckBox Check(StackPanel panel, string label, bool value)
        {
            var cb = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 10, 0, 0), FontSize = 12.5 };
            Theme.Fg(cb, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            panel.Children.Add(cb);
            return cb;
        }

        private void Apply()
        {
            _s.BaseUrl = ApiClient.NormalizeBaseUrl(_baseUrl.Text);
            _s.ApiKey = _apiKey.Password;
            _s.Model = _model.Text.Trim();
            _s.ReasoningEffort = _reasoning.SelectedIndex == 3 ? "" : (string)_reasoning.SelectedItem;
            int n;
            if (int.TryParse(_maxTokens.Text, out n)) _s.MaxOutputTokens = Math.Max(256, Math.Min(65536, n));
            if (int.TryParse(_context.Text, out n)) _s.ContextWindow = Math.Max(8000, n);
            double d;
            if (double.TryParse(_temperature.Text, out d)) _s.Temperature = Math.Max(0, Math.Min(2, d));
            if (int.TryParse(_maxSteps.Text, out n)) _s.MaxAgentSteps = Math.Max(1, Math.Min(200, n));
            _s.NativeToolCalling = _nativeTools.IsChecked == true;
            _s.Approval = (ApprovalMode)_approval.SelectedIndex;
            _s.InlineCompletion = _inline.IsChecked == true;
            _s.ProxyMode = (string)_proxyMode.SelectedItem;
            _s.ProxyUrl = _proxyUrl.Text.Trim();
            _s.ExtraHeadersJson = _extraHeaders.Text.Trim();
            _s.SkillsFolder = _skillsFolder.Text.Trim();
        }

        private async Task TestAsync()
        {
            Apply();
            _status.Text = "Đang kiểm tra…";
            try
            {
                var client = new ApiClient(_s);
                _status.Text = await client.TestConnectionAsync(CancellationToken.None);
                _storage.SaveSettings(_s);
            }
            catch (Exception ex) { _status.Text = "Lỗi: " + ex.Message; }
        }

        private async Task LoadModelsAsync()
        {
            Apply();
            _status.Text = "Đang tải model…";
            try
            {
                var client = new ApiClient(_s);
                var models = await client.ListModelsAsync(CancellationToken.None);
                _status.Text = models.Count == 0 ? "Gateway không trả model nào."
                    : "Model: " + string.Join(", ", models);
                if (models.Count > 0 && string.IsNullOrWhiteSpace(_model.Text)) _model.Text = models[0];
            }
            catch (Exception ex) { _status.Text = "Lỗi: " + ex.Message; }
        }
    }
}
