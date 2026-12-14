using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using static TideBar.Art;

namespace TideBar;

internal sealed record Cell(string Id, int Width, string Tooltip, Func<FrameworkElement> Visual,
    Action Primary, Action? Secondary = null, Action? Middle = null, Action<int>? Wheel = null, bool Movable = false);

internal sealed class Tile : Grid
{
    readonly Grid contents = new();
    readonly TranslateTransform lift = new();
    readonly TranslateTransform settle = new();
    readonly ScaleTransform scale = new();
    readonly Border marker = new()
    {
        Background = Paint("#99D9E2E1"),
        Width = 4,
        Height = 2.6,
        CornerRadius = new(1.3),
        VerticalAlignment = VerticalAlignment.Bottom,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new(0, 0, 0, 3.5),
        Opacity = 0,
        IsHitTestVisible = false
    };
    readonly Border bubble = new() { CornerRadius = new(7), Background = Paint("#FB102624"), BorderThickness = new(.5), BorderBrush = Paint("#345CB8A3"), Padding = new(9, 4, 9, 5) };
    readonly TextBlock caption = Text("", 12);
    readonly ToolTip tip;
    public Cell Model { get; private set; }
    readonly Strip owner;
    string state = "";
    Point? down;
    bool dragged;
    bool suppressRightUp;
    public Tile(Strip strip, Cell model)
    {
        owner = strip;
        Model = model;
        FitHeight(strip.Height);
        Background = Brushes.Transparent;
        contents.IsHitTestVisible = false;
        contents.RenderTransformOrigin = new(.5, .5);
        contents.RenderTransform = new TransformGroup { Children = { scale, lift, settle } };
        Children.Add(contents); Children.Add(marker);
        caption.TextTrimming = TextTrimming.CharacterEllipsis; caption.MaxWidth = 320;
        bubble.Child = caption;
        tip = new ToolTip
        {
            Background = Brushes.Transparent,
            BorderThickness = new(0),
            Padding = new(0),
            Placement = PlacementMode.Top,
            VerticalOffset = -6,
            HasDropShadow = false,
            Content = bubble
        };
        ToolTipService.SetInitialShowDelay(this, 480); ToolTipService.SetBetweenShowDelay(this, 80);
        ToolTipService.SetShowDuration(this, 5000); ToolTip = tip;
        Bind(model, true);
        MouseEnter += (_, _) => { if (down == null) owner.Hover(this); };
        MouseLeave += (_, _) => { if (down == null) Rest(); };
        PreviewMouseDown += (_, e) =>
        {
            tip.IsOpen = false;
            suppressRightUp = Menus.DismissFromStrip(this, e.ChangedButton);
        };
        ToolTipOpening += (_, e) => { if (Menus.Open) e.Handled = true; };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left) return;
            tip.IsOpen = false; down = e.GetPosition(owner.Row); dragged = false; CaptureMouse();
            Zoom(.90, 78); Tween(lift, TranslateTransform.YProperty, 0, 72); e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (down == null || e.LeftButton != MouseButtonState.Pressed || !Model.Movable) return;
            var here = e.GetPosition(owner.Row);
            if (!dragged && Math.Abs(here.X - down.Value.X) < 6) return;
            dragged = true; Tween(lift, TranslateTransform.YProperty, -3, 82); Zoom(1.05, 90);
            owner.DragHint(here.X);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (down == null) return;
            var pos = e.GetPosition(this);
            var end = e.GetPosition(owner.Row);
            bool move = dragged; down = null; dragged = false; ReleaseMouseCapture();
            owner.DragHint(null);
            if (IsMouseOver) Rise(); else Rest();
            e.Handled = true;
            if (move) owner.Dropped(Model.Id, end.X);
            else if (pos.X >= 0 && pos.X <= Width && pos.Y >= 0 && pos.Y <= Height)
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && Model.Movable) Model.Middle?.Invoke();
                else Model.Primary();
            }
        };
        LostMouseCapture += (_, _) => { if (down != null) { down = null; dragged = false; owner.DragHint(null); Rest(); } };
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!suppressRightUp) (Model.Secondary ?? owner.Options)();
            suppressRightUp = false;
        };
        MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { tip.IsOpen = false; Model.Middle?.Invoke(); e.Handled = true; } };
        MouseWheel += (_, e) => { if (Model.Wheel != null) { Model.Wheel(e.Delta); e.Handled = true; } };
    }
    public void FitHeight(double height)
    {
        Height = height;
        marker.Margin = new(0, 0, 0, height < BottomBand.Normal ? 1.5 : 3.5);
    }
    public void Bind(Cell model, bool refresh)
    {
        Model = model; Width = model.Width;
        if (Height != owner.Height) FitHeight(owner.Height);
        UpdateTooltip(model.Tooltip);
        if (refresh) SetVisual(model.Visual());
    }
    public void UpdateTooltip(string text)
    {
        if (caption.Text == text) return;
        caption.Text = text;
        AutomationProperties.SetName(this, text);
    }
    public void SetVisual(FrameworkElement element)
    {
        contents.Children.Clear(); contents.Children.Add(element);
    }
    public void Settle(double offset, bool entering)
    {
        if (!Motion || !SystemParameters.ClientAreaAnimation || IsMouseOver) return;
        if (entering)
        {
            contents.Opacity = 0;
            Tween(contents, OpacityProperty, 1, 155);
            lift.Y = 2.5; Tween(lift, TranslateTransform.YProperty, 0, 195);
        }
        else if (Math.Abs(offset) > .1 && Math.Abs(offset) < 170)
        {
            settle.BeginAnimation(TranslateTransform.XProperty, null);
            settle.X = offset;
            Tween(settle, TranslateTransform.XProperty, 0, 180);
        }
    }
    public void Mark(bool running, bool active, bool attention, bool multiple)
    {
        var value = active ? "active" : attention ? "notify" : !running ? "off" : multiple ? "many" : "on";
        if (state == value) return;
        state = value;
        marker.Background = active ? Mint : attention ? Paint("#FFCC78") : Paint("#9ED5E1DF");
        Tween(marker, WidthProperty, active ? 13 : attention ? 9 : multiple ? 7 : 4, 195, true);
        Tween(marker, OpacityProperty, running ? 1 : 0, 145);
        if (attention && Motion && SystemParameters.ClientAreaAnimation)
        {
            var pulse = new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(520)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop };
            marker.BeginAnimation(OpacityProperty, pulse);
        }
    }
    void Zoom(double v, int ms) { Tween(scale, ScaleTransform.ScaleXProperty, v, ms, true); Tween(scale, ScaleTransform.ScaleYProperty, v, ms, true); }
    internal void Rise()
    {
        if (down != null) return;
        Tween(lift, TranslateTransform.YProperty, owner.IsTray ? -.45 : -1.25, 180, true); Zoom(owner.IsTray ? 1.015 : 1.055, 170);
    }
    void Rest() { Tween(lift, TranslateTransform.YProperty, 0, 155); Zoom(1, 162); }
}

