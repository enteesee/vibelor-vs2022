using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>Cài đặt API OpenAI-compatible như bản Report Studio.
    /// Key mã hóa DPAPI, chỉ gọi Base URL người dùng nhập, không telemetry.
    /// Layout: 3 thẻ section (API / Quyền agent / Mạng & riêng tư), footer cố định.</summary>
    internal class SettingsWindow : Window
    {
        private readonly AiSettings _s;
        private readonly Storage _storage;
        private TextBox _baseUrl, _model, _proxyUrl, _extraHeaders, _skillsFolder;
        private TextBox _apiKeyVisible;
        private PasswordBox _apiKey;
        private ComboBox _reasoning, _proxyMode, _approval;
        private TextBox _maxTokens, _context, _temperature, _maxSteps;
        private CheckBox _inline, _nativeTools, _showKey;
        private TextBlock _status;

        public SettingsWindow(AiSettings settings, Storage storage)
        {
            _s = settings; _storage = storage;
            Title = "VibeLor — Cài đặt";
            Width = 660; Height = 740;
            MinWidth = 520; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.ToolWindow(this);
            Build();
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

            // Footer: trạng thái + nút
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var test = Theme.Button("Kiểm tra kết nối");
            var models = Theme.Button("Tải model");
            var cancel = Theme.Button("Hủy");
            cancel.IsCancel = true;
            var save = Theme.Button("Lưu", true);
            save.IsDefault = true;
            save.Margin = new Thickness(0);
            test.Click += async (s, e) => await TestAsync();
            models.Click += async (s, e) => await LoadModelsAsync();
            cancel.Click += (s, e) => Close();
            save.Click += (s, e) => { Apply(); _storage.SaveSettings(_s); Close(); };
            buttons.Children.Add(test); buttons.Children.Add(models);
            buttons.Children.Add(cancel); buttons.Children.Add(save);
            DockPanel.SetDock(buttons, Dock.Right);
            footer.Children.Add(buttons);
            _status = Theme.Text("", 12, false, true);
            _status.VerticalAlignment = VerticalAlignment.Center;
            _status.Margin = new Thickness(2, 0, 10, 0);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var panel = new StackPanel();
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
            };
            _showKey.Unchecked += (s, e) =>
            {
                _apiKey.Password = _apiKeyVisible.Text;
                _apiKeyVisible.Visibility = Visibility.Collapsed;
                _apiKey.Visibility = Visibility.Visible;
            };
            api.Children.Add(_showKey);
            _model = Field(api, "Model", _s.Model, "Ví dụ qwen3.8-flash — bấm Tải model để xem gateway có gì");
            api.Children.Add(Label("Reasoning effort"));
            _reasoning = Theme.Combo(new[] { "low", "medium", "high", "(không gửi)" },
                _s.ReasoningEffort == "low" ? 0 : _s.ReasoningEffort == "high" ? 2
                : string.IsNullOrEmpty(_s.ReasoningEffort) ? 3 : 1);
            _reasoning.HorizontalAlignment = HorizontalAlignment.Left;
            _reasoning.MinWidth = 160;
            api.Children.Add(_reasoning);

            // 4 số liệu xếp 2 cột cho gọn.
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            _maxTokens = GridField(grid, 0, 0, "Max output tokens mỗi lượt", _s.MaxOutputTokens.ToString());
            _context = GridField(grid, 0, 2, "Context window (token)", _s.ContextWindow.ToString());
            _temperature = GridField(grid, 1, 0, "Temperature", _s.Temperature.ToString("0.0"));
            _maxSteps = GridField(grid, 1, 2, "Số bước agent tối đa", _s.MaxAgentSteps.ToString());
            api.Children.Add(grid);
            _nativeTools = Theme.Check(
                "Native tool-calling (tắt nếu gateway/model không hỗ trợ tools — tự dùng JSON fallback)",
                _s.NativeToolCalling);
            api.Children.Add(_nativeTools);

            // ----- Thẻ 2: Quyền agent -----
            var rights = Section(panel, "Quyền agent", "Mức tự chủ của agent khi sửa file và chạy lệnh.");
            rights.Children.Add(Label("Chế độ duyệt"));
            _approval = Theme.Combo(new[] { "Ask", "AutoEdit", "FullAuto" }, (int)_s.Approval);
            _approval.HorizontalAlignment = HorizontalAlignment.Left;
            _approval.MinWidth = 160;
            rights.Children.Add(_approval);
            var approvalHint = Theme.Hint("Ask = duyệt từng diff/lệnh · AutoEdit = tự sửa file, lệnh vẫn hỏi · FullAuto = tự làm hết (cân nhắc kỹ).");
            approvalHint.Margin = new Thickness(0, 6, 0, 0);
            rights.Children.Add(approvalHint);
            _inline = Theme.Check("Gợi ý code inline khi gõ (kiểu Copilot, Tab nhận / Esc bỏ — tốn token, mặc định tắt)",
                _s.InlineCompletion);
            rights.Children.Add(_inline);

            // ----- Thẻ 3: Mạng / riêng tư -----
            var net = Section(panel, "Mạng / riêng tư", "Không telemetry, không analytics, không gửi dữ liệu đi nơi khác.");
            net.Children.Add(Label("Proxy"));
            _proxyMode = Theme.Combo(new[] { "system", "manual", "off" },
                _s.ProxyMode == "manual" ? 1 : _s.ProxyMode == "off" ? 2 : 0);
            _proxyMode.HorizontalAlignment = HorizontalAlignment.Left;
            _proxyMode.MinWidth = 160;
            net.Children.Add(_proxyMode);
            _proxyUrl = Field(net, "Proxy URL (khi chọn manual)", _s.ProxyUrl, null);
            _extraHeaders = Field(net, "Header phụ JSON (không ghi đè Authorization)", _s.ExtraHeadersJson, null);
            _skillsFolder = Field(net, "Thư mục skill .md bổ sung", _s.SkillsFolder,
                "Thả file .md vào đây để dạy agent thêm, không sửa code.");
            var note = Theme.Text("Key chỉ lưu trên máy này (DPAPI). Kiểm tra kết nối / Tải model cũng chỉ gọi Base URL ở trên.",
                12, false, true);
            note.Margin = new Thickness(0, 10, 0, 0);
            net.Children.Add(note);

            Content = root;
        }

        /// <summary>Thẻ section: tiêu đề + mô tả + nội dung, trả StackPanel để thêm field.</summary>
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
            var cell = new StackPanel();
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
            _status.Opacity = 1;
            if (isError) _status.Foreground = Theme.Danger;
            else Theme.Fg(_status, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
        }

        private void Apply()
        {
            string newBase = ApiClient.NormalizeBaseUrl(_baseUrl.Text);
            // Đổi origin thì endpoint đã nhớ của origin cũ không còn giá trị
            if (!string.Equals(newBase, ApiClient.NormalizeBaseUrl(_s.BaseUrl), StringComparison.OrdinalIgnoreCase) &&
                _s.ResolvedBaseUrl.Length > 0 &&
                !_s.ResolvedBaseUrl.StartsWith(newBase, StringComparison.OrdinalIgnoreCase))
                _s.ResolvedBaseUrl = "";
            _s.BaseUrl = newBase;
            _s.ApiKey = _showKey.IsChecked == true ? _apiKeyVisible.Text : _apiKey.Password;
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
            SetStatus("Đang kiểm tra…", false);
            try
            {
                var client = new ApiClient(_s);
                SetStatus(await client.TestConnectionAsync(CancellationToken.None), false);
                _storage.SaveSettings(_s);
            }
            catch (Exception ex) { SetStatus("Lỗi: " + ex.Message, true); }
        }

        private async Task LoadModelsAsync()
        {
            Apply();
            SetStatus("Đang tải model…", false);
            try
            {
                var client = new ApiClient(_s);
                var models = await client.ListModelsAsync(CancellationToken.None);
                SetStatus(models.Count == 0 ? "Gateway không trả model nào."
                    : "Model: " + string.Join(", ", models), false);
                if (models.Count > 0 && string.IsNullOrWhiteSpace(_model.Text)) _model.Text = models[0];
                _storage.SaveSettings(_s); // nhớ ResolvedBaseUrl vừa dò được
            }
            catch (Exception ex) { SetStatus("Lỗi: " + ex.Message, true); }
        }
    }
}
