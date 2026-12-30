param(
    [switch]$Reconfigure,
    [string]$Service = '_service_1',
    [string]$Profiles = 'Hohai University',
    [string]$Ssids = '',
    [string]$Adapters = ''
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$builtExe = Join-Path $projectRoot 'dist\CampusNetGuard.exe'
$builtBackgroundExe = Join-Path $projectRoot 'dist\CampusNetGuardBg.exe'
$builtConfigUi = Join-Path $projectRoot 'CampusNetGuardConfig.exe'
$installDir = Join-Path $env:ProgramData 'CampusNetGuard'
$installedExe = Join-Path $installDir 'CampusNetGuard.exe'
$installedBackgroundExe = Join-Path $installDir 'CampusNetGuardBg.exe'
$configPath = Join-Path $installDir 'config.json'
$taskName = 'CampusNetGuard'
$keepAliveTaskName = 'CampusNetGuardKeepAlive'
$wlanConnectTaskName = 'CampusNetGuardWlanConnect'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]$identity
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '请以管理员身份双击 install.cmd。'
}

if (-not (Test-Path -LiteralPath $builtExe) -or -not (Test-Path -LiteralPath $builtBackgroundExe) -or -not (Test-Path -LiteralPath $builtConfigUi)) {
    & (Join-Path $projectRoot 'build.ps1')
    if (-not (Test-Path -LiteralPath $builtExe) -or -not (Test-Path -LiteralPath $builtBackgroundExe) -or -not (Test-Path -LiteralPath $builtConfigUi)) { throw '未找到编译产物。' }
}

New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item -LiteralPath $builtExe -Destination $installedExe -Force
Copy-Item -LiteralPath $builtBackgroundExe -Destination $installedBackgroundExe -Force
$staleInstalledConfigUi = Join-Path $installDir 'CampusNetGuardConfig.exe'
if (Test-Path -LiteralPath $staleInstalledConfigUi) {
    Remove-Item -LiteralPath $staleInstalledConfigUi -Force
}

if ($Reconfigure -or -not (Test-Path -LiteralPath $configPath)) {
    $setupArgs = @(
        'setup'
        '--portal'
        'http://eportal.hhu.edu.cn/'
        '--service'
        $Service
        '--profiles'
        $Profiles
    )
    if (-not [string]::IsNullOrWhiteSpace($Ssids)) {
        $setupArgs += @('--ssids', $Ssids)
    }
    if (-not [string]::IsNullOrWhiteSpace($Adapters)) {
        $setupArgs += @('--adapters', $Adapters)
    }
    & $installedExe @setupArgs
    if ($LASTEXITCODE -ne 0) { throw '交互配置失败。' }
}

$aclArgs = @(
    $installDir
    '/inheritance:r'
    '/grant:r'
    'SYSTEM:(OI)(CI)F'
    'BUILTIN\Administrators:(OI)(CI)F'
)
& icacls.exe @aclArgs | Out-Null
if ($LASTEXITCODE -ne 0) { throw '设置安装目录权限失败。' }