internal sealed class Strip : Grid
{
    internal const double Radius = 18;
    readonly Border plate = new() { CornerRadius = new(Radius), BorderBrush = Gradient("#20D4FFF1", "#09142F29"), BorderThickness = new(.5), IsHitTestVisible = false };
    readonly Border selection, hover;
    readonly Border dragHint = new() { Height = 23, Width = 2, Background = Mint, CornerRadius = new(1), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Hidden, IsHitTestVisible = false };
    readonly int inset;
    public readonly StackPanel Row = new() { Orientation = Orientation.Horizontal, Height = 48, HorizontalAlignment = HorizontalAlignment.Left };
    public bool IsTray { get; }
    public Action Options = () => { };
    public Action<string, string> Move = (_, _) => { };
    public int Length => (int)Width;
    public IEnumerable<Tile> Tiles => Row.Children.OfType<Tile>();
    public Strip(bool tray)
    {
        IsTray = tray; inset = tray ? 7 : 6; Height = 48; Width = 48; UseLayoutRounding = false;
        Background = Brushes.Transparent;
        selection = Glow(Gradient("#2420F2CA", "#1B72DAC9"), Paint("#3489FFDF"));
        hover = Glow(Gradient("#22FFFFFF", "#18DEFFFF"), Paint("#19FFFFFF"));
        Row.Margin = new(inset, 0, 0, 0);
        Children.Add(plate); Children.Add(selection); Children.Add(hover); Children.Add(Row); Children.Add(dragHint);
        MouseLeave += (_, _) => Tween(hover, OpacityProperty, 0, 135);
        MouseDown += (_, _) => Menus.Close();
        MouseRightButtonUp += (_, e) => { if (!e.Handled) Options(); };
        Surface(false);
    }
    public void FitHeight(int height)
    {
        if (Height == height) return;
        Height = Row.Height = height;
        selection.Height = hover.Height = Math.Min(36, height - 8);
        selection.CornerRadius = hover.CornerRadius = new(Radius - (height - selection.Height) / 2);
        foreach (var tile in Tiles) tile.FitHeight(height);
    }
    protected override Size ArrangeOverride(Size available)
    {
        var size = base.ArrangeOverride(available);
        var bounds = new Rect(size);
        if (Clip is not RectangleGeometry shape || shape.Rect != bounds)
        {
            var mask = new RectangleGeometry(bounds, Radius, Radius);
            mask.Freeze();
            Clip = mask;
        }
        return size;
    }
    public void Surface(bool glass) => plate.Background = glass
        ? Gradient("#CB0B2221", "#D0061C1A")
        : Gradient("#FF0C2524", "#FF081D1C");
    static Border Glow(Brush fill, Brush edge) => new()
    {
        CornerRadius = new(12),
        Height = 36,
        Width = 36,
        Background = fill,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false,
        RenderTransform = new TranslateTransform(),
        Opacity = 0,
        BorderThickness = new(.5),
        BorderBrush = edge
    };
    double X(Tile t)
    {
        double x = inset; foreach (var tile in Tiles) { if (tile == t) break; x += tile.Width; }
        return x;
    }
    void Place(Border glow, Tile? t, bool slide)
    {
        if (t == null) { Tween(glow, OpacityProperty, 0, 120); return; }
        double insetX = t.Width > 24 ? 2 : 1;
        int duration = slide && glow.Opacity > .06 ? 165 : 0;
        var transform = (TranslateTransform)glow.RenderTransform;
        double dest = X(t) + insetX;
        if (Math.Abs(transform.X - dest) > 190) duration = 0;
        Tween(transform, TranslateTransform.XProperty, dest, duration);
        Tween(glow, WidthProperty, t.Width - insetX * 2, duration);
        Tween(glow, OpacityProperty, 1, 115);
    }
    public void Hover(Tile t) { Place(hover, t, true); t.Rise(); }
    public void Select(string? id, bool animate = true) => Place(selection, Tiles.FirstOrDefault(t => t.Model.Id == id), animate);
    public Tile? Get(string id) => Tiles.FirstOrDefault(t => t.Model.Id == id);
    public void Populate(List<Cell> cells)
    {
        var old = Tiles.ToDictionary(t => t.Model.Id);
        bool changed = !Tiles.Select(t => (t.Model.Id, t.Width)).SequenceEqual(cells.Select(c => (c.Id, (double)c.Width)));
        if (changed) { Row.Children.Clear(); Place(hover, null, false); }
        foreach (var c in cells)
        {
            if (!old.TryGetValue(c.Id, out var tile)) tile = new(this, c);
            else tile.Bind(c, IsTray || c.Id == "$weather" || tile.Width != c.Width);
            if (changed) Row.Children.Add(tile);
        }
        Width = cells.Sum(c => c.Width) + 2 * inset;
        if (changed && IsMouseOver)
        {
            var tile = Tiles.FirstOrDefault(t => t.IsMouseOver);
            if (tile != null) Place(hover, tile, false);
        }
    }
    Tile? Target(double x)
    {
        var all = Tiles.Where(t => t.Model.Movable).ToList();
        return all.OrderBy(t => Math.Abs(X(t) - inset + t.Width / 2 - x)).FirstOrDefault();
    }
    public void DragHint(double? x)
    {
        if (x == null || Target(x.Value) is not Tile dest) { dragHint.Visibility = Visibility.Hidden; return; }
        dragHint.Visibility = Visibility.Visible;
        dragHint.Margin = new(X(dest) + (x > X(dest) - inset + dest.Width / 2 ? dest.Width : 0) - 1, 0, 0, 0);
    }
    public void Dropped(string key, double x) { if (Target(x) is Tile dest && dest.Model.Id != key) Move(key, dest.Model.Id); }
}
