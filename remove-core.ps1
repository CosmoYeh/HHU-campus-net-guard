param(
    [switch]$KeepLogs
)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]$identity
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '请以管理员身份双击 uninstall.cmd。'
}

$installDir = Join-Path $env:ProgramData 'CampusNetGuard'
$taskNames = @('CampusNetGuard', 'CampusNetGuardKeepAlive', 'CampusNetGuardWlanConnect')
foreach ($taskName in $taskNames) {
    & schtasks.exe /End /TN $taskName 2>$null | Out-Null
    & schtasks.exe /Delete /TN $taskName /F 2>$null | Out-Null
}
Get-Process -Name 'CampusNetGuard','CampusNetGuardBg' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$shortcutPaths = @()
$desktop = [Environment]::GetFolderPath('Desktop')
$programs = [Environment]::GetFolderPath('Programs')
if (-not [string]::IsNullOrWhiteSpace($desktop)) { $shortcutPaths += (Join-Path $desktop '校园网认证配置.lnk') }
if (-not [string]::IsNullOrWhiteSpace($programs)) { $shortcutPaths += (Join-Path $programs 'CampusNetGuard 配置.lnk') }
foreach ($shortcutPath in $shortcutPaths) {
    if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -Force -ErrorAction SilentlyContinue }
}

$statePath = Join-Path $installDir 'state.json'
if (Test-Path -LiteralPath $statePath) {
    try {
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        if ($state.DnsManagedAdapterName) {
            & netsh.exe interface ipv4 set dnsservers "name=$($state.DnsManagedAdapterName)" source=dhcp | Out-Null
            & netsh.exe interface ipv6 set dnsservers "name=$($state.DnsManagedAdapterName)" source=dhcp | Out-Null
            & ipconfig.exe /flushdns | Out-Null
            Write-Host "已恢复网卡 DNS 为 DHCP：$($state.DnsManagedAdapterName)"
        }
        if ($state.DisabledIpv6AdapterName) {
            $binding = Get-NetAdapterBinding -Name $state.DisabledIpv6AdapterName -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue
            if ($binding -and -not $binding.Enabled) {
                Enable-NetAdapterBinding -Name $state.DisabledIpv6AdapterName -ComponentID ms_tcpip6 -Confirm:$false -ErrorAction Stop
                Write-Host "已恢复网卡 IPv6：$($state.DisabledIpv6AdapterName)"
            }
        }
        if ($state.PendingIpv6RestoreAdapterName) {
            $binding = Get-NetAdapterBinding -Name $state.PendingIpv6RestoreAdapterName -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue
            if ($binding -and -not $binding.Enabled) {
                Enable-NetAdapterBinding -Name $state.PendingIpv6RestoreAdapterName -ComponentID ms_tcpip6 -Confirm:$false -ErrorAction Stop
                Write-Host "已恢复待处理网卡 IPv6：$($state.PendingIpv6RestoreAdapterName)"
            }
        }
    }
    catch {
        Write-Warning "恢复网卡设置失败，请手动检查：$($_.Exception.Message)"
    }
}

$policyBackupPath = Join-Path $installDir 'network-policy-backup.json'
if (Test-Path -LiteralPath $policyBackupPath) {
    try {
        $backup = Get-Content -LiteralPath $policyBackupPath -Raw | ConvertFrom-Json
        $nlaKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\NlaSvc\Parameters\Internet'
        $ncsPolicyKey = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\NetworkConnectivityStatusIndicator'
        if ($backup.ActiveProbingExists) {
            Set-ItemProperty -LiteralPath $nlaKey -Name 'EnableActiveProbing' -Value ([int]$backup.ActiveProbingValue) -ErrorAction Stop
        } else {
            Remove-ItemProperty -LiteralPath $nlaKey -Name 'EnableActiveProbing' -ErrorAction SilentlyContinue
        }
        if ($backup.PSObject.Properties.Name -contains 'PassivePollPeriodExists') {
            if ($backup.PassivePollPeriodExists) {
                Set-ItemProperty -LiteralPath $nlaKey -Name 'PassivePollPeriod' -Value ([int]$backup.PassivePollPeriodValue) -ErrorAction Stop
            } else {
                Remove-ItemProperty -LiteralPath $nlaKey -Name 'PassivePollPeriod' -ErrorAction SilentlyContinue
            }
        }
        if ($backup.NoActiveProbeExists) {
            Set-ItemProperty -LiteralPath $ncsPolicyKey -Name 'NoActiveProbe' -Value ([int]$backup.NoActiveProbeValue) -ErrorAction Stop
        } else {
            Remove-ItemProperty -LiteralPath $ncsPolicyKey -Name 'NoActiveProbe' -ErrorAction SilentlyContinue
            if (-not $backup.NcsPolicyKeyExisted -and (Test-Path -LiteralPath $ncsPolicyKey)) {
                $policyItem = Get-Item -LiteralPath $ncsPolicyKey -ErrorAction SilentlyContinue
                $children = @(Get-ChildItem -LiteralPath $ncsPolicyKey -ErrorAction SilentlyContinue)
                if ($policyItem -and $policyItem.Property.Count -eq 0 -and $children.Count -eq 0) {
                    Remove-Item -LiteralPath $ncsPolicyKey -Force -ErrorAction SilentlyContinue
                }
            }
        }
        Write-Host '已恢复安装前的 Windows NCSI/热点提示策略。'
    }
    catch {
        Write-Warning "恢复 Windows NCSI 策略失败，请手动检查：$($_.Exception.Message)"
    }
}

if (Test-Path -LiteralPath $installDir) {
    if ($KeepLogs) {
        Get-ChildItem -LiteralPath $installDir -Force | Where-Object { $_.Name -ne 'logs' } | Remove-Item -Recurse -Force
        Write-Host "已删除程序和计划任务，保留日志目录：$(Join-Path $installDir 'logs')"
    }
    else {
        Remove-Item -LiteralPath $installDir -Recurse -Force
        Write-Host "已删除计划任务和安装目录：$installDir"
    }
}
else {
    Write-Host '未发现安装目录；计划任务已尝试移除。'
}
