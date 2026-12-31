using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;
using VibeLor.Core;

namespace VibeLor.VS2022
{
    /// <summary>UI theo theme Visual Studio (sáng/tối/blue tự đổi theo VS).
    /// Nền/chữ/viền lấy từ EnvironmentColors dynamic resource — không hardcode
    /// màu nền hay chữ chính, nên đổi theme VS là UI đổi theo ngay.
    /// Chỉ màu nhấn/trạng thái (accent, xanh diff, đỏ lỗi) là cố định vì
    /// chúng đọc được trên cả nền sáng lẫn tối.</summary>
    internal static class Theme
    {
        // Màu nhấn/trạng thái đã cân chỉnh độ tương phản cho cả nền tối (#1E/#25) lẫn sáng (#F5/#FF).
        public static readonly Brush Accent = Frozen(0x2B, 0x72, 0xE6);
        public static readonly Brush AccentDark = Frozen(0x1E, 0x58, 0xB8);
        public static readonly Brush Success = Frozen(0x2E, 0xA0, 0x43);
        public static readonly Brush Danger = Frozen(0xE5, 0x48, 0x4D);
        public static readonly Brush Warning = Frozen(0xD4, 0x94, 0x1A);
        public static readonly Brush GutterFg = FrozenA(0xA6, 0x80, 0x80, 0x80);
        // Nền tint trong suốt cho dòng diff +/- (đọc được trên sáng lẫn tối).
        public static readonly Brush DiffAddBg = FrozenA(0x2E, 0x2E, 0xA0, 0x43);
        public static readonly Brush DiffDelBg = FrozenA(0x2E, 0xE5, 0x48, 0x4D);
        public static readonly Brush AccentSoftBg = FrozenA(0x26, 0x2B, 0x72, 0xE6);
        // Nền thẻ tin nhắn của người dùng: tint accent RẤT nhạt (8%) trên nền
        // chính — đủ để quét mắt phân biệt lượt của mình, không còn là hộp
        // sáng nổi hẳn lên gây rối mắt ở theme tối (user chốt 31/12/2026).
        public static readonly Brush UserCardBg = FrozenA(0x14, 0x2B, 0x72, 0xE6);
        // Nền tint mềm theo trạng thái cho badge/pill (thông báo vàng, lỗi đỏ,
        // xong xanh) — badge phải cùng họ màu với chấm trạng thái, không để
        // badge xanh accent lạc tông trên thẻ lỗi/thông báo (rà soát màu 30/12/2026).
        public static readonly Brush SuccessSoftBg = FrozenA(0x26, 0x2E, 0xA0, 0x43);
        public static readonly Brush DangerSoftBg = FrozenA(0x26, 0xE5, 0x48, 0x4D);
        public static readonly Brush WarningSoftBg = FrozenA(0x2E, 0xD4, 0x94, 0x1A);
        public static readonly Brush CodeBlockBg = FrozenA(0x18, 0x80, 0x80, 0x80);

