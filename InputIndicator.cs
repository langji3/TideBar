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
        int retry = 500;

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
            // A successful subscription doesn't guarantee every event arrives.
            // Only audit the one cached name, never the entire shell on this timer.
            while (!stopped)
            {
                wake.WaitOne(source == null ? retry : subscribed ? 500 : 250);
                if (stopped) break;
                var next = ShellInfo.Indicator();
                if (next == null)
                {
                    try { next = ShellInfo.FindIndicator(); }
                    catch (Exception) { /* Explorer may still be rebuilding the tray. */ }
                    if (next == null)
                    {
                        Detach();
                        retry = Math.Min(retry * 2, 5000);
                        continue;
                    }
                }
                retry = 500;
                if (!ReferenceEquals(source, next))
                {
                    Detach();
                    source = next;
                    last = null;
                    try
                    {
                        Automation.AddAutomationPropertyChangedEventHandler(source, TreeScope.Element, changed, AutomationElement.NameProperty);
                        subscribed = true;
                    }
                    catch (Exception) { /* Use just this element's name as a fallback. */ }
                }
                string name;
                try { name = next.Current.Name; }
                catch (Exception) { name = ""; }
                if (string.IsNullOrWhiteSpace(name))
                {
                    ShellInfo.ForgetIndicator(next);
                    Detach();
                    last = null;
                    continue;
                }
                if (name == last) continue;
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
