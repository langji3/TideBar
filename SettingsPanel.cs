using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using static TideBar.Art;

namespace TideBar;

internal sealed partial class Controller
{
    UpdateSession? updates;
    void Options(UIElement target)
    {
        if (!preview && Installation.User.IsInstalled)
            updates ??= new UpdateSession(Installation.User, ApplyUpdate);
        var panel = new SettingsPanel(prefs, Reload, preview, HotShow, HotExit, Reveal, Exit, Remove, updates);
        Menus.Settings(target, panel);
    }

    void ApplyUpdate(Guid id, Updates.Offer offer)
    {
        if (disposed || !lease.Active) throw new InvalidOperationException("请先返回 TideBar，再重试");
        var stage = Installation.User.Stage(id);
        using var locked = File.OpenRead(stage);
        Updates.Verify(stage, offer);
        lease.Pause();
        if (lease.Active) throw new InvalidOperationException("系统任务栏暂未恢复，请稍后重试");
        try
        {
            using var installer = Installation.Launch(stage, $"--apply-update {id:N} {CurrentPid}");
        }
        catch
        {
            if (!lease.Start()) Exit();
            throw;
        }
        Exit();
    }

    void Remove(bool clear)
    {
        Menus.Close();
        lease.Pause();
        if (lease.Active)
        {
            MessageBox.Show("系统任务栏尚未恢复，已取消卸载。请先退出 TideBar。", "TideBar");
            return;
        }
        try
        {
            if (Installation.User.IsInstalled) Installation.User.RemoveLinks();
            Removal.Schedule(clear);
        }
        catch
        {
            MessageBox.Show("未能启动卸载。退出后可手动移除该程序。\n\n" + CurrentExe, "TideBar");
        }
        Exit();
    }
}

// Created only on demand. Controls update in place so a layout change doesn't
// dismiss the panel, move keyboard focus or open another copy.
internal sealed class SettingsPanel : Border
{
    readonly Preferences prefs;
    readonly Action reload;
    readonly Action<bool> remove;
    readonly StackPanel appearance = new();
    readonly StackPanel management = new();
    readonly StackPanel confirmation = new();
    readonly StackPanel updatePage = new();
    readonly Brush muted = Paint("#B4D1DDDA");
    readonly Brush accent = Paint("#274BE7BD");
    readonly Brush danger = Paint("#FFFFAAA0");
    readonly Button styleTab, manageTab, updateTab;
    readonly bool preview;

