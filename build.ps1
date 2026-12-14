param([string]$Dotnet = 'dotnet', [string]$Output = "$PSScriptRoot\artifacts\windows")
$ErrorActionPreference = 'Stop'
$framework = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$sdk = & $Dotnet --list-sdks | Where-Object { $_ -match '^(\d+)\.' -and [int]$Matches[1] -ge 10 } | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]') {throw 'Install .NET SDK 10 or provide -Dotnet path.'}
$csc = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$references = 'mscorlib','System','System.Core','System.Data','System.Xml','System.Runtime.Serialization','System.Net.Http','System.Drawing','System.Windows.Forms','Microsoft.CSharp','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationClient','WPF\UIAutomationTypes','System.Xaml'
$refs = foreach ($ref in $references) {"/r:$framework\$ref.dll"}
[IO.Directory]::CreateDirectory($Output) | Out-Null
$files = (Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs').FullName
$icon = if (Test-Path -LiteralPath "$PSScriptRoot\TideBar.ico") {"/win32icon:$PSScriptRoot\TideBar.ico"}
& $Dotnet $csc /noconfig /nostdlib+ /nologo /deterministic+ /codepage:65001 /target:winexe /optimize+ /langversion:latest /platform:x64 /nullable:enable /define:NETFRAMEWORK "/win32manifest:$PSScriptRoot\app.manifest" "/out:$Output\TideBar.exe" $icon $refs $files
if ($LASTEXITCODE -ne 0) {throw 'TideBar build failed.'}
Write-Host "Built $Output\TideBar.exe"
