# akathisia-v 监视器设备修复
# 用途：把被禁用的监视器设备重新启用（problem=22 / CM_PROB_DISABLED）
param(
    [string]$InstanceId = "",
    [switch]$NoPause
)

$ErrorActionPreference = "Continue"

function Pause-IfNeeded {
    if (-not $NoPause) { Read-Host "按回车退出" | Out-Null }
}

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    Write-Host "需要管理员权限，正在弹出 UAC 提权..." -ForegroundColor Yellow
    try {
        $qPath = '"' + ($PSCommandPath -replace '"', '\"') + '"'
        $a = @("-NoProfile","-ExecutionPolicy","Bypass","-NoExit","-File",$qPath)
        if ($InstanceId) { $a += @("-InstanceId", ('"' + ($InstanceId -replace '"', '\"') + '"')) }
        if ($NoPause) { $a += "-NoPause" }
        Start-Process powershell -Verb RunAs -ArgumentList $a
    } catch {
        Write-Host "提权被取消。请右键本文件 -> 以管理员身份运行。" -ForegroundColor Red
        Pause-IfNeeded
        exit 1
    }
    exit 0
}

Write-Host ""
Write-Host "==================== akathisia-v 显示器修复 ====================" -ForegroundColor Cyan
Write-Host ""

$targets = @()
if ($InstanceId) {
    $d = Get-PnpDevice -InstanceId $InstanceId -ErrorAction SilentlyContinue
    if ($d) { $targets += $d }
}
if ($targets.Count -eq 0) {
    $allMon = Get-PnpDevice -Class Monitor -ErrorAction SilentlyContinue
    $targets = @($allMon | Where-Object { $_.Problem -eq 'CM_PROB_DISABLED' -or $_.Status -ne 'OK' })
}

if ($targets.Count -eq 0) {
    Write-Host "所有监视器设备当前状态正常，无需修复。" -ForegroundColor Green
    Get-PnpDevice -Class Monitor -ErrorAction SilentlyContinue | Select-Object Status, Problem, FriendlyName, InstanceId | Format-List
    Pause-IfNeeded
    exit 0
}

if (-not ("CfgFix" -as [type])) {
Add-Type -ErrorAction SilentlyContinue @"
using System;
using System.Runtime.InteropServices;
public class CfgFix {
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    public static extern int CM_Locate_DevNodeW(out uint dn, string id, uint flags);
    [DllImport("cfgmgr32.dll")]
    public static extern int CM_Enable_DevNode(uint dn, uint flags);
    [DllImport("cfgmgr32.dll")]
    public static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint dn, uint flags);
    public static string Enable(string id) {
        uint dn;
        int r1 = CM_Locate_DevNodeW(out dn, id, 0);
        if (r1 != 0) return "locate failed " + r1;
        int r2 = CM_Enable_DevNode(dn, 0);
        uint st, pb;
        CM_Get_DevNode_Status(out st, out pb, dn, 0);
        return "enable=" + r2 + " status=0x" + st.ToString("X") + " problem=" + pb;
    }
}
"@
}

$allOk = $true
foreach ($dev in $targets) {
    $id = $dev.InstanceId
    Write-Host "[1/4] 修复前状态 ($id)：" -ForegroundColor Cyan
    $dev | Select-Object Status, Problem, FriendlyName, InstanceId | Format-List

    Write-Host "[2/4] 正在启用设备..." -ForegroundColor Cyan
    $out = & pnputil /enable-device "$id" 2>&1
    Write-Host ("      pnputil: " + ($out -join " "))
    Start-Sleep -Seconds 2

    $chk = Get-PnpDevice -InstanceId $id -ErrorAction SilentlyContinue
    $ok = ($chk -and $chk.Status -eq "OK")
    if (-not $ok) {
        Write-Host "      pnputil 未生效，改用 cfgmgr32 直接启用..." -ForegroundColor Yellow
        Write-Host ("      " + [CfgFix]::Enable($id))
        Start-Sleep -Seconds 2
    }

    Write-Host "[3/4] 修复后状态：" -ForegroundColor Cyan
    $final = Get-PnpDevice -InstanceId $id -ErrorAction SilentlyContinue
    $final | Select-Object Status, Problem, FriendlyName | Format-List
    if (-not ($final -and $final.Status -eq "OK")) { $allOk = $false }
}

Write-Host "[4/4] 显示器 EDID 读取（能读到说明 DDC 通信恢复正常）：" -ForegroundColor Cyan
$ids = Get-CimInstance -Namespace root\wmi -ClassName WmiMonitorID -ErrorAction SilentlyContinue
if ($ids) {
    foreach ($m in $ids) {
        $mfg = if ($m.ManufacturerName) { ($m.ManufacturerName | Where-Object { $_ -ne 0 } | ForEach-Object { [char]$_ }) -join "" } else { "" }
        $nm  = if ($m.UserFriendlyName) { ($m.UserFriendlyName | Where-Object { $_ -ne 0 } | ForEach-Object { [char]$_ }) -join "" } else { "" }
        $sn  = if ($m.SerialNumberID)   { ($m.SerialNumberID   | Where-Object { $_ -ne 0 } | ForEach-Object { [char]$_ }) -join "" } else { "" }
        Write-Host ("      厂商=" + $mfg + "  型号=" + $nm + "  序列号=" + $sn)
    }
} else {
    Write-Host "      仍读不到 EDID" -ForegroundColor Yellow
}

Write-Host ""
if ($allOk) {
    Write-Host "完成：监视器设备已恢复正常。" -ForegroundColor Green
    Write-Host "建议重启一次电脑，让显示子系统彻底重新加载。" -ForegroundColor Green
} else {
    Write-Host "部分设备仍未恢复，可在设备管理器手动启用：" -ForegroundColor Yellow
    Write-Host "  设备管理器 -> 监视器 -> 通用即插即用监视器 -> 右键 -> 启用设备"
}
Write-Host ""
Pause-IfNeeded
exit $(if ($allOk) { 0 } else { 1 })