    internal SettingsPanel(Preferences prefs, Action reload, bool preview, bool hotShow, bool hotExit,
        Action reveal, Action exit, Action<bool> remove, UpdateSession? updates = null)
    {
        this.prefs = prefs;
        this.reload = reload;
        this.preview = preview;
        this.remove = remove;
        Width = 350;
        Padding = new(13, 12, 13, 13);
        var root = new StackPanel();
        Child = root;
        var header = new DockPanel { Margin = new(5, 0, 0, 9) };
        var close = ButtonFor("关闭设置", Glyph("\uE8BB", 12), Menus.Close);
        close.Width = 30;
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var title = Text("TideBar 设置", 16);
        title.FontWeight = FontWeights.SemiBold;
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        brand.Children.Add(title);
        brand.Children.Add(Text("   " + (preview ? "预览" : "v" + Installation.DisplayVersion), 11, muted));
        header.Children.Add(brand);
        root.Children.Add(header);
        var tabs = new UniformGrid { Columns = 3 };
        styleTab = ButtonFor("外观", Text("外观", 13), () => Page(0));
        manageTab = ButtonFor("管理", Text("管理", 13), () => Page(1));
        updateTab = ButtonFor("更新", Text("更新", 13), () => Page(2));
        tabs.Children.Add(styleTab); tabs.Children.Add(manageTab); tabs.Children.Add(updateTab);
        root.Children.Add(new Border { Background = Paint("#50101A1C"), CornerRadius = new(11), Padding = new(2), Child = tabs });
        var pages = new Grid { Margin = new(0, 10, 0, 0), Height = 222 };
        pages.Children.Add(appearance); pages.Children.Add(management); pages.Children.Add(confirmation); pages.Children.Add(updatePage);
        root.Children.Add(pages);

        appearance.Children.Add(Choice("图标大小", ["小巧", "标准", "宽松"], [36, 40, 46], prefs.Slot, v => prefs.Slot = v));
        appearance.Children.Add(Choice("底部间距", ["2", "4", "6", "8"], [2, 4, 6, 8], prefs.Gap, v => prefs.Gap = v));
        appearance.Children.Add(Rule());
        appearance.Children.Add(Switch("显示天气", prefs.Weather, v => { prefs.Weather = v; reload(); }));
        appearance.Children.Add(Switch("半透明背景", prefs.Blur, v => { prefs.Blur = v; reload(); }));
        appearance.Children.Add(Switch("交互动效", prefs.Animations, v => { prefs.Animations = v; reload(); }));

        if (updates != null)
        {
            try
            {
                management.Children.Add(Switch("开机自启", updates.Install.StartsOnLogin, updates.Install.SetLogin));
            }
            catch { management.Children.Add(Note("无法访问启动目录")); }
        }
        var order = Text(prefs.Order.Count > 0 ? "恢复系统排序" : "已跟随系统排序", 13);
        management.Children.Add(ActionRow(order, "\uE8B1", "", () =>
        {
            prefs.Order.Clear(); reload(); order.Text = "已跟随系统排序";
        }));
        if (!preview) management.Children.Add(ActionRow(Text("暂时显示系统任务栏", 13), "\uE7F4", hotShow ? "Ctrl + Alt + F9" : "13 秒", () => Run(reveal)));
        management.Children.Add(ActionRow(Text(preview ? "关闭预览" : "退出 TideBar", 13), "\uE711", hotExit ? "Ctrl + Alt + F10" : "", () => Run(exit)));
        management.Children.Add(Rule());
        if (!preview && Removal.IsReleaseExecutable())
        {
            management.Children.Add(ActionRow(Text("卸载 TideBar…", 13, danger), "\uE74D", "", Confirm));
            if (updates == null) management.Children.Add(Note("退出仅恢复系统任务栏，卸载还会移除当前程序。"));
        }
        else management.Children.Add(Note(preview ? "预览模式下不提供卸载操作。" : "当前为开发模式，请退出后自行管理程序文件。"));
        BuildUpdates(updates);
        Page(0);
    }

    void Page(int index)
    {
        confirmation.Visibility = Visibility.Collapsed;
        var pages = new[] { appearance, management, updatePage };
        var tabs = new[] { styleTab, manageTab, updateTab };
        for (int i = 0; i < tabs.Length; i++)
        {
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            tabs[i].Background = i == index ? accent : Brushes.Transparent;
            AutomationProperties.SetItemStatus(tabs[i], i == index ? "已选中" : "");
        }
    }

    void BuildUpdates(UpdateSession? session)
    {
        var title = Text("TideBar  v" + Installation.DisplayVersion, 17);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new(0, 16, 0, 5);
        updatePage.Children.Add(title);
        if (session == null)
        {
            updatePage.Children.Add(Note(preview ? "预览模式不会检查更新。" : "请双击发行版 EXE 完成安装，再使用应用内更新。"));
            return;
        }
        var detail = Note("");
        detail.Height = 43;
        updatePage.Children.Add(detail);
        var label = Text("检查更新", 13, Mint);
        var button = ButtonFor(label.Text, label, session.Click);
        button.Height = 37;
        button.Margin = new(22, 3, 22, 10);
        button.Background = accent;
        updatePage.Children.Add(button);
        updatePage.Children.Add(Note("仅手动检查，来源为 GitHub 正式版。"));
        void Display()
        {
            detail.Text = session.Message;
            label.Text = session.Label;
            AutomationProperties.SetName(button, session.Label);
            button.IsEnabled = !session.Busy;
            button.Opacity = session.Busy ? .7 : 1;
        }
        Loaded += (_, _) => { session.Changed += Display; Display(); };
        Unloaded += (_, _) => session.Changed -= Display;
        Display();
    }

