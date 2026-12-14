using System.Windows.Markup;
using static TideBar.Art;

namespace TideBar;

internal sealed record Entry(string Name, Action? Action = null, string Icon = "", string Hint = "", bool Checked = false, bool Emphasis = false, ImageSource? Bitmap = null)
{
    public static Entry Line => new("-");
}
internal static class Menus
{
    static Window? current;
    static UIElement? anchorElement;
    static WeakReference<UIElement>? lastDismissed;
    static long dismissedAt;
    internal static bool Open => current != null;
    internal static void Close()
    {
        var menu = current;
        current = null;
        anchorElement = null;
        menu?.Close();
    }

    // The strips are deliberately non-activating. An ordinary ContextMenu on
    // them cannot rely on foreground mouse capture to observe outside clicks.
    internal static bool DismissFromStrip(UIElement anchor, MouseButton button)
    {
        // WM_ACTIVATE can precede the mouse-down on the same icon. In that
        // case the popup just closed itself and the right-up must not reopen it.
        bool justClosed = Uptime.ElapsedMilliseconds - dismissedAt < 250 &&
            lastDismissed != null && lastDismissed.TryGetTarget(out var last) && last == anchor;
        bool toggle = button == MouseButton.Right && (anchorElement == anchor || justClosed);
        lastDismissed = null;
        Close();
        return toggle;
    }
    internal static readonly ControlTemplate RowTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Name="plate" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}" BorderThickness="1">
            <ContentPresenter VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="plate" Property="Background" Value="#2247FFDB"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="plate" Property="BorderBrush" Value="#9077E2D0"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="plate" Property="Background" Value="#4247FFDB"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static (Window Window, Border Surface) CreatePanel(string title, FrameworkElement content, bool settings)
    {
        var list = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var surface = new Border
        {
            Background = Paint(settings ? "#FF102725" : "#FC102725"),
            CornerRadius = new(settings ? 16 : 15),
            BorderBrush = Paint("#365C877F"),
            BorderThickness = new(settings ? 1 : .65),
            Padding = new(settings ? 0 : 5),
            Child = list,
            MinWidth = 225,
            MaxWidth = 400
        };
        var menu = new Window
        {
            Title = title,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = FloatingWindow.Inspect,
            Topmost = true,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Content = surface,
            FontFamily = UI,
            ShowActivated = true
        };
        return (menu, surface);
    }
    public static void Show(UIElement anchor, IEnumerable<Entry> entries)
    {
        Close();
        if (PresentationSource.FromVisual(anchor) == null) return;
        lastDismissed = null;
        var stack = new StackPanel();
        var (menu, surface) = CreatePanel("TideBar · 菜单", stack, false);
        var rows = new List<Button>();
        foreach (var item in entries)
        {
            if (item.Name == "-")
            {
                stack.Children.Add(new Border { Height = 1, Margin = new(4, 4, 4, 4), Background = Paint("#20BDFFF0") });
                continue;
            }
            var line = new DockPanel { LastChildFill = true };
            FrameworkElement icon = item.Bitmap != null ? Image(item.Bitmap, 17) :
                Text(item.Checked ? "\uE73E" : item.Icon, 14, item.Checked || item.Emphasis ? Mint : Frost, true);
            var holder = new Grid { Width = 20, Height = 20, Margin = new(0, 0, 9, 0) };
            holder.Children.Add(icon); line.Children.Add(holder);
            if (item.Hint.Length > 0)
            {
                var hint = Text(item.Hint, 11, Paint("#A3CFCDC8"));
                hint.Margin = new(16, 0, 0, 0); DockPanel.SetDock(hint, Dock.Right); line.Children.Add(hint);
            }
            var title = Text(item.Name, item.Action == null ? 12 : 13, item.Emphasis ? Mint : item.Action == null ? Frost : White);
            title.TextTrimming = TextTrimming.CharacterEllipsis; title.MaxWidth = 300;
            title.HorizontalAlignment = HorizontalAlignment.Left;
            if (item.Emphasis) title.FontWeight = FontWeights.SemiBold;
            line.Children.Add(title);
            var row = new Button { Content = line, Template = RowTemplate, Background = Brushes.Transparent, MinHeight = 32, Padding = new(9, 5, 9, 5), IsEnabled = item.Action != null, FocusVisualStyle = null };
            System.Windows.Automation.AutomationProperties.SetName(row, item.Name);
            if (item.Action != null)
            {
                rows.Add(row);
                row.Click += (_, _) =>
                {
                    if (current != menu) return;
                    Close();
                    anchor.Dispatcher.InvokeAsync(item.Action, DispatcherPriority.Input);
                };
            }
            stack.Children.Add(row);
        }
        Present(anchor, menu, surface, rows);
    }
    internal static void Settings(UIElement anchor, FrameworkElement content)
    {
        Close();
        if (PresentationSource.FromVisual(anchor) == null) return;
        lastDismissed = null;
        var (menu, surface) = CreatePanel("TideBar 设置", content, true);
        // Rebuilding the icon row can detach the original tile while the user
        // changes the size. Follow the persistent strip for the panel lifetime.
        var strip = Window.GetWindow(anchor)?.Content as Strip;
        Present(strip ?? anchor, menu, surface, null);
        if (current == menu) anchorElement = anchor;
    }
    static void Present(UIElement anchor, Window menu, Border surface, List<Button>? rows)
    {
        var at = anchor.PointToScreen(new Point(anchor.RenderSize.Width / 2, 0));
        var screen = Forms.Screen.FromPoint(new Drawing.Point((int)at.X, (int)at.Y)).Bounds;
        double scale = VisualTreeHelper.GetDpi(anchor).DpiScaleX;
        var max = new Size(Math.Min(400, screen.Width / scale - 16), Math.Max(40, Math.Min(532, (at.Y - screen.Top) / scale - 15)));
        surface.Measure(max);
        menu.Width = Math.Ceiling(Math.Min(max.Width, surface.DesiredSize.Width));
        menu.Height = Math.Ceiling(Math.Min(max.Height, surface.DesiredSize.Height));
        menu.Left = Math.Max(screen.Left / scale + 8, Math.Min(at.X / scale - menu.Width / 2, screen.Right / scale - 8 - menu.Width));
        menu.Top = Math.Max(screen.Top / scale + 8, at.Y / scale - menu.Height - 7);
        var hwnd = new WindowInteropHelper(menu).EnsureHandle();
        if (!FloatingWindow.Inspect) SetStyle(hwnd, -20, Style(hwnd, -20) | 0x80);
        var previous = GetForegroundWindow();
        void Dismiss()
        {
            if (current == menu) Close();
        }
        void OutsideClick()
        {
            if (current != menu) return;
            lastDismissed = new(anchorElement ?? anchor);
            dismissedAt = Uptime.ElapsedMilliseconds;
            Dismiss();
        }
        var dismissal = new MenuDismissal(hwnd, OutsideClick);
        menu.Deactivated += (_, _) => OutsideClick();
        menu.Closing += (_, _) => dismissal.Dispose();
        menu.Closed += (_, _) =>
        {
            anchor.IsVisibleChanged -= AnchorVisibilityChanged;
            if (current == menu) { current = null; anchorElement = null; }
        };
        void AnchorVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!anchor.IsVisible) Dismiss();
        }
        anchor.IsVisibleChanged += AnchorVisibilityChanged;
        menu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Dismiss();
                if (IsWindow(previous) && !IsIconic(previous)) SetForegroundWindow(previous);
            }
            else if ((e.Key == Key.Up || e.Key == Key.Down) && rows != null && rows.Count > 0)
            {
                int index = rows.FindIndex(r => r.IsKeyboardFocused);
                int next = e.Key == Key.Down ? (index + 1) % rows.Count : (index <= 0 ? rows.Count : index) - 1;
                rows[next].Focus();
                rows[next].BringIntoView();
                e.Handled = true;
            }
        };
        current = menu;
        anchorElement = anchor;
        menu.Show();
        if (current == menu && !menu.IsActive) menu.Activate();
    }
}
