$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
& $csc /nologo /target:winexe /optimize+ /warn:4 /platform:anycpu /win32icon:akathisia-v.ico /win32manifest:app.manifest /out:akathisia-v.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll AssemblyInfo.cs Core.cs Theme.cs SetupForm.cs MainForm.cs Program.cs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Built akathisia-v.exe successfully."
