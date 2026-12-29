using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;

namespace VibeLor.VS2022
{
    /// <summary>UI theo theme Visual Studio (sáng/tối/blue tự đổi theo VS).
    /// Nền/chữ/viền lấy từ EnvironmentColors dynamic resource — không hardcode
    /// màu nền hay chữ chính, nên đổi theme VS là UI đổi theo ngay.
    /// Chỉ màu nhấn/trạng thái (accent, xanh diff, đỏ lỗi) là cố định vì
    /// chúng đọc được trên cả nền sáng lẫn tối.</summary>
    internal static class Theme
    {
        public static readonly Brush Accent = Frozen(0x2F, 0x7C, 0xF6);
        public static readonly Brush AccentDark = Frozen(0x1F, 0x5F, 0xC4);
        public static readonly Brush Success = Frozen(0x2E, 0xA0, 0x43);
        public static readonly Brush Danger = Frozen(0xD1, 0x34, 0x38);
        public static readonly Brush Warning = Frozen(0xB0, 0x7D, 0x10);
        // Nền tint trong suốt cho dòng diff +/- (đọc được trên sáng lẫn tối).
        public static readonly Brush DiffAddBg = FrozenA(0x2E, 0x2E, 0xA0, 0x43);
        public static readonly Brush DiffDelBg = FrozenA(0x2E, 0xD1, 0x34, 0x38);
        public static readonly Brush AccentSoftBg = FrozenA(0x26, 0x2F, 0x7C, 0xF6);

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Brush FrozenA(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public static readonly FontFamily UiFont = new FontFamily("Segoe UI");
        public static readonly FontFamily CodeFont = new FontFamily("Consolas, Cascadia Mono, Courier New");

        public static void Bg(FrameworkElement el, object key) { el.SetResourceReference(Control.BackgroundProperty, key); }
        public static void Fg(FrameworkElement el, object key) { el.SetResourceReference(Control.ForegroundProperty, key); }
        public static void BorderBrush(FrameworkElement el, object key) { el.SetResourceReference(Control.BorderBrushProperty, key); }

        public static void ToolWindow(FrameworkElement el)
        {
            Bg(el, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(el, EnvironmentColors.ToolWindowTextBrushKey);
        }

        // ---------- Chữ ----------

        public static TextBlock Text(string text, double size = 12.5, bool bold = false, bool muted = false)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = UiFont,
                LineHeight = size * 1.45
            };
            Fg(tb, EnvironmentColors.ToolWindowTextBrushKey);
            if (muted) tb.Opacity = 0.72;
            return tb;
        }

        /// <summary>Tiêu đề section trong Settings / thẻ chào.</summary>
        public static TextBlock SectionTitle(string text)
        {
            var tb = Text(text, 13.5, true);
            tb.Margin = new Thickness(0, 0, 0, 2);
            return tb;
        }

        /// <summary>Dòng mô tả nhỏ dưới tiêu đề/field.</summary>
        public static TextBlock Hint(string text)
        {
            var tb = Text(text, 11.5, false, true);
            tb.Margin = new Thickness(0, 0, 0, 8);
            return tb;
        }

        /// <summary>Nhãn vai trò trên thẻ tin nhắn: chấm màu + tên nhỏ in hoa.</summary>
        public static StackPanel RoleHeader(string name, Brush dot)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            panel.Children.Add(new Ellipse
            {
                Width = 8, Height = 8,
                Fill = dot,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            var label = Text(name.ToUpperInvariant(), 10.5, true, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(label);
            return panel;
        }

        /// <summary>Logo chữ V trong ô bo góc màu accent (header chat).</summary>
        public static Border Logo(double size = 26)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(7),
                Background = Accent,
                Child = new TextBlock
                {
                    Text = "V",
                    Foreground = Brushes.White,
                    FontFamily = UiFont,
                    FontSize = size * 0.58,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        public static Border Divider()
        {
            var d = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 6), Opacity = 0.6 };
            Bg(d, EnvironmentColors.ToolWindowBorderBrushKey);
            return d;
        }

        // ---------- Nút ----------

        // Template bo góc + lớp phủ hover/pressed dùng chung cho mọi nút.
        // Màu lấy qua TemplateBinding nên nút vẫn theo theme VS / accent.
        private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"6\">" +
            "    <Grid>" +
            "      <Border x:Name=\"hover\" CornerRadius=\"6\" Background=\"#808080\" Opacity=\"0\"/>" +
            "      <ContentPresenter Margin=\"{TemplateBinding Padding}\" HorizontalAlignment=\"Center\"" +
            "                        VerticalAlignment=\"Center\" RecognizesAccessKey=\"True\"/>" +
            "    </Grid>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.16\"/></Trigger>" +
            "    <Trigger Property=\"IsPressed\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Background\" Value=\"#000000\"/>" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.18\"/></Trigger>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2F7CF6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter Property=\"Opacity\" Value=\"0.45\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        public static Button Button(string text, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Template = ButtonTemplate,
                Padding = new Thickness(12, 5, 12, 6),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 12.5,
                FontFamily = UiFont,
                Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(1)
            };
            if (primary)
            {
                b.Background = Accent;
                b.Foreground = Brushes.White;
                b.BorderBrush = AccentDark;
                b.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                Bg(b, EnvironmentColors.ToolWindowBackgroundBrushKey);
                Fg(b, EnvironmentColors.ToolWindowTextBrushKey);
                BorderBrush(b, EnvironmentColors.ToolWindowBorderBrushKey);
            }
            return b;
        }

