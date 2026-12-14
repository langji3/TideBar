using System.Windows.Automation;

namespace TideBar;

// Observe only the system's input indicator, not keyboard input. Explorer may
// raise the same name-change notification several times for one mode switch.
internal sealed class InputIndicator : IDisposable
{
    readonly Dispatcher dispatcher;
    readonly Action<string> display;
    readonly AutoResetEvent wake = new(true);
    readonly Thread worker;
    volatile bool stopped;

    public InputIndicator(Dispatcher dispatcher, Action<string> display)
    {
        this.dispatcher = dispatcher;
        this.display = display;
        worker = new Thread(Watch) { IsBackground = true, Name = "TideBar IME" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    internal void Refresh()
    {
        lock (wake) { if (!stopped) wake.Set(); }
    }

    void Watch()
    {
        AutomationElement? source = null;
        AutomationPropertyChangedEventHandler changed = (_, _) => Refresh();
        bool subscribed = false;
        string? last = null;

        void Detach()
        {
            if (source != null && subscribed)
            {
                try { Automation.RemoveAutomationPropertyChangedEventHandler(source, changed); }
                catch (Exception) { /* The shell may have already destroyed the provider. */ }
            }
            source = null;
            subscribed = false;
        }
        try
        {
            // All subscription changes are made on this one MTA thread.
            // A passive wait costs no periodic wakeups on event-capable systems.
            while (!stopped)
            {
                wake.WaitOne(source != null && !subscribed ? 350 : Timeout.Infinite);
                if (stopped) break;
                var next = ShellInfo.Indicator();
                if (!ReferenceEquals(source, next))
                {
                    Detach();
                    source = next;
                    if (source == null) continue;
                    try
                    {
                        Automation.AddAutomationPropertyChangedEventHandler(source, TreeScope.Element, changed, AutomationElement.NameProperty);
                        subscribed = true;
                    }
                    catch (Exception) { /* Use just this element's name as a fallback. */ }
                }
                if (source == null) continue;
                string name;
                try { name = source.Current.Name; }
                catch (Exception) { Detach(); continue; }
                if (string.IsNullOrWhiteSpace(name) || name == last) continue;
                last = name;
                if (stopped || dispatcher.HasShutdownStarted) break;
                dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (!stopped) display(name);
                }));
            }
        }
        catch (Exception e) { AppLog.Write("Input indicator: " + e.GetType().Name); }
        finally
        {
            Detach();
            lock (wake) { stopped = true; wake.Dispose(); }
        }
    }

    public void Dispose()
    {
        lock (wake)
        {
            if (stopped) return;
            stopped = true;
            wake.Set();
        }
        worker.Join(150);
    }
}