$sid = $identity.User.Value
$escapableExe = [Security.SecurityElement]::Escape($installedBackgroundExe)
$escapedDir = [Security.SecurityElement]::Escape($installDir)
$taskXml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>CampusNetGuard installer</Author>
    <Description>校园网联网检测、租约/DNS 修复和自动认证</Description>
    <URI>\$taskName</URI>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$sid</UserId>
      <Delay>PT1S</Delay>
    </LogonTrigger>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Delay>PT1S</Delay>
      <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="Microsoft-Windows-NetworkProfile/Operational"&gt;&lt;Select Path="Microsoft-Windows-NetworkProfile/Operational"&gt;*[System[(EventID=10000)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    </EventTrigger>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Delay>PT0S</Delay>
      <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="System"&gt;&lt;Select Path="System"&gt;*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and (EventID=1)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$sid</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$escapableExe</Command>
      <Arguments>run --quiet</Arguments>
      <WorkingDirectory>$escapedDir</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
$taskXmlFile = Join-Path $installDir 'task.xml'
[IO.File]::WriteAllText($taskXmlFile, $taskXml, [Text.Encoding]::Unicode)

& schtasks.exe /Create /TN $taskName /XML $taskXmlFile /F | Out-Null
$createExit = $LASTEXITCODE
Remove-Item -LiteralPath $taskXmlFile -Force -ErrorAction SilentlyContinue
if ($createExit -ne 0) { throw "注册计划任务失败，退出码：$createExit" }

$keepAliveTaskXml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>CampusNetGuard installer</Author>
    <Description>每 3 分钟发送轻量校园网保活请求，认证失效时立即执行完整认证</Description>
    <URI>\$keepAliveTaskName</URI>
  </RegistrationInfo>
  <Triggers>
    <TimeTrigger>
      <Repetition>
        <Interval>PT3M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
      <StartBoundary>2026-01-01T00:00:00</StartBoundary>
      <Enabled>true</Enabled>
    </TimeTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$sid</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$escapableExe</Command>
      <Arguments>keepalive --quiet</Arguments>
      <WorkingDirectory>$escapedDir</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
$keepAliveTaskXmlFile = Join-Path $installDir 'keepalive-task.xml'
[IO.File]::WriteAllText($keepAliveTaskXmlFile, $keepAliveTaskXml, [Text.Encoding]::Unicode)
& schtasks.exe /Create /TN $keepAliveTaskName /XML $keepAliveTaskXmlFile /F | Out-Null
$createKeepAliveExit = $LASTEXITCODE
Remove-Item -LiteralPath $keepAliveTaskXmlFile -Force -ErrorAction SilentlyContinue
if ($createKeepAliveExit -ne 0) { throw "注册保活计划任务失败，退出码：$createKeepAliveExit" }

$wlanConnectTaskXml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>CampusNetGuard installer</Author>
    <Description>无线网卡连接成功后立即提前检查校园门户并认证，赶在 Windows 热点登录浏览器之前完成</Description>
    <URI>\$wlanConnectTaskName</URI>
  </RegistrationInfo>
  <Triggers>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Delay>PT0S</Delay>
      <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="Microsoft-Windows-WLAN-AutoConfig/Operational"&gt;&lt;Select Path="Microsoft-Windows-WLAN-AutoConfig/Operational"&gt;*[System[(EventID=8001)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$sid</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$escapableExe</Command>
      <Arguments>early-auth --quiet</Arguments>
      <WorkingDirectory>$escapedDir</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
$wlanConnectTaskXmlFile = Join-Path $installDir 'wlan-connect-task.xml'
[IO.File]::WriteAllText($wlanConnectTaskXmlFile, $wlanConnectTaskXml, [Text.Encoding]::Unicode)
& schtasks.exe /Create /TN $wlanConnectTaskName /XML $wlanConnectTaskXmlFile /F | Out-Null
$createWlanExit = $LASTEXITCODE
Remove-Item -LiteralPath $wlanConnectTaskXmlFile -Force -ErrorAction SilentlyContinue
if ($createWlanExit -ne 0) { throw "注册无线提前认证任务失败，退出码：$createWlanExit" }

$nlaKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\NlaSvc\Parameters\Internet'
$ncsPolicyKey = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\NetworkConnectivityStatusIndicator'
$policyBackupPath = Join-Path $installDir 'network-policy-backup.json'
$nlaItem = Get-Item -LiteralPath $nlaKey -ErrorAction Stop
$passiveExists = $nlaItem.Property -contains 'PassivePollPeriod'
$passiveValue = if ($passiveExists) {
    [int](Get-ItemProperty -LiteralPath $nlaKey -Name 'PassivePollPeriod' -ErrorAction Stop).PassivePollPeriod
} else {
    15
}
if (-not (Test-Path -LiteralPath $policyBackupPath)) {
    $activeExists = $nlaItem.Property -contains 'EnableActiveProbing'
    $activeValue = if ($activeExists) {
        [int](Get-ItemProperty -LiteralPath $nlaKey -Name 'EnableActiveProbing' -ErrorAction Stop).EnableActiveProbing
    } else {
        1
    }
    $policyKeyExisted = Test-Path -LiteralPath $ncsPolicyKey
    $policyItem = if ($policyKeyExisted) { Get-Item -LiteralPath $ncsPolicyKey -ErrorAction Stop } else { $null }
    $noProbeExists = $policyItem -and ($policyItem.Property -contains 'NoActiveProbe')
    $noProbeValue = if ($noProbeExists) {
        [int](Get-ItemProperty -LiteralPath $ncsPolicyKey -Name 'NoActiveProbe' -ErrorAction Stop).NoActiveProbe
    } else {
        0
    }
    $backup = [pscustomobject]@{
        ActiveProbingExists = $activeExists
        ActiveProbingValue = $activeValue
        PassivePollPeriodExists = $passiveExists
        PassivePollPeriodValue = $passiveValue
        NcsPolicyKeyExisted = $policyKeyExisted
        NoActiveProbeExists = $noProbeExists
        NoActiveProbeValue = $noProbeValue
    }
    [IO.File]::WriteAllText($policyBackupPath, ($backup | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
}
else {
    $backup = Get-Content -LiteralPath $policyBackupPath -Raw | ConvertFrom-Json
    if (-not ($backup.PSObject.Properties.Name -contains 'PassivePollPeriodExists')) {
        $backup | Add-Member -NotePropertyName 'PassivePollPeriodExists' -NotePropertyValue $passiveExists -Force
        $backup | Add-Member -NotePropertyName 'PassivePollPeriodValue' -NotePropertyValue $passiveValue -Force
        [IO.File]::WriteAllText($policyBackupPath, ($backup | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    }
}
$normalPassivePeriod = if ($backup.PSObject.Properties.Name -contains 'PassivePollPeriodValue') {
    [int]$backup.PassivePollPeriodValue
} else {
    $passiveValue
}
New-ItemProperty -LiteralPath $nlaKey -Name 'EnableActiveProbing' -PropertyType DWord -Value 0 -Force | Out-Null
New-ItemProperty -LiteralPath $nlaKey -Name 'PassivePollPeriod' -PropertyType DWord -Value $normalPassivePeriod -Force | Out-Null
if (-not (Test-Path -LiteralPath $ncsPolicyKey)) { New-Item -Path $ncsPolicyKey -Force | Out-Null }
New-ItemProperty -LiteralPath $ncsPolicyKey -Name 'NoActiveProbe' -PropertyType DWord -Value 1 -Force | Out-Null
Write-Host "已关闭 Windows NCSI 主动探测以防止浏览器弹出；平时 PassivePollPeriod 保持原值 $normalPassivePeriod 秒，仅登录/切网/唤醒执行期间临时设为 1 秒，结束后恢复。"

Write-Host '安装完成。'
Write-Host "控制台程序：$installedExe"
Write-Host "后台程序：$installedBackgroundExe"
Write-Host "配置器（工程目录）：$builtConfigUi"
Write-Host "配置：$configPath"
Write-Host "日志：$(Join-Path $installDir 'logs\guard.log')"
Write-Host "完整检查任务：$taskName（登录后 + 校园网络切换 + 睡眠恢复后）"
Write-Host "轻量保活任务：$keepAliveTaskName（每 3 分钟）"
Write-Host "无线提前认证任务：$wlanConnectTaskName（WLAN 连接成功后立即）"
Write-Host '可执行 Start-ScheduledTask -TaskName CampusNetGuard 立即测试，或运行：'
Write-Host "  `"$installedExe`" diagnose"