        /// <summary>Nút chữ không viền cho header (Lịch sử / Undo / Chat mới / Cài đặt).</summary>
        public static Button GhostButton(string text)
        {
            var b = Button(text);
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            b.Padding = new Thickness(8, 4, 8, 5);
            b.Margin = new Thickness(0, 0, 2, 0);
            b.Opacity = 0.9;
            return b;
        }

        /// <summary>Chip gợi ý prompt ở thẻ chào — bấm là điền vào ô nhập.</summary>
        public static Button Chip(string text)
        {
            var b = Button(text);
            b.Background = AccentSoftBg;
            b.BorderBrush = Accent;
            b.Padding = new Thickness(10, 4, 10, 5);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.FontSize = 12;
            return b;
        }

        // ---------- Ô nhập ----------

        private static readonly ControlTemplate TextBoxTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"TextBox\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"6\">" +
            "    <ScrollViewer x:Name=\"PART_ContentHost\" Margin=\"{TemplateBinding Padding}\"" +
            "                  VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2F7CF6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter Property=\"Opacity\" Value=\"0.55\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        public static TextBox Input(bool multiline = false)
        {
            var tb = new TextBox
            {
                Template = TextBoxTemplate,
                FontSize = 12.5,
                FontFamily = UiFont,
                Padding = new Thickness(8, 6, 8, 6),
                BorderThickness = new Thickness(1),
                AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
            };
            Bg(tb, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(tb, EnvironmentColors.ToolWindowTextBrushKey);
            BorderBrush(tb, EnvironmentColors.ToolWindowBorderBrushKey);
            return tb;
        }

        public static PasswordBox Password()
        {
            var pb = new PasswordBox
            {
                FontSize = 12.5,
                FontFamily = UiFont,
                Padding = new Thickness(8, 6, 8, 6),
                BorderThickness = new Thickness(1)
            };
            Bg(pb, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(pb, EnvironmentColors.ToolWindowTextBrushKey);
            BorderBrush(pb, EnvironmentColors.ToolWindowBorderBrushKey);
            return pb;
        }

        public static ComboBox Combo(string[] items, int selected)
        {
            var cb = new ComboBox
            {
                FontSize = 12,
                FontFamily = UiFont,
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 6, 0),
                MinWidth = 96,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            foreach (var i in items) cb.Items.Add(i);
            cb.SelectedIndex = selected;
            Bg(cb, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(cb, EnvironmentColors.ToolWindowTextBrushKey);
            BorderBrush(cb, EnvironmentColors.ToolWindowBorderBrushKey);
            return cb;
        }

        public static CheckBox Check(string label, bool value)
        {
            var cb = new CheckBox
            {
                Content = label,
                IsChecked = value,
                Margin = new Thickness(0, 10, 0, 0),
                FontSize = 12.5,
                FontFamily = UiFont,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            Fg(cb, EnvironmentColors.ToolWindowTextBrushKey);
            return cb;
        }

        // ---------- Thẻ ----------

        /// <summary>Thẻ tin nhắn/section: bo góc 10, viền theme, bóng rất nhẹ.</summary>
        public static Border Card()
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 10),
                Margin = new Thickness(10, 4, 10, 4),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 8,
                    ShadowDepth = 1,
                    Opacity = 0.12,
                    Color = Colors.Black
                }
            };
            Bg(border, EnvironmentColors.ToolWindowBackgroundBrushKey);
            BorderBrush(border, EnvironmentColors.ToolWindowBorderBrushKey);
            return border;
        }

        /// <summary>Thẻ có thanh màu dọc bên trái (tool card / lỗi / hệ thống).</summary>
        public static Border AccentCard(Brush bar)
        {
            var outer = Card();
            outer.Padding = new Thickness(0);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var strip = new Border
            {
                Background = bar,
                CornerRadius = new CornerRadius(10, 0, 0, 10)
            };
            Grid.SetColumn(strip, 0);
            grid.Children.Add(strip);
            outer.Child = grid;
            return outer;
        }

        /// <summary>Đặt nội dung vào cột phải của AccentCard.</summary>
        public static void SetAccentCardContent(Border card, UIElement content)
        {
            var grid = (Grid)card.Child;
            var host = new Border { Padding = new Thickness(11, 8, 12, 9), Child = content };
            Grid.SetColumn(host, 1);
            grid.Children.Add(host);
        }
    }
}
