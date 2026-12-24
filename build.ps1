# Builds HallowPaint.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app (+ HallowPaint.exe.config, copied into package\ too)
#   .\build.ps1 -Tests   also tests\PaintTests.exe (every tool on generated canvases with exact pixel checks, blend math, undo / redo and
#                        the memory cap, fill tolerance, magic wand, adjustments, resize quality, file round trips incl. .hpaint and .ico,
#                        8K performance, pipe / status contents). Tests use a fake clipboard and write only inside their own temp folder.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowPaint.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll"
# app.manifest: per-monitor DPI aware v2 (embedded); app.config -> HallowPaint.exe.config: WPF's per-monitor DPI switch
$common = @('/nologo', '/optimize+', '/platform:anycpu', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest", "/resource:$src\Theme.xaml,HallowPaint.Theme.xaml", "/resource:$src\hallow.ico,HallowPaint.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowPaint.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Copy-Item (Join-Path $src 'app.config') "$out.config" -Force
$pkg = Join-Path $PSScriptRoot 'package'
if (Test-Path $pkg) { Copy-Item $out $pkg -Force; Copy-Item "$out.config" $pkg -Force }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB) + HallowPaint.exe.config"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\PaintTests.exe'
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowPaint.Tests.Run') + $files + (Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName))
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    Copy-Item (Join-Path $src 'app.config') "$t.config" -Force
    "Built $t"
}
