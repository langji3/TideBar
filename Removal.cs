using System.Security.Cryptography;

namespace TideBar;

// The running EXE is locked by both processes. A short-lived Windows
// PowerShell command waits for normal shutdown, then recycles only the
// confirmed, hash-matched file. No script, service or scheduled job is left.
internal static class Removal
{
    internal static bool IsReleaseExecutable()
    {
        var info = FileVersionInfo.GetVersionInfo(CurrentExe);
        return info.ProductName == "TideBar" && info.FileDescription == "TideBar" &&
            string.Equals(Path.GetExtension(CurrentExe), ".exe", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetFileName(CurrentExe), "dotnet.exe", StringComparison.OrdinalIgnoreCase);
    }

    internal static void Schedule(bool clear)
    {
        if (!IsReleaseExecutable()) throw new InvalidOperationException("Unexpected executable");
        var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(shell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
            Arguments = "-NoLogo -NoProfile -NonInteractive -Command \"" + Cleanup + "\""
        };
        // Do not interpolate paths into a shell command.
        using var sha = SHA256.Create();
        using var file = File.OpenRead(CurrentExe);
        start.EnvironmentVariables["TIDEBAR_FILE"] = CurrentExe;
        start.EnvironmentVariables["TIDEBAR_HASH"] = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        start.EnvironmentVariables["TIDEBAR_PARENT"] = CurrentPid.ToString();
        start.EnvironmentVariables["TIDEBAR_CLEAR"] = clear ? "yes" : "no";
        using var helper = Process.Start(start) ?? throw new InvalidOperationException("Cleanup unavailable");
    }

    const string Cleanup = """
        $ErrorActionPreference = 'Stop'
        try {
            Add-Type -AssemblyName Microsoft.VisualBasic
            $owner = Get-Process -Id ([int]$env:TIDEBAR_PARENT) -ErrorAction SilentlyContinue
            if ($owner -and !$owner.WaitForExit(15000)) { throw 'Still running' }
            $target = $env:TIDEBAR_FILE
            $sha = [Security.Cryptography.SHA256]::Create()
            $stream = [IO.File]::OpenRead($target)
            try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
            finally { $stream.Dispose(); $sha.Dispose() }
            if ($hash -ne $env:TIDEBAR_HASH) { throw 'Changed' }
            function Move-TideBarFileToRecycleBin([string]$path) {
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected path' }
                [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($item.FullName,'OnlyErrorDialogs','SendToRecycleBin','ThrowException')
            }
            Move-TideBarFileToRecycleBin $target
            if ($env:TIDEBAR_CLEAR -eq 'yes') {
                $folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'TideBar'
                if (Test-Path -LiteralPath $folder) {
                    if ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected folder' }
                    foreach ($name in 'settings.json','settings.json.tmp','TideBar.log') {
                        $file = Join-Path $folder $name
                        if (Test-Path -LiteralPath $file) { Move-TideBarFileToRecycleBin $file }
                    }
                }
            }
        } catch {
            Add-Type -AssemblyName System.Windows.Forms
            [void][System.Windows.Forms.MessageBox]::Show(('未能完成卸载，请检查程序和设置文件。'+[Environment]::NewLine+$env:TIDEBAR_FILE), 'TideBar')
        }
        """;
}
