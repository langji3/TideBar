# TideBar

Windows 11 x64 双区悬浮任务栏。应用居中，状态区靠右，随应用数量调整宽度。免安装，无需管理员权限或 Windhawk。

**[↓ 下载 TideBar.exe](https://github.com/langji3/TideBar/releases/latest/download/TideBar.exe)**　 · 　[便携 ZIP（含使用说明）](https://github.com/langji3/TideBar/releases/latest/download/TideBar-win-x64.zip)　 · 　[所有版本与校验值](https://github.com/langji3/TideBar/releases)

1. 下载上方的 **TideBar.exe**，双击运行。选择 ZIP 时请先解压。无需下载源码、安装 SDK 或执行脚本。
2. 右键点击右下角的时钟，调整尺寸、背景和动效。
3. 按 **Ctrl + Alt + F10** 退出并恢复 Windows 原任务栏。再次双击 EXE 即可重新运行。

> 程序未签名，Windows 或浏览器可能提示无法识别发布者。请核对下载来源和发布页上的 SHA-256。需要审查或自行编译时，参见下方的编译说明。

## 更新与使用

如果旧版正在运行，先按 **Ctrl + Alt + F10** 退出，再启动新版。已有的排序和外观设置会保留。

程序读取当前桌面的应用与状态，待恢复进程就绪后，临时隐藏主屏 Explorer 任务栏。两条浮栏只出现在主屏，副屏不变。退出后 Windows 的原始任务栏和原有自定义样式重新显示。程序不修改 Windows 原任务栏的固定列表、注册表样式或开机启动项。想先看效果，可以运行 `TideBar.exe --preview`，原任务栏会保持可用。

| 操作 | 效果 |
| --- | --- |
| 右键单击时钟或状态区 | 调整大小、天气、半透明背景、动效、底部间距或退出 |
| 单击应用 | 启动、切换、最小化，多个窗口时打开列表 |
| 右键单击应用 | 查看窗口、固定或取消固定、进入设置 |
| 中键或 Shift + 单击浏览器 | 打开新的浏览器窗口，支持 Chrome、Edge、Firefox、Brave、Vivaldi 和 Chromium |
| 拖动应用图标 | 在 TideBar 内重新排序 |
| 拖入本地 EXE、快捷方式或文件夹 | 固定到 TideBar |
| 在音量图标上滚轮滚动或中键单击 | 调整音量或切换静音 |
| 单击右侧箭头 | 调用 Windows 隐藏图标面板 |
| 单击时钟、铃铛 | 打开系统通知中心和日历 |
| Ctrl + Alt + F9 | 约 13 秒内使用原任务栏。再按一次提前切回，鼠标停留在原栏上时延后恢复 |
| Ctrl + Alt + F10 | 退出并恢复原任务栏 |

灰点代表正在运行，薄荷色短线标记当前应用，暖色提示用于收到系统闪烁请求的窗口。状态区比应用栏优先保留位置。图标过多时先把应用栏稍向左移，再显示更多应用菜单。

右键菜单打开后，点击其他窗口或按 Esc 即可收起。再次右键同一图标可关闭，右键另一个图标可直接切换。用 ↑、↓ 选择菜单项，按 Enter 执行。仅已运行且能识别的浏览器显示「新开窗口」，其他应用可从菜单切换到已有窗口。

## 使用边界和恢复

- 会出现两个同名进程。第二个只负责恢复，主程序意外终止或长时间无响应时尝试重新显示原栏。请勿同时强制结束两者。
- 若热键冲突或出现异常，先使用右键菜单里的退出按钮。也可以在程序目录运行 `./TideBar.exe --restore`。两个进程都不存在时，该命令尝试重新显示 Explorer 的主屏任务栏。
- 两条栏共用半透明渐变，圆角外完全透明。未启用整窗背景模糊。
- 工作区沿用 Windows 原本保留的高度。最大化、分屏或普通窗口触及浮栏时，两条栏会一起收紧上下留白，图标尺寸和横向间距不变。窗口失去焦点后仍会避让，最小化或移开后恢复桌面样式。
- 全屏播放、游戏或浏览器 F11 覆盖主屏时，浮栏会隐藏。若系统自动隐藏任务栏导致预留空间过小，窗口占到底边时浮栏也会暂时收起。将鼠标移到主屏底边可临时唤出，真正全屏时不会触发。
- 不替换 Explorer。第三方托盘常驻图标、应用跳转列表、窗口实时缩略图和所有系统角标没有逐项复刻。需要原生功能时使用 Ctrl + Alt + F9。天气来自 Windows 小组件可读状态，不单独请求位置。不同系统版本、语言和权限可能导致部分状态无法读取。跨管理员权限的窗口操作受 Windows 限制。
- 首次读取系统快捷方式与固定项。任务栏显示的实时窗口随应用变化，某些多配置浏览器或使用同名可执行文件的软件可能会合并。桌面背景和桌面时钟不在本程序范围内。
- 仅在修改选项时写入 `%LOCALAPPDATA%\TideBar\settings.json`。运行诊断保存在同目录 `TideBar.log`。卸载时退出并移走 EXE 即可，应用自己的偏好和日志可单独清理。程序未做商业代码签名。

## 从源码编译

发布页提供轻量版。它使用 .NET 10 SDK 的 Roslyn 编译器，目标为 Windows 11 自带的 64 位 .NET Framework 4.8 系列。仅自行编译时需要安装 SDK。请在项目根目录使用 PowerShell 运行以下命令。如果 dotnet 没有加入 PATH，可用 `-Dotnet` 指定完整路径。

```powershell
.\build.ps1
.\artifacts\windows\TideBar.exe --preview
```

也可以用 .NET 10 的 WPF 项目编译。该路径默认包含 .NET 运行时，体积更大。

```powershell
dotnet publish .\TideBar.csproj -r win-x64 -c Release -p:PublishSingleFile=true
```

## 调试与验证

| 参数 | 用途 |
| --- | --- |
| 无参数 | 正常接管主屏 |
| `--preview` | 在原任务栏上方预览，不接管 |
| `--gpu` | 改用 WPF 默认渲染路径。默认轻量模式用软件渲染两条窄栏 |
| `--exit`、`--reveal` | 通知当前实例退出或临时切回 |
| `--check <目录>` | 离屏生成桌面和紧凑布局预览，检查底部遮挡、圆角透明度、布局、窗口分组和偏好设置。输出含本机图标，请勿提交 |
| `--benchmark <文件>` | 短暂打开预览并记录 WPF 渲染回调间隔。运行前退出当前实例 |
| `--probe <文件>` | 将当前屏幕、应用名与状态项写入本机文件，注意保护隐私 |

程序依赖 Explorer 及系统提供的交互入口。测试中使用真实应用图标，预览文件仅供本机检查。主进程和恢复进程通过当前登录会话内的命名事件通信。没有远程控制服务、后台更新器或永久驻留的系统服务。

在 Windows 11 的交互式桌面中，使用以下命令复现离屏检查。进程退出码应为 0，报告位于 `artifacts\check\checks.txt`。

```powershell
$p = Start-Process -FilePath .\artifacts\windows\TideBar.exe -ArgumentList '--check artifacts\check' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "TideBar checks failed ($($p.ExitCode))" }
```