        // Palette suy từ màu nền tool window thật của VS (đọc bằng VSColorTheme,
        // cập nhật khi đổi theme): thẻ/input nổi nhẹ trên nền thay vì trùng màu
        // nền chỉ còn viền mỏng — nguyên nhân UI trông phẳng/xấu ở bản ≤1.2.15.
        // Brush KHÔNG freeze để đổi Color tại chỗ là mọi phần tử đang dùng tự đổi.
        public static readonly SolidColorBrush SurfaceBrush = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x30));
        public static readonly SolidColorBrush SurfaceAltBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E));
        public static readonly SolidColorBrush BorderSoftBrush = new SolidColorBrush(Color.FromRgb(0x45, 0x45, 0x4A));
        // Viền mảnh mờ cho thẻ/code block: chỉ gợi đường biên, không vẽ khung
        // sáng quanh mọi khối nội dung như BorderSoftBrush cũ.
        public static readonly SolidColorBrush BorderFaintBrush = new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x3C));
        public static readonly SolidColorBrush MutedBrush = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xAD));
        public static readonly SolidColorBrush CodeBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x22));

        static Theme()
        {
            RefreshPalette();
            try { VSColorTheme.ThemeChanged += e => RefreshPalette(); }
            catch { /* không đăng ký được thì palette lúc khởi động vẫn đúng */ }
        }

        private static Color Blend(Color from, Color to, double t)
        {
            return Color.FromRgb(
                (byte)Math.Round(from.R + (to.R - from.R) * t),
                (byte)Math.Round(from.G + (to.G - from.G) * t),
                (byte)Math.Round(from.B + (to.B - from.B) * t));
        }

        private static void RefreshPalette()
        {
            try
            {
                var gdi = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
                var bg = Color.FromRgb(gdi.R, gdi.G, gdi.B);
                double lum = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
                var white = Color.FromRgb(0xFF, 0xFF, 0xFF);
                var black = Color.FromRgb(0x00, 0x00, 0x00);
                if (lum < 0.5)
                {
                    // Theme tối: bề mặt chỉ sáng hơn nền một nấc RẤT nhẹ (bản cũ
                    // SurfaceAlt +11% + viền +20% làm mọi thẻ thành hộp sáng
                    // rối mắt); phân biệt vai trò bằng nhãn màu + khoảng cách.
                    SurfaceBrush.Color = Blend(bg, white, 0.04);
                    SurfaceAltBrush.Color = Blend(bg, white, 0.075);
                    BorderSoftBrush.Color = Blend(bg, white, 0.14);
                    BorderFaintBrush.Color = Blend(bg, white, 0.08);
                    MutedBrush.Color = Blend(bg, white, 0.58);
                    CodeBrush.Color = Blend(bg, black, 0.35);
                }
                else
                {
                    // Theme sáng: thẻ gần trắng nhưng không chói, input xám rất
                    // nhẹ, viền xám nhạt mảnh.
                    SurfaceBrush.Color = Blend(bg, white, 0.5);
                    SurfaceAltBrush.Color = Blend(bg, black, 0.04);
                    BorderSoftBrush.Color = Blend(bg, black, 0.13);
                    BorderFaintBrush.Color = Blend(bg, black, 0.08);
                    MutedBrush.Color = Blend(bg, black, 0.52);
                    CodeBrush.Color = Blend(bg, black, 0.07);
                }
            }
            catch { /* ngoài VS (test/designer): giữ palette tối mặc định ở trên */ }
        }

        /// <summary>Gradient accent dùng cho logo + nút chính + bong bóng người dùng.</summary>
        public static readonly Brush AccentGradient = MakeAccentGradient();

        private static Brush MakeAccentGradient()
        {
            var g = new LinearGradientBrush(
                Color.FromRgb(0x3D, 0x8B, 0xFD), Color.FromRgb(0x6D, 0x5C, 0xF6),
                new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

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

        // Fallback Segoe UI Symbol/Emoji cho ký hiệu còn sót; emoji màu WPF vẫn
        // không render được nên chữ hiển thị còn qua DisplayText.Sanitize.
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI, Segoe UI Symbol, Segoe UI Emoji");
        public static readonly FontFamily CodeFont = new FontFamily("Consolas, Cascadia Mono, Courier New");

        /// <summary>Gán dynamic background theo đúng kiểu phần tử (Border/Panel không kế thừa Control).</summary>
        public static void Bg(FrameworkElement el, object key)
        {
            if (el is Border) el.SetResourceReference(Border.BackgroundProperty, key);
            else if (el is Panel) el.SetResourceReference(Panel.BackgroundProperty, key);
            else el.SetResourceReference(Control.BackgroundProperty, key);
        }

        public static void Fg(FrameworkElement el, object key)
        {
            if (el is TextBlock) el.SetResourceReference(TextBlock.ForegroundProperty, key);
            else el.SetResourceReference(Control.ForegroundProperty, key);
        }

        /// <summary>Gán dynamic BorderBrush theo đúng kiểu phần tử (Border khác Control).</summary>
        public static void BorderBrush(FrameworkElement el, object key)
        {
            if (el is Border) el.SetResourceReference(Border.BorderBrushProperty, key);
            else el.SetResourceReference(Control.BorderBrushProperty, key);
        }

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
                Text = DisplayText.Sanitize(text),
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = UiFont,
                LineHeight = size * 1.45
            };
            // Chữ mờ dùng màu muted thật theo theme thay vì Opacity (opacity làm
            // chữ nhòe/xám bẩn trên nền thẻ, nhất là theme tối).
            if (muted) tb.Foreground = MutedBrush;
            else Fg(tb, EnvironmentColors.ToolWindowTextBrushKey);
            return tb;
        }

        /// <summary>Chữ chọn/copy được như text thường (user chốt 30/12/2026:
        /// kéo dê chọn từng đoạn trong câu trả lời rồi Ctrl+C): RichTextBox
        /// chỉ đọc, nền trong suốt, không viền, không thanh cuộn riêng —
        /// trông y hệt TextBlock cũ nhưng bôi đen/copy từng đoạn được, kể cả
        /// kéo qua nhiều đoạn văn trong cùng một tin nhắn. Caller tự thêm
        /// Paragraph/BlockUIContainer vào Document và gắn SelectionCopyMenu
        /// + ForwardMouseWheel (RichTextBox có ScrollViewer trong ruột, không
        /// chuyển cuộn chuột ra ngoài là nó nuốt mất cuộn của cả khung chat).</summary>
        public static RichTextBox SelectableText(double size = 12.5, FontFamily font = null, double lineHeight = 0)
        {
            var box = new RichTextBox
            {
                IsReadOnly = true,
                // BẮT BUỘC true: mặc định false thì WPF ép IsEnabled=false cho
                // MỌI control nhúng trong document (BlockUIContainer) — nút
                // icon sao chép ở header code block nhìn thấy mà bấm không
                // ăn, hộp code lồng trong cũng bị khóa chọn/cuộn (lỗi thật
                // tới 1.2.29, user yêu cầu chắc chắn nút copy dùng được
                // 31/12/2026). IsReadOnly vẫn giữ nên chữ không sửa được,
                // chỉ control nhúng mới bấm được. CI guard chặn tái phát.
                IsDocumentEnabled = true,
                IsReadOnlyCaretVisible = false,
                IsTabStop = false,
                FocusVisualStyle = null,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                FontFamily = font ?? UiFont,
                FontSize = size,
                SelectionBrush = Accent,
                Cursor = Cursors.IBeam,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = font ?? UiFont,
                FontSize = size,
                LineHeight = lineHeight > 0 ? lineHeight : size * 1.45
            };
            doc.SetResourceReference(TextElement.ForegroundProperty,
                EnvironmentColors.ToolWindowTextBrushKey);
            box.Document = doc;
            Fg(box, EnvironmentColors.ToolWindowTextBrushKey);
            return box;
        }

        /// <summary>Đoạn văn trong SelectableText: margin/line-height như
        /// TextBlock đoạn văn cũ để layout không nhảy khi đổi sang chọn được.</summary>
        public static Paragraph Para(double size = 12.5)
        {
            return new Paragraph
            {
                Margin = new Thickness(0),
                FontSize = size,
                LineHeight = size * 1.45
            };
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

        /// <summary>Nhãn vai trò trên thẻ tin nhắn: avatar bo góc chữ cái đầu + tên đậm
        /// + badge loại nội dung (Trả lời / Yêu cầu / Thông báo...) để nhận diện
        /// rõ đâu là chat thường, đâu là hành động AI thực hiện.</summary>
        public static StackPanel RoleHeader(string name, Brush dot, string badge = null, Brush badgeBrush = null)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            panel.Children.Add(new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(6),
                Background = dot,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0),
                Child = new TextBlock
                {
                    Text = string.IsNullOrEmpty(name) ? "V" : name.Substring(0, 1).ToUpperInvariant(),
                    Foreground = Brushes.White,
                    FontFamily = UiFont,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
            var label = Text(name, 12, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(label);
            if (!string.IsNullOrEmpty(badge))
            {
                // Badge cùng họ màu với vai trò/trạng thái: trả lời/yêu cầu
                // accent, thông báo vàng, lỗi đỏ — không badge xanh lạc tông.
                Brush fg = badgeBrush ?? Accent;
                Brush bg = fg == Danger ? DangerSoftBg
                    : fg == Warning ? WarningSoftBg
                    : fg == Success ? SuccessSoftBg
                    : AccentSoftBg;
                panel.Children.Add(new Border
                {
                    Background = bg,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 1, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = badge.ToUpperInvariant(),
                        FontFamily = UiFont,
                        FontSize = 9.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = fg
                    }
                });
            }
            return panel;
        }

        /// <summary>Logo chữ V trong ô bo góc gradient accent (header chat).</summary>
        public static Border Logo(double size = 28)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(8),
                Background = AccentGradient,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "V",
                    Foreground = Brushes.White,
                    FontFamily = UiFont,
                    FontSize = size * 0.56,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        public static Border Divider()
        {
            var d = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 6), Opacity = 0.65 };
            Bg(d, EnvironmentColors.ToolWindowBorderBrushKey);
            return d;
        }

        // ---------- Nút ----------

        // LƯU Ý SỐNG CÒN: mọi template XamlReader.Parse dùng x:Name BẮT BUỘC khai báo
        // xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ở thẻ gốc. Thiếu là
        // static initializer của Theme ném XamlParseException "'x' is an undeclared
        // prefix" ngay lần chạm Theme đầu tiên — mọi lệnh mở VibeLor/Cài đặt/Chat mới
        // đều chết "Exception has been thrown by the target of an invocation"
        // (dính thật trên VS2022 17.9.5, log 30/12/2026). CI guard chặn tái phát.

        private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"8\" SnapsToDevicePixels=\"True\">" +
            "    <Grid>" +
            "      <Border x:Name=\"hover\" CornerRadius=\"7\" Background=\"#808080\" Opacity=\"0\"/>" +
            "      <ContentPresenter Margin=\"{TemplateBinding Padding}\" HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\"" +
            "                        VerticalAlignment=\"Center\" RecognizesAccessKey=\"True\"/>" +
            "    </Grid>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.16\"/></Trigger>" +
            "    <Trigger Property=\"IsPressed\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Background\" Value=\"#000000\"/>" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.20\"/></Trigger>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2B72E6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter TargetName=\"bd\" Property=\"Opacity\" Value=\"0.42\"/></Trigger>" +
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
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            if (primary)
            {
                b.Background = AccentGradient;
                b.Foreground = Brushes.White;
                b.BorderBrush = AccentDark;
                b.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                b.Background = SurfaceAltBrush;
                Fg(b, EnvironmentColors.ToolWindowTextBrushKey);
                b.BorderBrush = BorderSoftBrush;
            }
            return b;
        }

        // Nút Gửi ở composer: ô vuông bo góc kiểu logo (logo 28x28 bo 8) thay vì
        // tròn xoe (user chốt 30/12/2026) — cùng ngôn ngữ hình với logo V ở
        // header, gọn hơn hàng pill chọn model/chế độ. Icon vẽ bằng Path vector
        // căn giữa tuyệt đối, không dùng glyph chữ ↑ vì metric font lệch tâm.
        private static readonly ControlTemplate CircleButtonTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"8\" SnapsToDevicePixels=\"True\">" +
            "    <Grid>" +
            "      <Border x:Name=\"hover\" CornerRadius=\"7\" Background=\"#808080\" Opacity=\"0\"/>" +
            "      <ContentPresenter HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/>" +
            "    </Grid>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.16\"/></Trigger>" +
            "    <Trigger Property=\"IsPressed\" Value=\"True\">" +
            "      <Setter TargetName=\"hover\" Property=\"Background\" Value=\"#000000\"/>" +
            "      <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.20\"/></Trigger>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2B72E6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter TargetName=\"bd\" Property=\"Opacity\" Value=\"0.42\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        /// <summary>Nút ô vuông bo góc 28x28 kiểu logo chứa icon vector (Gửi/Lưu
        /// khi sửa mục hàng đợi). Cùng cao 28 với hàng pill chọn model/chế độ
        /// cho gọn diện tích, thẳng hàng tuyệt đối.</summary>
        public static Button CircleIconButton(UIElement icon, bool primary = false)
        {
            var b = new Button
            {
                Content = icon,
                Template = CircleButtonTemplate,
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            if (primary)
            {
                b.Background = AccentGradient;
                b.BorderBrush = AccentDark;
            }
            else
            {
                b.Background = SurfaceAltBrush;
                b.BorderBrush = BorderSoftBrush;
            }
            return b;
        }

        /// <summary>Mũi tên gửi vẽ vector, tâm icon trùng tâm nút tròn.</summary>
        public static Path SendArrowIcon()
        {
            return new Path
            {
                Data = Geometry.Parse("M8,13.5 L8,2.5 M3,7.5 L8,2.5 L13,7.5"),
                Stroke = Brushes.White,
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 16,
                Height = 16,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Ô vuông dừng vẽ vector, tâm icon trùng tâm nút tròn.</summary>
        public static Rectangle StopSquareIcon()
        {
            return new Rectangle
            {
                Width = 10,
                Height = 10,
                RadiusX = 2,
                RadiusY = 2,
                Fill = Danger,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Icon sao chép vector (hai tờ giấy chồng nhau) — thay chữ
        /// "Sao chép" ở header code block cho gọn (user chốt 30/12/2026).</summary>
        public static Canvas CopyIcon(Brush stroke = null)
        {
            var c = new Canvas { Width = 14, Height = 14 };
            var back = new Rectangle
            {
                Width = 9, Height = 9, RadiusX = 2, RadiusY = 2,
                Stroke = stroke ?? MutedBrush, StrokeThickness = 1.4,
                Fill = Brushes.Transparent
            };
            Canvas.SetLeft(back, 4.5); Canvas.SetTop(back, 0.5);
            var front = new Rectangle
            {
                Width = 9, Height = 9, RadiusX = 2, RadiusY = 2,
                Stroke = stroke ?? MutedBrush, StrokeThickness = 1.4,
                Fill = SurfaceBrush
            };
            Canvas.SetLeft(front, 0.5); Canvas.SetTop(front, 4.5);
            c.Children.Add(back);
            c.Children.Add(front);
            return c;
        }

        /// <summary>Dấu tick vector (đã chép / lưu bản sửa mục hàng đợi).</summary>
        public static Path CheckIcon(Brush stroke = null)
        {
            return new Path
            {
                Data = Geometry.Parse("M2.5,8.5 L6,12 L13.5,3.5"),
                Stroke = stroke ?? Brushes.White,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 16,
                Height = 16,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Bút chì sửa vector nhỏ cho mục hàng đợi.</summary>
        public static Path PencilIcon()
        {
            return new Path
            {
                Data = Geometry.Parse("M9.5,1.8 L12.2,4.5 L5,11.7 L1.8,12.7 L2.8,9.5 Z M8,3.3 L10.7,6"),
                Stroke = MutedBrush,
                StrokeThickness = 1.3,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 14,
                Height = 14,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Dấu × xóa vector nhỏ (mục hàng đợi, gỡ đính kèm, đóng
        /// hướng dẫn). stroke tùy chọn cho nút × trắng trên thumbnail ảnh.</summary>
        public static Path CloseIcon(Brush stroke = null)
        {
            return new Path
            {
                Data = Geometry.Parse("M3,3 L11,11 M11,3 L3,11"),
                Stroke = stroke ?? MutedBrush,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 14,
                Height = 14,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Mũi tên đẩy lên đầu hàng đợi vector nhỏ.</summary>
        public static Path ArrowUpIcon()
        {
            return new Path
            {
                Data = Geometry.Parse("M7,12.5 L7,2 M3,5.5 L7,1.8 L11,5.5"),
                Stroke = MutedBrush,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 14,
                Height = 14,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Nút icon nhỏ không viền (sửa/xóa/đẩy lên ở hàng đợi, sao
        /// chép ở code block): vùng bấm 24x24, nền trong suốt.</summary>
        public static Button SmallIconButton(UIElement icon, string toolTip)
        {
            var b = new Button
            {
                Content = icon,
                Template = ButtonTemplate,
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = toolTip
            };
            return b;
        }

        /// <summary>Nút chữ không viền cho header (Lịch sử / Checkpoint / Undo / Chat mới / Cài đặt).</summary>
        public static Button GhostButton(string text)
        {
            var b = Button(text);
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            b.Padding = new Thickness(7, 3, 7, 4);
            b.Margin = new Thickness(0, 0, 2, 2);
            b.FontSize = 12;
            return b;
        }

        /// <summary>Chip gợi ý prompt ở thẻ chào — tự xuống dòng khi cửa sổ hẹp.</summary>
        public static Button Chip(string text)
        {
            var label = Text(text, 12);
            label.LineHeight = 16;
            var b = Button("");
            b.Content = label;
            b.Background = AccentSoftBg;
            b.BorderBrush = FrozenA(0x55, 0x2B, 0x72, 0xE6);
            b.Padding = new Thickness(10, 4, 10, 5);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            return b;
        }

        /// <summary>Nút pill nhỏ "Chi tiết ›" / "Diff ›" ở cuối hàng hành động:
        /// nền tint accent + chữ accent + chevron vector cùng màu, hover đậm
        /// lên — thay expander chữ đen mặc định lạc tông UI (user chê 30/12/2026).
        /// Bấm xổ/thu nội dung; caller xoay chevron 90° khi đang mở.</summary>
        public static Button DetailToggle(string label, out Path chevron)
        {
            chevron = new Path
            {
                Data = Geometry.Parse("M1.5,1 L5.5,5 L1.5,9"),
                Stroke = Accent,
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 7,
                Height = 10,
                Stretch = Stretch.None,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = UiFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Accent,
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(chevron);
            var b = new Button
            {
                Content = content,
                Template = ButtonTemplate,
                Background = AccentSoftBg,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 1, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Bấm để xem/thu " + label.ToLowerInvariant()
            };
            return b;
        }

        // ---------- Ô nhập ----------

        private static readonly ControlTemplate TextBoxTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"TextBox\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"8\" SnapsToDevicePixels=\"True\">" +
            "    <ScrollViewer x:Name=\"PART_ContentHost\" Margin=\"{TemplateBinding Padding}\"" +
            "                  VerticalScrollBarVisibility=\"{TemplateBinding VerticalScrollBarVisibility}\"" +
            "                  HorizontalScrollBarVisibility=\"{TemplateBinding HorizontalScrollBarVisibility}\"" +
            "                  VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2B72E6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter TargetName=\"bd\" Property=\"Opacity\" Value=\"0.50\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        private static readonly ControlTemplate PasswordBoxTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"PasswordBox\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Border x:Name=\"bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "          BorderThickness=\"{TemplateBinding BorderThickness}\" CornerRadius=\"8\" SnapsToDevicePixels=\"True\">" +
            "    <ScrollViewer x:Name=\"PART_ContentHost\" Margin=\"{TemplateBinding Padding}\"" +
            "                  VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsKeyboardFocused\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2B72E6\"/></Trigger>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter TargetName=\"bd\" Property=\"Opacity\" Value=\"0.50\"/></Trigger>" +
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
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
                SelectionBrush = Accent
            };
            tb.Background = SurfaceAltBrush;
            Fg(tb, EnvironmentColors.ToolWindowTextBrushKey);
            tb.BorderBrush = BorderSoftBrush;
            tb.SetResourceReference(TextBoxBase.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return tb;
        }

        public static PasswordBox Password()
        {
            var pb = new PasswordBox
            {
                Template = PasswordBoxTemplate,
                FontSize = 12.5,
                FontFamily = UiFont,
                Padding = new Thickness(8, 6, 8, 6),
                BorderThickness = new Thickness(1),
                SelectionBrush = Accent
            };
            pb.Background = SurfaceAltBrush;
            Fg(pb, EnvironmentColors.ToolWindowTextBrushKey);
            pb.BorderBrush = BorderSoftBrush;
            pb.SetResourceReference(PasswordBox.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return pb;
        }

        // ComboBox theo theme VS (tránh lỗi WPF Aero nền xám sáng / chữ trắng tàng hình ở theme tối).
        private static readonly ControlTemplate ComboBoxTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"ComboBox\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Grid SnapsToDevicePixels=\"True\">" +
            "    <ToggleButton x:Name=\"toggle\" Focusable=\"False\" ClickMode=\"Press\"" +
            "                  IsChecked=\"{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}\">" +
            "      <ToggleButton.Template>" +
            "        <ControlTemplate TargetType=\"ToggleButton\">" +
            "          <Border x:Name=\"bd\" Background=\"{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}\"" +
            "                  BorderBrush=\"{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}\"" +
            "                  BorderThickness=\"1\" CornerRadius=\"9\">" +
            "            <Grid>" +
            "              <Grid.ColumnDefinitions>" +
            "                <ColumnDefinition Width=\"*\"/>" +
            "                <ColumnDefinition Width=\"22\"/>" +
            "              </Grid.ColumnDefinitions>" +
            "              <Border x:Name=\"hover\" Grid.ColumnSpan=\"2\" CornerRadius=\"8\" Background=\"#808080\" Opacity=\"0\"/>" +
            "              <Path Grid.Column=\"1\" Data=\"M 0 0 L 4 4 L 8 0 Z\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"" +
            "                    Fill=\"{Binding Foreground, RelativeSource={RelativeSource AncestorType=ComboBox}}\" Opacity=\"0.75\"/>" +
            "            </Grid>" +
            "          </Border>" +
            "          <ControlTemplate.Triggers>" +
            "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
            "              <Setter TargetName=\"hover\" Property=\"Opacity\" Value=\"0.14\"/></Trigger>" +
            "            <Trigger Property=\"IsChecked\" Value=\"True\">" +
            "              <Setter TargetName=\"bd\" Property=\"BorderBrush\" Value=\"#2B72E6\"/></Trigger>" +
            "          </ControlTemplate.Triggers>" +
            "        </ControlTemplate>" +
            "      </ToggleButton.Template>" +
            "    </ToggleButton>" +
            "    <ContentPresenter IsHitTestVisible=\"False\" Margin=\"8,3,24,4\" VerticalAlignment=\"Center\"" +
            "                      HorizontalAlignment=\"Left\"" +
            "                      Content=\"{TemplateBinding SelectionBoxItem}\"" +
            "                      ContentTemplate=\"{TemplateBinding SelectionBoxItemTemplate}\"/>" +
            "    <Popup x:Name=\"PART_Popup\" Placement=\"Bottom\" IsOpen=\"{TemplateBinding IsDropDownOpen}\"" +
            "           AllowsTransparency=\"True\" Focusable=\"False\" PopupAnimation=\"Fade\">" +
            "      <Border MinWidth=\"{TemplateBinding ActualWidth}\" MaxHeight=\"340\" Margin=\"0,2,0,0\"" +
            "              Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\"" +
            "              BorderThickness=\"1\" CornerRadius=\"10\">" +
            "        <ScrollViewer VerticalScrollBarVisibility=\"Auto\" HorizontalScrollBarVisibility=\"Disabled\">" +
            "          <ItemsPresenter KeyboardNavigation.DirectionalNavigation=\"Contained\"/>" +
            "        </ScrollViewer>" +
            "      </Border>" +
            "    </Popup>" +
            "  </Grid>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "      <Setter Property=\"Opacity\" Value=\"0.45\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        private static readonly ControlTemplate ComboBoxItemTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"ComboBoxItem\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "  <Border x:Name=\"bd\" Background=\"Transparent\" Padding=\"8,5,8,5\" CornerRadius=\"4\" Margin=\"2,1,2,1\">" +
            "    <ContentPresenter VerticalAlignment=\"Center\"/>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property=\"IsHighlighted\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"Background\" Value=\"#332B72E6\"/></Trigger>" +
            "    <Trigger Property=\"IsSelected\" Value=\"True\">" +
            "      <Setter TargetName=\"bd\" Property=\"Background\" Value=\"#262B72E6\"/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>");

        private static Style CreateComboItemStyle()
        {
            var style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, ComboBoxItemTemplate));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            return style;
        }

        private static readonly Style ComboItemStyle = CreateComboItemStyle();

        public static ComboBox Combo(string[] items, int selected, double minWidth = 84)
        {
            var cb = new ComboBox
            {
                Template = ComboBoxTemplate,
                ItemContainerStyle = ComboItemStyle,
                FontSize = 12,
                FontFamily = UiFont,
                Margin = new Thickness(0, 0, 6, 0),
                MinWidth = minWidth,
                MinHeight = 26,
                Cursor = Cursors.Hand
            };
            foreach (var i in items) cb.Items.Add(i);
            cb.SelectedIndex = selected;
            cb.Background = SurfaceAltBrush;
            Fg(cb, EnvironmentColors.ToolWindowTextBrushKey);
            cb.BorderBrush = BorderSoftBrush;
            return cb;
        }

        /// <summary>ComboBox trống để nạp item động (danh sách model tải từ gateway).</summary>
        public static ComboBox Combo(double minWidth = 84)
        {
            return Combo(new string[0], -1, minWidth);
        }

        /// <summary>ListBox theo theme VS cho danh sách model / lịch sử chat.</summary>
        public static ListBox StyledListBox()
        {
            var list = new ListBox
            {
                FontFamily = UiFont,
                FontSize = 12.5,
                BorderThickness = new Thickness(0),
                Background = SurfaceAltBrush,
                Padding = new Thickness(4)
            };
            Fg(list, EnvironmentColors.ToolWindowTextBrushKey);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            return list;
        }

        public static CheckBox Check(string label, bool value)
        {
            var text = Text(label, 12.5);
            text.LineHeight = 17;
            var cb = new CheckBox
            {
                Content = text,
                IsChecked = value,
                Margin = new Thickness(0, 10, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand
            };
            Fg(cb, EnvironmentColors.ToolWindowTextBrushKey);
            return cb;
        }

        // ---------- Thẻ ----------

        /// <summary>Thẻ section/composer/dialog: bo góc 12, nền nổi nhẹ + viền
        /// mảnh mờ theo theme VS. KHÔNG dùng cho tin nhắn chat (xem
        /// MessageCard trong suốt) — hộp sáng quanh từng tin nhắn gây rối mắt.
        /// Không dùng DropShadowEffect để giữ chữ ClearType sắc nét và cuộn mượt.</summary>
        public static Border Card()
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 11, 14, 12),
                Margin = new Thickness(12, 5, 12, 5),
                SnapsToDevicePixels = true,
                Background = SurfaceBrush,
                BorderBrush = BorderFaintBrush
            };
            return border;
        }

        /// <summary>Thẻ tin nhắn chat TRONG SUỐT: hòa hẳn vào nền tool window
        /// (đúng màu nền ở mọi theme tối/sáng/blue nên tương phản chữ giữ
        /// nguyên), không viền, không hộp sáng. Vai trò phân biệt bằng
        /// RoleHeader (avatar + nhãn màu) và khoảng cách giữa các lượt;
        /// code block/diff bên trong vẫn có nền code nhẹ riêng để tách.</summary>
        public static Border MessageCard()
        {
            return new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 4, 2, 4),
                Margin = new Thickness(12, 5, 12, 5),
                SnapsToDevicePixels = true,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent
            };
        }

        /// <summary>Dòng thông báo/lỗi trong chat: nền trong suốt như
        /// MessageCard, chỉ còn thanh màu dọc mảnh 2px bên trái + chấm/nhãn
        /// màu trong nội dung để nhận diện — không hộp sáng, không viền.</summary>
        public static Border AccentCard(Brush bar)
        {
            var outer = MessageCard();
            outer.Padding = new Thickness(0);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var strip = new Border
            {
                Background = bar,
                CornerRadius = new CornerRadius(1),
                Opacity = 0.75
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
            var host = new Border { Padding = new Thickness(9, 3, 2, 3), Child = content };
            Grid.SetColumn(host, 1);
            grid.Children.Add(host);
        }

        // ---------- Tiện ích chung ----------

        /// <summary>Đếm số dòng +thêm / -bớt trong unified diff.</summary>
        public static void CountDiffStats(string diff, out int added, out int removed)
        {
            added = 0;
            removed = 0;
            if (string.IsNullOrEmpty(diff)) return;
            foreach (var line in diff.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("+") && !line.StartsWith("+++")) added++;
                else if (line.StartsWith("-") && !line.StartsWith("---")) removed++;
            }
        }

        /// <summary>Dựng inline diff màu (+ xanh, - đỏ, @@ accent) dùng chung cho hộp duyệt và thẻ tool.
        /// Nhận InlineCollection để dùng được cả trong Paragraph của
        /// SelectableText (chọn/copy từng dòng diff) lẫn TextBlock.</summary>
        public static void RenderDiffLines(InlineCollection inlines, string diff, bool showLineNumbers)
        {
            inlines.Clear();
            string[] lines = (diff ?? "").Replace("\r\n", "\n").Split('\n');
            int pad = Math.Max(4, lines.Length.ToString().Length);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (showLineNumbers)
                {
                    inlines.Add(new Run((i + 1).ToString().PadLeft(pad) + "  ")
                    {
                        Foreground = GutterFg
                    });
                }
                var run = new Run(line.Length == 0 ? " " : line);
                if (line.StartsWith("+") && !line.StartsWith("+++"))
                {
                    run.Foreground = Success;
                    run.Background = DiffAddBg;
                }
                else if (line.StartsWith("-") && !line.StartsWith("---"))
                {
                    run.Foreground = Danger;
                    run.Background = DiffDelBg;
                }
                else if (line.StartsWith("@@"))
                {
                    run.Foreground = Accent;
                    run.FontWeight = FontWeights.SemiBold;
                }
                inlines.Add(run);
                if (i < lines.Length - 1) inlines.Add(new LineBreak());
            }
        }

        /// <summary>Chép text vào clipboard, thử lại vài lần khi clipboard
        /// đang bị tiến trình khác giữ (Windows hay khóa chớp nhoáng —
        /// chép một phát rồi nuốt exception là user bấm copy mà không có
        /// gì xảy ra, tưởng nút hỏng). Trả false khi vẫn không chép được
        /// để caller báo rõ thay vì im lặng. Phải gọi trên UI thread
        /// (STA) — mọi nút/menu copy đều ở UI thread.</summary>
        public static bool TryCopyText(string text)
        {
            if (text == null) return false;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (text.Length == 0) Clipboard.Clear();
                    else Clipboard.SetText(text);
                    return true;
                }
                catch
                {
                    if (attempt < 4) System.Threading.Thread.Sleep(40);
                }
            }
            return false;
        }

        /// <summary>Menu chuột phải Sao chép cho thẻ tin nhắn/lỗi/diff.</summary>
        public static ContextMenu CopyMenu(Func<string> getText)
        {
            var menu = new ContextMenu();
            var item = new MenuItem { Header = "Sao chép", Icon = CopyIcon() };
            item.Click += (s, e) =>
            {
                try
                {
                    string text = getText != null ? getText() : null;
                    if (!string.IsNullOrEmpty(text)) TryCopyText(text);
                }
                catch { /* clipboard Windows đôi khi bị tiến trình khác khóa */ }
            };
            menu.Items.Add(item);
            return menu;
        }

        /// <summary>Menu chuột phải trên chữ chọn được: "Sao chép đoạn chọn"
        /// (chỉ bật khi đang bôi đen một đoạn, Ctrl+C cũng copy đoạn đó) +
        /// "Sao chép toàn bộ" khi caller đưa hàm lấy toàn văn. Không đưa
        /// toàn văn thì chỉ có mục đoạn chọn.</summary>
        public static ContextMenu SelectionCopyMenu(RichTextBox box, Func<string> getWholeText,
            string wholeLabel = "Sao chép toàn bộ")
        {
            var menu = new ContextMenu();
            var copySelection = new MenuItem { Header = "Sao chép đoạn chọn", Icon = CopyIcon() };
            copySelection.Click += (s, e) =>
            {
                try
                {
                    if (box.Selection != null && !box.Selection.IsEmpty)
                    {
                        // Selection.Text kèm \r\n ở cuối đoạn văn — cắt đuôi
                        // xuống dòng thừa, giữ nguyên nội dung đoạn chọn.
                        string text = box.Selection.Text.TrimEnd('\r', '\n');
                        if (text.Length > 0) TryCopyText(text);
                    }
                }
                catch { /* clipboard Windows đôi khi bị tiến trình khác khóa */ }
            };
            menu.Items.Add(copySelection);
            if (getWholeText != null)
            {
                var copyWhole = new MenuItem { Header = wholeLabel, Icon = CopyIcon() };
                copyWhole.Click += (s, e) =>
                {
                    try
                    {
                        string text = getWholeText();
                        if (!string.IsNullOrEmpty(text)) TryCopyText(text);
                    }
                    catch { /* clipboard Windows đôi khi bị tiến trình khác khóa */ }
                };
                menu.Items.Add(copyWhole);
            }
            menu.Opened += (s, e) =>
                copySelection.IsEnabled = box.Selection != null && !box.Selection.IsEmpty;
            return menu;
        }

        /// <summary>Chuyển mọi cuộn chuột trên chữ chọn được (không cuộn
        /// riêng) ra ScrollViewer cha — RichTextBox có ScrollViewer trong
        /// ruột, không chuyển là lăn chuột trên câu trả lời không cuộn chat.</summary>
        public static void ForwardMouseWheel(FrameworkElement el, UIElement parent)
        {
            if (el == null || parent == null) return;
            el.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = el
                });
            };
        }

        /// <summary>Như ForwardMouseWheelToParent nhưng cho RichTextBox có
        /// cuộn riêng (code block/diff dài): cuộn trong hộp trước, chạm biên
        /// mới chuyển ra khung chat.</summary>
        public static void ForwardMouseWheelAtBoundary(RichTextBox inner, UIElement parent)
        {
            if (inner == null || parent == null) return;
            inner.PreviewMouseWheel += (s, e) =>
            {
                double scrollable = Math.Max(0, inner.ExtentHeight - inner.ViewportHeight);
                bool atTop = inner.VerticalOffset <= 0;
                bool atBottom = inner.VerticalOffset >= scrollable;
                if (scrollable <= 0 || (e.Delta > 0 && atTop) || (e.Delta < 0 && atBottom))
                {
                    e.Handled = true;
                    parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    {
                        RoutedEvent = UIElement.MouseWheelEvent,
                        Source = inner
                    });
                }
            };
        }

        /// <summary>Chuyển cuộn chuột từ ScrollViewer con ra ScrollViewer cha khi chạm biên (tránh khóa cuộn).</summary>
        public static void ForwardMouseWheelToParent(ScrollViewer inner, UIElement parent)
        {
            if (inner == null || parent == null) return;
            inner.PreviewMouseWheel += (s, e) =>
            {
                bool atTop = inner.VerticalOffset <= 0;
                bool atBottom = inner.VerticalOffset >= inner.ScrollableHeight;
                if (inner.ScrollableHeight <= 0 || (e.Delta > 0 && atTop) || (e.Delta < 0 && atBottom))
                {
                    e.Handled = true;
                    var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    {
                        RoutedEvent = UIElement.MouseWheelEvent,
                        Source = inner
                    };
                    parent.RaiseEvent(forwarded);
                }
            };
        }
    }
}
