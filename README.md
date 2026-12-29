# CampusNetGuard

> **重要说明：本项目针对河海大学校园网认证系统（ePortal，<http://eportal.hhu.edu.cn/>）开发。**
> 本项目是第三方工具，不是河海大学官方软件，不代表学校发布、认可或提供支持。

面向河海大学 ePortal 的 Windows 校园网守护程序。它不使用 Chrome/ChromeDriver，直接识别并调用认证接口。

公开仓库：<https://github.com/CosmoYeh/HHU-campus-net-guard>  
打包下载：<https://github.com/CosmoYeh/HHU-campus-net-guard/releases/latest>

## 功能

- 后台计划任务使用无控制台窗口的 `CampusNetGuardBg.exe`，玩游戏或全屏应用时不会弹出命令框。
- 提供图形配置器 `CampusNetGuardConfig.exe`，直接放在工程根目录，不安装到系统其他位置，也不创建桌面或开始菜单快捷方式；可修改账号、密码、运营商、认证地址、网络配置名和 IPv6 设置。
- 登录 Windows 后延迟 1 秒启动；计划任务每 30 分钟检查一次，并在网卡连接校园网约 2 秒后立即触发。
- 系统从睡眠恢复后延迟 2 秒触发一次；任务本身不主动唤醒电脑，唤醒仍由用户的定时任务控制。
- 发现认证跳转页后跳过无用的 TCP 探测并直接登录，只有旧租约、地址或 DNS 异常时才执行释放/续租。
- 只在识别为校园网时操作网卡。识别依据为 Windows 网络配置文件 `Hohai University`、指定的 Wi-Fi SSID 或网卡匹配词；热点网络不会被释放租约。
- 从热点切换到校园网、地址无效或初次检查失败时，对校园网网卡执行 `release → flushdns → renew`，处理旧租约。
- 同时检查 IP 连通性、系统 DNS 解析（默认包含 `www.douyin.com` 和 `www.baidu.com`）和 HTTP/HTTPS 联网。
- DNS 失败时依次执行刷新缓存、续租、把网卡 DNS 恢复为 DHCP 下发值；仍失败时才使用备用公共 DNS。
- 无论通过有线还是无线连接，只要活动网络配置文件识别为 `Hohai University`，就自动禁用实际承载该网络的那块网卡（例如 `以太网 3` 或 `WLAN`）的 IPv6 绑定；切换到热点或其他网络时立即恢复原网卡 IPv6，卸载时也会恢复。
- 直接读取认证页面，自动识别是否启用站内 RSA 加密，不依赖固定公钥或浏览器组件。
- 密码通过 Windows DPAPI（本机范围）加密，配置文件、命令行和日志均不保存明文密码。

## 安装

1. 直接双击工程目录中的 `install.cmd`，在 UAC 提示中点击“是”。它会自动以管理员权限调用内部脚本 `deploy-core.ps1`，不需要手动打开 PowerShell。
2. 也可以手动在管理员 PowerShell 中运行：

   ```powershell
   .\deploy-core.ps1 -Ssids '校园 Wi-Fi 的 SSID'
   ```

   默认使用中国移动出口 `-Service _service_1`；如使用校园网、电信或联通，可分别改为 `_service_0`、`_service_2`、`_service_3`。
3. 按提示在终端里输入账号和密码。密码输入时显示为 `*`，不要通过聊天或命令行参数传递。

以后需要修改账号、密码或运营商时，进入解压后的工程目录 `HHU-campus-net-guard`，直接双击 `CampusNetGuardConfig.exe`，不需要使用命令行。配置器中的“新密码”留空会保留原密码，只有需要改密时才填写。

安装后可用以下命令检查：

```powershell
& "$env:ProgramData\CampusNetGuard\CampusNetGuard.exe" diagnose
& "$env:ProgramData\CampusNetGuard\CampusNetGuard.exe" status
Start-ScheduledTask -TaskName CampusNetGuard
```

日志位于 `C:\ProgramData\CampusNetGuard\logs\guard.log`。

## 常用操作

```powershell
# 立即执行一次完整检查/认证
Start-ScheduledTask -TaskName CampusNetGuard

# 只对校园网网卡执行续租并恢复 DHCP DNS
& "$env:ProgramData\CampusNetGuard\CampusNetGuard.exe" reset-network

# 修改账号、密码、SSID 或出口
.\deploy-core.ps1 -Reconfigure -Ssids '校园 Wi-Fi 的 SSID'

# 卸载计划任务和程序（保留日志）
.\remove-core.ps1 -KeepLogs

# 完全卸载
.\remove-core.ps1
```

也可以直接在工程目录双击 `uninstall.cmd`。它会自动请求管理员权限，并完全删除计划任务、安装目录、配置、状态、日志和后台程序；如果程序曾禁用 IPv6 或调整 DNS，会先恢复对应网卡设置。工程目录本身会保留，方便以后重新部署；如需连安装包也不再保留，可在移除成功后手动删除整个 `HHU-campus-net-guard` 文件夹。

## 注意

- 校园认证入口和登录页使用 HTTP，传输安全性取决于校园网本身。本程序不会把密码发送到配置的校园认证地址之外的服务器。
- 程序不会改写 Wi-Fi 密码、Windows 网络配置文件或代理设置；它只会在已识别的校园网网卡上续租、刷新 DNS 缓存并恢复 DNS 获取方式。
- 若校园网更换认证系统或加密方式，运行 `diagnose` 后查看日志中的页面识别信息，再更新程序。
