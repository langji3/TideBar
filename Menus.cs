using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using static TideBar.Art;

namespace TideBar;

internal sealed record Entry(string Name, Action? Action = null, string Icon = "", string Hint = "", bool Checked = false, bool Emphasis = false, ImageSource? Bitmap = null)
{
    public static Entry Line => new("-");
}
internal static class Menus
{
    static ContextMenu? current;
    internal static bool Open => current?.IsOpen == true;
    internal static void Close() { if (current != null) current.IsOpen = false; }
    static readonly ControlTemplate MenuTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="ContextMenu" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Background="#FC102725" CornerRadius="15" BorderBrush="#365C877F" BorderThickness="0.65" Padding="5">
            <ScrollViewer CanContentScroll="False" VerticalScrollBarVisibility="Auto" MaxHeight="520">
              <ItemsPresenter/>
            </ScrollViewer>
          </Border>
        </ControlTemplate>
        """);
    static readonly ControlTemplate RowTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="MenuItem" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Name="plate" Background="Transparent" CornerRadius="9" Padding="{TemplateBinding Padding}">
            <ContentPresenter ContentSource="Header" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="plate" Property="Background" Value="#2247FFDB"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    public static void Show(UIElement anchor, IEnumerable<Entry> entries)
    {
        Close();
        var menu = new ContextMenu
        {
            Placement = PlacementMode.Top,
            PlacementTarget = anchor,
            VerticalOffset = -7,
            Template = MenuTemplate,
            MinWidth = 225,
            MaxWidth = 400,
            HasDropShadow = false,
            StaysOpen = false,
            FontFamily = UI
        };
        current = menu;
        foreach (var item in entries)
        {
            if (item.Name == "-")
            {
                menu.Items.Add(new MenuItem
                {
                    Template = RowTemplate,
                    Height = 10,
                    IsEnabled = false,
                    IsHitTestVisible = false,
                    Padding = new(0),
                    Header = new Border { Height = 1, Background = Paint("#20BDFFF0") }
                });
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
            var row = new MenuItem { Header = line, Template = RowTemplate, MinHeight = 32, Padding = new(10, 6, 10, 6), IsEnabled = item.Action != null };
            System.Windows.Automation.AutomationProperties.SetName(row, item.Name);
            if (item.Action != null) row.Click += (_, _) => { menu.IsOpen = false; anchor.Dispatcher.InvokeAsync(item.Action, DispatcherPriority.Background); };
            menu.Items.Add(row);
        }
        menu.Closed += (_, _) => { if (current == menu) current = null; };
        menu.IsOpen = true;
    }
}
