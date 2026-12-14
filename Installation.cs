using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;

namespace TideBar;

// Per-user install. The release is a single .NET Framework executable.
// SDK project builds, previews and diagnostics never install themselves.
internal sealed class Installation
{
    internal static readonly Installation User = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Programs", "TideBar"),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.Startup, Environment.SpecialFolderOption.DoNotVerify));

    internal readonly string Folder, Target, Menu, Startup;
    internal static Version Version => typeof(Installation).Assembly.GetName().Version!;
    internal static string DisplayVersion => Version.ToString(3);
    internal bool IsInstalled => Same(CurrentExe, Target);
    internal bool StartsOnLogin => IsOurLink(Startup);

    internal Installation(string folder, string programs, string startup)
    {
        Folder = folder;
        Target = Path.Combine(folder, "TideBar.exe");
        Menu = Path.Combine(programs, "TideBar.lnk");
        Startup = Path.Combine(startup, "TideBar.lnk");
    }

    static bool Same(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    static void RejectLink(string file)
    {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("检测到重定向路径，请检查安装位置。");
    }

    internal static string Hash(string file)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(file);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static Version Inspect(string path)
    {
        RejectLink(path);
        var assembly = AssemblyName.GetAssemblyName(path);
        var info = FileVersionInfo.GetVersionInfo(path);
        if (assembly.Name != "TideBar" || info.ProductName != "TideBar" || assembly.Version == null)
            throw new InvalidDataException("文件不是 TideBar，已停止安装。");
        return assembly.Version;
    }

    internal void EnsureFolder()
    {
        if (!Path.IsPathRooted(Folder)) throw new IOException("当前用户的安装目录不可用。");
        Directory.CreateDirectory(Folder);
        RejectLink(Folder);
    }

    internal string Stage(Guid id) => Path.Combine(Folder, "update-" + id.ToString("N") + ".exe");

    bool IsOurLink(string path)
    {
        if (!Path.IsPathRooted(path) || !File.Exists(path)) return false;
        RejectLink(path);
        return Same(Desktop.ResolveLink(path), Target);
    }

    void MakeLink(string path, bool login)
    {
        if (!Path.IsPathRooted(path)) throw new IOException("当前用户的快捷方式目录不可用。");
        if (IsOurLink(path)) return;
        if (File.Exists(path)) throw new IOException("已有同名快捷方式，请检查 " + path);
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, ".TideBar-" + Guid.NewGuid().ToString("N") + ".lnk");
        object? shell = null, link = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new IOException("无法创建快捷方式。");
            shell = Activator.CreateInstance(type);
            link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [temp])
                ?? throw new IOException("无法创建快捷方式。");
            var shortcut = link.GetType();
            shortcut.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, [Target]);
            shortcut.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, [Folder]);
            if (login) shortcut.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, ["--startup"]);
            shortcut.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            if (!IsOurLink(temp)) throw new IOException("快捷方式目标校验失败。");
            File.Move(temp, path);
        }
        finally
        {
            if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
            if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            TryDelete(temp);
        }
    }

    internal void SetLogin(bool enabled)
    {
        if (enabled) MakeLink(Startup, true);
        else if (IsOurLink(Startup)) File.Delete(Startup);
    }
    internal void RemoveLinks()
    {
        SetLogin(false);
        if (IsOurLink(Menu)) File.Delete(Menu);
    }

    internal static void TryDelete(string path)
    {
        try { if (File.Exists(path)) { RejectLink(path); File.Delete(path); } }
        catch (Exception e) { AppLog.Write("Cleanup: " + e.GetType().Name); }
    }

    internal static Process Launch(string file, string args) =>
        Process.Start(new ProcessStartInfo(file, args)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(file)!
        }) ?? throw new IOException("无法启动 TideBar。");

    // Stage beside the target for an atomic rename. Do not remove the user's
    // original download. Keep the old installation until startup is acknowledged.
    internal void Install(string source, Guid id, Action<string, Guid> launch)
    {
        EnsureFolder();
        var incoming = Inspect(source);
        bool existing = File.Exists(Target);
        if (existing && Inspect(Target) > incoming) throw new InvalidOperationException("本机已有更新版本，请从开始菜单启动。");
        string temp = Path.Combine(Folder, id.ToString("N") + ".new");
        string previous = Path.Combine(Folder, id.ToString("N") + ".previous");
        bool createdLink = !File.Exists(Menu);
        bool swapped = false;
        string digest = Hash(source);
        try
        {
            if (!existing || Hash(Target) != digest)
            {
                File.Copy(source, temp, false);
                if (Hash(temp) != digest || Inspect(temp) != incoming) throw new IOException("安装文件校验失败。");
                if (existing) File.Replace(temp, Target, previous);
                else File.Move(temp, Target);
                swapped = true;
            }
            MakeLink(Menu, false);
            launch(Target, id);
            if (swapped && existing) TryDelete(previous);
        }
        // A slow child may still own the image. Keep its shortcut and backup.
        catch (TimeoutException) { throw; }
        catch
        {
            if (createdLink && IsOurLink(Menu)) TryDelete(Menu);
            if (swapped && File.Exists(Target) && Hash(Target) == digest)
            {
                if (existing && File.Exists(previous)) File.Replace(previous, Target, null);
                else if (!existing) TryDelete(Target);
            }
            throw;
        }
        finally { TryDelete(temp); }
    }

    static string Ready(Guid id) => @"Local\TideBar.Started." + id.ToString("N");
    internal static void StartInstalled(string path, Guid id)
    {
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Ready(id));
        using var child = Launch(path, "--installed " + id.ToString("N"));
        for (int i = 0; i < 200; i++)
        {
            if (ready.WaitOne(100)) return;
            if (child.HasExited) throw new IOException("新版本启动失败。");
        }
        // Never terminate an unresponsive process. Its image may still be in use.
        throw new TimeoutException("启动尚未确认，请检查 TideBar 是否正在运行。");
    }

    internal void Acknowledge(string[] args)
    {
        if (args.Length != 2 || args[0] != "--installed" ||
            !Guid.TryParseExact(args[1], "N", out var id) || !IsInstalled) return;
        if (EventWaitHandle.TryOpenExisting(Ready(id), out var ready))
        {
            using (ready) ready.Set();
            _ = CleanStage(id);
        }
    }

    async Task CleanStage(Guid id)
    {
        var stage = Stage(id);
        if (!File.Exists(stage)) return;
        try
        {
            string digest = Hash(Target);
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(500);
                if (!File.Exists(stage)) return;
                RejectLink(stage);
                if (Hash(stage) != digest) return;
                try { File.Delete(stage); return; } catch (IOException) { }
            }
        }
        catch (Exception e) { AppLog.Write("Staging cleanup: " + e.GetType().Name); }
    }

    static bool AlreadyRunning()
    {
        if (!Mutex.TryOpenExisting(BarLease.Id, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal int? Bootstrap(string[] args)
    {
#if NETFRAMEWORK
        if (args.Length == 1 && args[0] == "--startup" && (!IsInstalled || AlreadyRunning())) return 0;
        bool update = args.Length == 3 && args[0] == "--apply-update";
        if (IsInstalled || (!update && args.Length != 0)) return null;
        Guid id = Guid.NewGuid();
        try
        {
            if (update)
            {
                if (!Guid.TryParseExact(args[1], "N", out id) || !Same(CurrentExe, Stage(id)) ||
                    !int.TryParse(args[2], out int pid) || pid < 1) return 2;
                try
                {
                    using var owner = Process.GetProcessById(pid);
                    // The old process can finish while we open its image.
                    bool matches;
                    try { matches = owner.MainModule is { } module && Same(module.FileName, Target); }
                    catch (Exception) when (owner.HasExited) { matches = true; }
                    if (!owner.HasExited && (!matches || !owner.WaitForExit(15000)))
                        throw new IOException("旧版仍在运行，未替换程序。");
                }
                catch (ArgumentException) { /* Parent already exited. */ }
            }
            using var installer = new Mutex(true, @"Local\TideBar.Install", out bool first);
            if (!first) return 0;
            if (AlreadyRunning())
            {
                MessageBox.Show("请先按 Ctrl + Alt + F10 退出正在运行的 TideBar，再双击下载文件。", "TideBar");
                return 0;
            }
            Install(CurrentExe, id, StartInstalled);
            return 0;
        }
        catch (Exception e)
        {
            if (update && File.Exists(Target) && !AlreadyRunning())
            {
                try { if (Inspect(Target) < Version) Launch(Target, "").Dispose(); } catch { }
            }
            MessageBox.Show("TideBar 安装未完成。\n" + e.Message + "\n\n" + Folder,
                "TideBar", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 3;
        }
#else
        return null;
#endif
    }
}