    void Confirm()
    {
        if (preview) return;
        management.Visibility = Visibility.Collapsed;
        confirmation.Children.Clear();
        bool clear = false;
        var title = Text("卸载 TideBar？", 15, danger);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new(0, 4, 0, 6);
        confirmation.Children.Add(title);
        confirmation.Children.Add(Note(Installation.User.IsInstalled ? "将恢复系统任务栏，移除快捷方式并回收程序。" : "将恢复系统任务栏，并把以下程序移到回收站。"));
        var path = Text(CurrentExe, 12);
        path.TextWrapping = TextWrapping.Wrap;
        path.Margin = new(9, 4, 9, 7);
        path.MaxHeight = 52;
        path.TextTrimming = TextTrimming.CharacterEllipsis;
        path.ToolTip = CurrentExe;
        path.IsHitTestVisible = true;
        confirmation.Children.Add(path);
        confirmation.Children.Add(Switch("同时移除个人设置和运行日志", false, v => clear = v));
        var actions = new UniformGrid { Columns = 2, Margin = new(0, 10, 0, 0) };
        var cancel = ButtonFor("取消", Text("取消", 13), () => Page(1));
        cancel.Background = accent;
        actions.Children.Add(cancel);
        // A double click on the entry must not also confirm removal.
        var confirm = ButtonFor("确认卸载", Text("确认卸载", 13, danger), () => remove(clear));
        confirm.IsEnabled = false;
        confirm.Opacity = .5;
        actions.Children.Add(confirm);
        confirmation.Children.Add(actions);
        confirmation.Visibility = Visibility.Visible;
        cancel.Focus();
        EnableConfirmation(confirm);
    }

    static async void EnableConfirmation(Button button)
    {
        await Task.Delay(Forms.SystemInformation.DoubleClickTime + 100);
        if (!button.IsVisible) return;
        button.Opacity = 1;
        button.IsEnabled = true;
    }

    static void Run(Action action)
    {
        Menus.Close();
        Application.Current.Dispatcher.InvokeAsync(action, DispatcherPriority.Input);
    }

    static Border Rule() => new() { Height = 1, Background = Paint("#235CA890"), Margin = new(6, 8, 6, 8) };
    TextBlock Note(string description)
    {
        var text = Text(description, 12, muted);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new(6, 4, 6, 4);
        return text;
    }

    static Button ButtonFor(string name, FrameworkElement content, Action click)
    {
        var b = new Button
        {
            Template = Menus.RowTemplate,
            Padding = new(6, 4, 6, 4),
            Background = Brushes.Transparent,
            MinHeight = 30,
            Content = content,
            FocusVisualStyle = null
        };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    static DockPanel Line(FrameworkElement label, FrameworkElement value)
    {
        var line = new DockPanel();
        DockPanel.SetDock(value, Dock.Right);
        line.Children.Add(value);
        label.HorizontalAlignment = HorizontalAlignment.Left;
        line.Children.Add(label);
        return line;
    }
    static Button ActionRow(TextBlock label, string symbol, string hint, Action clicked)
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Text(symbol, 15, label.Foreground, true);
        icon.Margin = new(0, 0, 10, 0);
        left.Children.Add(icon); left.Children.Add(label);
        var button = ButtonFor(label.Text, Line(left, Text(hint, 11, Frost)), clicked);
        button.MinHeight = 40;
        return button;
    }

    FrameworkElement Choice(string name, string[] labels, int[] values, int value, Action<int> change)
    {
        var choices = new UniformGrid { Columns = labels.Length, Width = 199 };
        var buttons = new List<Button>();
        void Select(int n)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Background = values[i] == n ? accent : Brushes.Transparent;
                AutomationProperties.SetItemStatus(buttons[i], values[i] == n ? "已选中" : "");
            }
        }
        for (int i = 0; i < labels.Length; i++)
        {
            int n = values[i];
            var b = ButtonFor(name + " " + labels[i], Text(labels[i], 12), () =>
            {
                if (value == n) return;
                value = n; change(n); Select(n); reload();
            });
            buttons.Add(b); choices.Children.Add(b);
        }
        Select(value);
        var row = Line(Text(name, 13), choices);
        row.Margin = new(7, 4, 5, 4);
        return row;
    }

    Button Switch(string name, bool value, Action<bool> change)
    {
        var thumb = new Border { Width = 12, Height = 12, CornerRadius = new(6), Margin = new(3) };
        var track = new Border { Width = 32, Height = 18, CornerRadius = new(9), Child = thumb };
        Button button = null!;
        void Display()
        {
            track.Background = value ? Mint : Paint("#465E5A");
            thumb.Background = value ? Paint("#0E3934") : White;
            thumb.HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            AutomationProperties.SetItemStatus(button, value ? "开" : "关");
        }
        button = ButtonFor(name, Line(Text(name, 13), track), () =>
        {
            try { change(!value); value = !value; Display(); }
            catch (Exception e) { MessageBox.Show(name + "修改失败。\n" + e.Message, "TideBar"); }
        });
        button.MinHeight = 38;
        Display();
        return button;
    }
}
