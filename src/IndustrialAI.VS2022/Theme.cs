using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace IndustrialAI.VS2022
{
    /// <summary>UI theo theme Visual Studio (sáng/tối/blue tự đổi theo VS),
    /// dùng EnvironmentColors dynamic resource, không hardcode nền/chữ.</summary>
    internal static class Theme
    {
        public static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x2F, 0x7C, 0xF6));
        public static readonly Brush AccentDark = new SolidColorBrush(Color.FromRgb(0x1F, 0x5F, 0xC4));
        public static readonly Brush Success = new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43));
        public static readonly Brush Danger = new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38));
        public static readonly Brush Warning = new SolidColorBrush(Color.FromRgb(0xB0, 0x7D, 0x10));

        public static void Bg(FrameworkElement el, object key) { el.SetResourceReference(Control.BackgroundProperty, key); }
        public static void Fg(FrameworkElement el, object key) { el.SetResourceReference(Control.ForegroundProperty, key); }
        public static void BorderBrush(FrameworkElement el, object key) { el.SetResourceReference(Control.BorderBrushProperty, key); }

        public static void ToolWindow(FrameworkElement el)
        {
            Bg(el, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(el, EnvironmentColors.ToolWindowTextBrushKey);
        }

        public static TextBlock Text(string text, double size = 12.5, bool bold = false, bool muted = false)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Segoe UI")
            };
            Fg(tb, muted ? EnvironmentColors.ToolWindowTextBrushKey : EnvironmentColors.ToolWindowTextBrushKey);
            if (muted) tb.Opacity = 0.72;
            return tb;
        }

        public static Button Button(string text, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(10, 4, 10, 5),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 12.5,
                FontFamily = new FontFamily("Segoe UI"),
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

        public static TextBox Input(bool multiline = false)
        {
            var tb = new TextBox
            {
                FontSize = 12.5,
                FontFamily = new FontFamily("Segoe UI"),
                Padding = new Thickness(7, 5, 7, 5),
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

        public static ComboBox Combo(string[] items, int selected)
        {
            var cb = new ComboBox
            {
                FontSize = 12,
                FontFamily = new FontFamily("Segoe UI"),
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 6, 0),
                MinWidth = 92
            };
            foreach (var i in items) cb.Items.Add(i);
            cb.SelectedIndex = selected;
            Bg(cb, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Fg(cb, EnvironmentColors.ToolWindowTextBrushKey);
            BorderBrush(cb, EnvironmentColors.ToolWindowBorderBrushKey);
            return cb;
        }

        public static Border Card()
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(8, 4, 8, 4)
            };
            Bg(border, EnvironmentColors.ToolWindowBackgroundBrushKey);
            BorderBrush(border, EnvironmentColors.ToolWindowBorderBrushKey);
            return border;
        }
    }
}
