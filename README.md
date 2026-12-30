# CampusNetGuard

> **重要说明：本项目针对河海大学校园网认证系统（ePortal，<http://eportal.hhu.edu.cn/>）开发。**
> 本项目是第三方工具，不是河海大学官方软件，不代表学校发布、认可或提供支持。

这是一款面向河海大学 ePortal 的 Windows 校园网自动认证工具，不使用 Chrome/ChromeDriver，而是直接识别并调用认证接口。工具提供后台自动认证、断线保活、DNS 与 DHCP 异常修复、校园网 IPv6 自动管理和图形配置器，**主要服务于无法使用学校无感认证的有线接入设备**；无线接入作为备用支持保留。

- 公开仓库：<https://github.com/CosmoYeh/HHU-campus-net-guard>
- 最新压缩包：<https://github.com/CosmoYeh/HHU-campus-net-guard/releases/latest>

## 无线接入优先使用学校无感认证

如果电脑通过**河海大学校园无线网**接入，请优先启用学校提供的自动无感认证，无线接入通常不需要安装本工具。建议按以下顺序设置：

1. 在 Windows 的“设置 → 网络和 Internet → WLAN → Hohai University”中，将无线网卡的“随机硬件地址”或“专用地址”关闭，改为 **“使用设备 MAC 地址”**（不同 Windows 版本的选项名称可能略有差异）。
2. 登录河海大学校园网认证管理或自助服务后台，开启 **“自动无感认证”**（页面也可能显示为“无感知认证”或“自动登录”，以学校实际页面名称为准）。
3. 重新连接校园无线网。学校系统识别到固定的设备 MAC 地址和已开启的无感认证后，即可自动完成认证。

无线接入仍保留在本工具的支持范围内，但仅作为无法启用学校无感认证时的备用方案。

## 给其他电脑使用：完整步骤

适用于 64 位 Windows 10/11。每台电脑都需要输入使用者自己的校园网账号和密码。

1. 从 GitHub Releases 下载 `HHU-campus-net-guard.zip` 并解压。
2. 进入解压后的 `HHU-campus-net-guard` 文件夹。
3. 双击 **`install.cmd`**。
4. Windows 弹出管理员权限提示时点击“是”。
5. 在自动打开的黑色窗口中输入自己的账号和密码。
6. 看到“安装完成”后按任意键关闭窗口。之后不需要手动启动任何程序。

### 安装时窗口会询问什么

| 提示 | 怎么填写 |
| --- | --- |
| 校园网账号 | 必填，填写使用者自己的河海大学校园网账号。 |
| 校园 Wi-Fi SSID | 可选。只用有线或 Windows 网络名已经是 `Hohai University` 时可留空；使用校园 Wi-Fi 时也可填写实际 SSID。 |
| 额外网卡匹配词 | 通常直接按回车留空。 |
| 校园网密码 | 必填，输入时只显示 `*`。 |
| 再次输入密码 | 填写相同密码。 |

安装程序默认使用：

- 认证入口：`http://eportal.hhu.edu.cn/`
- 运营商：中国移动 `_service_1`
- 校园网 Windows 配置名：`Hohai University`

因此，同为中国移动出口的河海大学用户只需安装并输入自己的账号密码。

如果使用者选择的是校园网、中国电信或中国联通，或者认证入口、网络配置名不同，请在安装后按下一节修改配置；不需要重新安装。

## 修改账号、密码或运营商

修改配置**不使用命令行**，也不需要重新安装。

1. 进入解压后的 `HHU-campus-net-guard` 文件夹。
2. 双击 **`CampusNetGuardConfig.exe`**。
3. 在 Windows 管理员权限提示中点击“是”。
4. 修改对应字段。
5. 点击 **“保存配置”**，看到“保存成功”即可。

配置窗口字段说明：

| 字段 | 说明 |
| --- | --- |
| 认证入口 URL | 默认是 `http://eportal.hhu.edu.cn/`。同校不需要修改；换到使用其他 ePortal 地址的校区时再修改。 |
| 运营商 / 出口 | 选择校园网 `_service_0`、中国移动 `_service_1`、中国电信 `_service_2` 或中国联通 `_service_3`。 |
| 校园网配置名 | 默认 `Hohai University`。这是 Windows“网络和 Internet → 网络属性”中显示的网络配置名。 |
| 校园 Wi-Fi SSID | 可选，多个 SSID 用逗号分隔。只按页面默认网络名识别时可以留空。 |
| 校园网账号 | 修改为新账号。 |
| 新密码 | 密码不变时留空；要改密码时填写新密码。 |
| 确认新密码 | 改密码时再次输入相同的新密码；不改密码时留空。 |
| IPv6 设置 | 默认勾选：识别为 `Hohai University` 时禁用当前活动校园网网卡的 IPv6，避免不完整的 IPv6 出口导致部分软件异常。 |

保存后立即写入配置。下一次定时检查、网络切换或系统唤醒时，后台程序会自动使用新配置，不需要重启电脑或重新安装。

配置器只放在工程文件夹内，不创建桌面或开始菜单快捷方式，也不复制到其他目录。

