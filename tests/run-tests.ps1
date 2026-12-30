$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$outExe = Join-Path $PSScriptRoot "PropertyTests.exe"
& $csc /nologo /target:exe /main:akathisia.Tests.PropertyRunner /optimize+ /warn:4 /platform:anycpu /out:$outExe `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $PSScriptRoot "PropertyTests.cs") `
    (Join-Path $root "Core.cs") `
    (Join-Path $root "Theme.cs") `
    (Join-Path $root "SetupForm.cs") `
    (Join-Path $root "MainForm.cs") `
    (Join-Path $root "Program.cs")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $outExe $root
$code = $LASTEXITCODE
if (Test-Path $outExe) { Remove-Item $outExe -Force }
exit $code
