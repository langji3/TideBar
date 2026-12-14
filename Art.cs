using System.Windows.Shapes;
using System.Windows.Media.Animation;
using Rectangle = System.Windows.Shapes.Rectangle;
using ShapePath = System.Windows.Shapes.Path;

namespace TideBar;

internal static class Art
{
    public static readonly FontFamily UI = new("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
    public static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly Dictionary<string, Brush> Palette = new();
    public static readonly Brush White = Paint("#FFF4FBFA"), Mint = Paint("#FF6CE8C9"), Frost = Paint("#CCDEF6F3");
    public static bool Motion = true;
    public static Brush Paint(string color)
    {
        if (Palette.TryGetValue(color, out var existing)) return existing;
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        Palette.Add(color, brush);
        return brush;
    }
    public static LinearGradientBrush Gradient(string a, string b, double angle = 90)
    {
        var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), angle);
        brush.Freeze(); return brush;
    }
    public static TextBlock Text(string label, double size = 12, Brush? color = null, bool symbol = false)
    {
        var t = new TextBlock
        {
            Text = label,
            FontFamily = symbol ? Symbols : UI,
            FontSize = size,
            Foreground = color ?? White,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        TextOptions.SetTextFormattingMode(t, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(t, TextRenderingMode.Grayscale);
        return t;
    }
    public static TextBlock Glyph(string text, double size = 16) => Text(text, size, null, true);
    public static FrameworkElement Image(ImageSource src, double size)
    {
        var i = new Image
        {
            Source = src,
            Height = size,
            Width = size,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }
    public static FrameworkElement Start(double size)
    {
        var panel = new Grid { Width = size, Height = size };
        for (int i = 0; i < 4; i++)
        {
            var rect = new Rectangle
            {
                Width = (size - 1.35) / 2,
                Height = (size - 1.35) / 2,
                RadiusX = .8,
                RadiusY = .8,
                HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Fill = Gradient(i == 0 ? "#99ECFF" : i == 1 ? "#51D4FF" : i == 2 ? "#41C0FF" : "#149DFB", i == 0 ? "#50CFFF" : i == 1 ? "#1FA8FF" : i == 2 ? "#0BA7FF" : "#0770EE", 55)
            };
            panel.Children.Add(rect);
        }
        return panel;
    }
    public static FrameworkElement TaskView(double size)
    {
        var grid = new Grid { Width = size, Height = size };
        grid.Children.Add(new Rectangle { Width = size * .7, Height = size * .65, RadiusX = 1.5, RadiusY = 1.5, Fill = Gradient("#8A9A9B", "#617071"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 3, 0, 0) });
        grid.Children.Add(new Rectangle { Width = size * .73, Height = size * .65, RadiusX = 1.5, RadiusY = 1.5, Fill = Gradient("#FFFFFF", "#C1C9C9"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 3) });
        return grid;
    }
    static ShapePath Draw(string data, Brush brush) => new() { Data = Geometry.Parse(data), Fill = brush };
    public static FrameworkElement Weather(string temp, string kind)
    {
        var g = new Grid { Height = 36, Width = 42 };
        var sky = new Canvas { Width = 24, Height = 24, Margin = new(-3, 4, 0, 0) };
        bool rain = kind.Contains('雨') || kind.Contains("rain", StringComparison.OrdinalIgnoreCase);
        bool clear = kind.Contains('晴') || kind.Contains("sunny", StringComparison.OrdinalIgnoreCase);
        if (!rain)
        {
            var sun = new Ellipse { Width = clear ? 17 : 12, Height = clear ? 17 : 12, Fill = Gradient("#FFF7AC", "#FFAF32") };
            Canvas.SetLeft(sun, 3); Canvas.SetTop(sun, clear ? 3 : 1); sky.Children.Add(sun);
        }
        if (!clear)
        {
            sky.Children.Add(Draw("M5,17 C-1,17 -1,9 4.8,8.2 C6,1 16,1 18,8 C25,8 25,17 19,17 Z", Gradient("#F2FAFF", "#67A4EF")));
            if (rain)
            {
                sky.Children.Add(Draw("M7,14 Q7.8,13 8.6,14 L10.5,17 Q10.9,18.6 9.3,18.8 Q8.4,18.7 7,16 Z M13,13 Q14,12 15,13.7 L18,19 Q18,21 16,20.7 L12.9,15Z M10,19 Q11,18 12,19.2 L13.4,22 Q13,24 11.7,23 L10,21Z", Gradient("#45D9FF", "#236AFC")));
            }
        }
        g.Children.Add(sky);
        if (temp.Length > 0)
        {
            var number = Text(temp, 10); number.FontWeight = FontWeights.Medium;
            g.Children.Add(new Border { Child = number, CornerRadius = new(9), Background = Paint("#EB233032"), Padding = new(4, .5, 4, 1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top });
        }
        return g;
    }
    public static FrameworkElement UpdateIcon()
    {
        var g = new Grid { Width = 20, Height = 20 };
        g.Children.Add(Glyph("\uE895", 16));
        g.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = Paint("#FFB443"), Stroke = Paint("#143532"), StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
        return g;
    }
    public static FrameworkElement Battery(int percent, bool charging, bool compact)
    {
        var box = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { Width = 21, Height = 13 };
        grid.Children.Add(new Border { BorderBrush = White, BorderThickness = new(1), CornerRadius = new(2.8), Height = 10, Width = 18, HorizontalAlignment = HorizontalAlignment.Left });
        grid.Children.Add(new Border { Width = 1.6, Height = 4.5, Background = White, CornerRadius = new(1), HorizontalAlignment = HorizontalAlignment.Right });
        grid.Children.Add(new Border { Height = 6, Width = ClampValue(percent, 0, 100) * .14, Margin = new(2, 0, 0, 0), CornerRadius = new(1.25), Background = charging ? Paint("#98EBB4") : percent < 20 ? Paint("#FFB690") : White, HorizontalAlignment = HorizontalAlignment.Left });
        if (charging) grid.Children.Add(Draw("M9,0 L4,7 L8,7 L7,13 L13,5 L9,5 Z", Paint("#12604F")));
        box.Children.Add(grid);
        if (!compact && percent >= 0) { var t = Text(" " + percent + "%", 12); box.Children.Add(t); }
        return box;
    }

    // Keep the sampled, interpolated value when reversing a partially complete transition.
    public static void Tween(DependencyObject target, DependencyProperty dp, double value, int ms, bool spring = false)
    {
        var from = (double)target.GetValue(dp);
        if (Math.Abs(from - value) < 0.001) ms = 0;
        var a = target as IAnimatable;
        if (a == null) return;
        a.BeginAnimation(dp, null);
        target.SetValue(dp, value);
        if (!Motion || ms <= 0 || !SystemParameters.ClientAreaAnimation) return;
        IEasingFunction easing = spring ? new BackEase { Amplitude = .26, EasingMode = EasingMode.EaseOut } :
            new CubicEase { EasingMode = EasingMode.EaseOut };
        var transition = new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing, FillBehavior = FillBehavior.Stop };
        a.BeginAnimation(dp, transition, HandoffBehavior.SnapshotAndReplace);
    }
}