## 卸载

1. 进入解压后的 `HHU-campus-net-guard` 文件夹。
2. 双击 **`uninstall.cmd`**。
3. 在管理员权限提示中点击“是”。
4. 等待显示清理完成。

卸载程序会删除：

- `CampusNetGuard` 完整检查任务、`CampusNetGuardKeepAlive` 保活任务、`CampusNetGuardWlanConnect` 无线提前认证任务及全部触发器；
- 正在运行的后台程序；
- `C:\ProgramData\CampusNetGuard` 中的程序、账号密码配置、状态和日志；
- 程序曾经创建过的旧快捷方式；
- 如果程序禁用过某块网卡的 IPv6，会恢复该网卡 IPv6；
- 如果程序修改过 DNS，会把对应网卡恢复为 DHCP 下发 DNS。

卸载默认不保留日志。解压后的 `HHU-campus-net-guard` 工程文件夹会保留，以便以后重新安装；如连安装文件也不需要，卸载成功后手动删除该文件夹即可。

## 自动运行方式

后台任务使用无控制台窗口的 `CampusNetGuardBg.exe`，游戏或全屏应用运行时不会弹出命令框。

- 登录 Windows 后延迟 1 秒检查；
- 活动网卡连接 `Hohai University` 后约 1 秒触发检查，给 Windows 网络配置、SSID 和 DHCP 留出稳定缓冲；程序内部仍会等待 IPv4 就绪，再进入快速认证；
- 系统从睡眠/休眠恢复后立即触发检查，已处于校园网状态时优先走无 PowerShell 的快速认证路径；
- 从校园有线切换到匹配的校园 Wi‑Fi SSID 时，快速认证与 IPv6 后台线程并发开始；IPv6 线程会先禁用新校园网网卡 IPv6，保证当前链路，再恢复旧网卡 IPv6；热点 SSID 不匹配时不会进入快速认证；
- 从其他网络切换到校园网时自动触发；
- 独立的 `CampusNetGuardKeepAlive` 任务每 3 分钟发送一次轻量保活请求，防止校园网因空闲自动断开认证；
- 独立的 `CampusNetGuardWlanConnect` 任务监听 WLAN 连接成功事件（Event ID 8001），在 Windows 弹出热点登录浏览器之前尽早等待 DHCP 并开始认证；原 NetworkProfile 1 秒触发器保留为稳定兜底；
- 安装期间会关闭 Windows NCSI 主动探测，防止系统在校园 Wi-Fi 刚关联时自动打开热点登录浏览器。正常使用时 `PassivePollPeriod` 保持系统原值（通常 15 秒），不会长期高频轮询；仅在登录、切网、唤醒、认证失败修复等完整任务运行期间临时设为 1 秒，任务完成后约 1 秒恢复原值。每 3 分钟轻量保活不会改变该周期。卸载时恢复安装前记录的原始注册表值。此设置可能让 Windows 自带网络状态提示更保守，但不影响本工具自己的联网检测、浏览器或桌面应用；
- 轻量保活正常时只发送很小的 HTTP 请求，不启动 PowerShell、不写成功日志、不修改 IPv6、DNS 或租约；只有发现掉线或重定向到认证页时才调用完整认证；
- 原来的 30 分钟完整定时检查已移除，避免重复执行；
- 计划任务本身不主动唤醒电脑，也不修改热点或其他非校园网络的租约。

程序会同时检查 IPv4、DNS 解析、HTTP/HTTPS 联网和校园认证状态。检测到校园认证页后直接登录；只有旧租约、地址或 DNS 异常时才执行 `release → flushdns → renew` 或 DNS 恢复操作。

## 安全说明

- 工程包和 Release ZIP 不包含使用者的账号、密码、密文、状态或日志。
- 密码使用 Windows DPAPI 在本机加密保存；配置文件、命令行和日志均不保存明文密码。
- 配置文件只写入当前电脑的 `C:\ProgramData\CampusNetGuard`，不会上传到 GitHub 或其他服务器。
- 程序只会把校园网凭据提交到配置的校园认证入口，不包含遥测或第三方上传服务。
- 校园门户本身使用 HTTP，传输安全性取决于学校网络；这是学校认证系统本身的限制。

## 开源许可

本项目采用 [MIT License](LICENSE) 发布。

## 高级命令行（普通使用者不需要）

安装后可以只读检查：

```powershell
& "$env:ProgramData\CampusNetGuard\CampusNetGuard.exe" diagnose
& "$env:ProgramData\CampusNetGuard\CampusNetGuard.exe" status
```

立即运行一次后台任务：

```powershell
Start-ScheduledTask -TaskName CampusNetGuard
```

查看日志：

```powershell
Get-Content "$env:ProgramData\CampusNetGuard\logs\guard.log" -Tail 50
```

从源码重新构建：

```powershell
.\build.ps1
```

手动运行内部部署或卸载脚本：

```powershell
.\deploy-core.ps1
.\remove-core.ps1
```

日常使用只需双击 `install.cmd`、`CampusNetGuardConfig.exe` 和 `uninstall.cmd`，不需要运行这些内部脚本。
