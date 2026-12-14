namespace TideBar;

// Retain progress across closing/reopening the settings panel, not across
// application restarts. No scheduler, background service or stored token.
internal sealed class UpdateSession : IDisposable
{
    internal Installation Install { get; }
    readonly Action<Guid, Updates.Offer> apply;
    readonly CancellationTokenSource lifetime = new();
    Updates.Offer? offer;
    bool disposed;
    internal bool Busy { get; private set; }
    internal string Message { get; private set; } = "已安装，可删除下载目录中的副本。\n下次从开始菜单启动 TideBar。";
    internal string Label { get; private set; } = "检查更新";
    internal event Action? Changed;

    internal UpdateSession(Installation install, Action<Guid, Updates.Offer> apply)
    {
        Install = install;
        this.apply = apply;
    }

    internal async void Click()
    {
        if (disposed || Busy) return;
        Busy = true;
        bool checking = offer == null;
        Label = checking ? "正在检查…" : "正在下载并校验…";
        Message = checking ? "正在查询 GitHub 正式版。" : "校验通过后会自动重启 TideBar。";
        Changed?.Invoke();
        try
        {
            if (offer == null)
            {
                // A double-click on Check must never also confirm the restart.
                var debounce = Task.Delay(Forms.SystemInformation.DoubleClickTime + 100);
                var result = await Task.Run(() => Updates.Check(Installation.Version, lifetime.Token));
                if (result != null) await debounce;
                if (disposed) return;
                offer = result;
                Message = result == null ? "当前已是最新正式版。" :
                    $"发现 v{result.Version.ToString(3)}  ·  {Math.Ceiling(result.Size / 1024d)} KiB\n更新会保留设置和固定应用。";
                Label = result == null ? "重新检查" : "下载并重启";
            }
            else
            {
                var wanted = offer;
                var id = await Task.Run(() => Updates.Download(Install, wanted, lifetime.Token));
                try
                {
                    if (disposed) { Installation.TryDelete(Install.Stage(id)); return; }
                    apply(id, wanted);
                }
                catch { Installation.TryDelete(Install.Stage(id)); throw; }
            }
        }
        catch (Exception e)
        {
            if (disposed) return;
            AppLog.Write("Manual update: " + e.GetType().Name);
            bool invalid = e is InvalidDataException;
            if (invalid) offer = null;
            Label = offer == null ? "重新检查" : "重新下载并重启";
            Message = invalid || e is InvalidOperationException ? e.Message :
                (checking ? "检查失败，请检查网络后重试。" : "未完成更新，请检查网络和文件权限后重试。");
        }
        finally
        {
            Busy = false;
            if (!disposed) Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        disposed = true;
        lifetime.Cancel();
        lifetime.Dispose();
        Changed = null;
    }
}
