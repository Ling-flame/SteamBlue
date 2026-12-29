# SteamBlue

想让 Steam 好友看到你**在线**，又不想显示正在玩哪款游戏？在 Windows 托盘点一下 SteamBlue 就能隐藏游戏状态，再点一下恢复原来的设置。你仍然可以和好友聊天。

**[下载 Windows x64 免安装版](https://github.com/Ling-flame/SteamBlue/releases/latest/download/SteamBlue-Windows-x64.zip)**　·　[所有版本和校验文件](https://github.com/Ling-flame/SteamBlue/releases)　·　[完整使用说明](app/使用说明.txt)

> [!IMPORTANT]
> **中国大陆用户请先开启能访问 Steam 社区的代理、社区加速器或其他网络工具。** 商店能打开，社区仍可能连不上。先试试 [Steam 社区隐私页](https://steamcommunity.com/my/edit/settings)，能看到登录页或隐私设置才说明这条线路可用。请保持连接，直到恢复原设置完成。
>
> 只给浏览器装代理扩展时，SteamBlue 的独立登录窗口可能仍在直连。请让网络工具同时覆盖 WebView2，或使用下方的可选 Edge 模式。程序不会修改系统代理。

## 第一次使用

1. 下载上面的 **SteamBlue-Windows-x64.zip**，完整解压到任意文件夹。请保留同目录下的 DLL。GitHub 的 `Source code` 压缩包只供开发者编译。
2. 在 Steam「好友与聊天」里将自己设为**在线**，再双击 `SteamBlue.exe`。图标在任务栏右下角，找不到时展开隐藏图标。
3. 单击图标或按 **Ctrl + Alt + B**。第一次使用会打开 Steam 官方登录页，建议用 Steam 手机应用扫码。核对账号，确认开启。
4. 图标变蓝后再启动游戏。要恢复时，再按一次快捷键或单击图标。右键选择**恢复原设置并退出**也可以。

想先检查连接？右键选择「登录并检查当前设置」，这一项只读取权限。右键「设置快捷键」可录入新组合键、恢复默认或停用。

| 托盘颜色 | 含义 | 你可以做什么 |
| --- | --- | --- |
| 灰色 | 工具未开启 | 单击开启 |
| 紫色 | 正在处理 | 等待结果，右键可查看重试进度 |
| 蓝色 | 已从 Steam 回读确认游戏详情为私密 | 再次单击恢复 |
| 橙色 | 上一次操作未确认完成，本机还有恢复记录 | 确保网络可用，登录原账号后单击恢复 |

## 它改了什么？

Steam 把「正在玩什么」放在「游戏详情」这项隐私设置下。SteamBlue 先记下原值，再将游戏详情切到私密。关掉时会恢复之前的值。比如你原来选了「仅限好友」，恢复后依然是「仅限好友」。原本就是私密时，工具不会擅自改成公开。

**这个开关影响整个游戏库。** 开启期间，别人也看不到你的游戏列表、愿望单、成就和游戏时长。它不会清除记录，恢复后近期活动和时长可能重新可见。你自己仍可能看到游戏中状态。它无法强制离开、离线或隐身的账号一直显示在线，也不控制游戏内好友系统。

程序通过 Steam 社区网页完成操作，不注入游戏，不修改 Steam 客户端。托盘颜色表示上次核对的设置，不能替代好友端实时查看。

## 登录和隐私

**SteamBlue 没有开发者后台、统计或账号同步服务。** 它不会把账号资料、登录会话、快捷键或恢复文件上传给作者、GitHub 或分析平台。程序本身不读取或保存你的 Steam 明文密码。

登录和修改权限需要联网。扫码登录由 Steam 官方页面处理。程序通过 HTTPS 向 Steam 查询和提交隐私设置，请求会包含 Steam 账号标识、必要的会话信息及权限值。Steam 在其服务器保存账号的隐私设置。浏览器运行时和所用网络工具各自的数据处理规则仍然适用。

普通版的本地数据放在 `%LOCALAPPDATA%\SteamBlue\`，与程序文件夹分开。

| 本机文件 | 用途 |
| --- | --- |
| `WebProfile\` | WebView2 的独立浏览器配置，包含 Steam 登录会话 |
| `account.txt` | 已确认的 Steam ID |
| `restore.json` | 待恢复的 Steam ID、游戏详情和时长权限，恢复成功后删除 |
| `hotkey.txt` | 自定义快捷键 |

请勿把这个目录、登录二维码、Cookie 或令牌发到 Issues。卸载前先恢复并退出，再删除程序目录。确认无需恢复后，可以删除上述本地数据目录。

可选的 Edge 扩展沿用该浏览器的登录会话。它只在 Steam 社区设置页运行脚本，通过本机消息通道把账号 ID、权限值和操作结果交给托盘程序。普通版无需安装扩展。具体步骤见[使用说明](app/使用说明.txt)。

## 常见问题

- **程序打不开**　支持 Windows 10/11 x64。请确认已完整解压，并安装 [.NET Framework 4.8 或更新的 4.x 版本](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) 和 [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。无需安装开发工具。当前版本未做代码签名。
- **连接失败**　首次失败后每隔 2 秒重试，最多再试 5 次。可以右键停止后续重试。提交后断网时只回读核对，不会盲目重复提交。
- **断电或强制结束后还在隐藏**　Steam 上的设置会保留。重开程序，用原账号恢复。也可以在 [Steam 隐私设置](https://steamcommunity.com/my/edit/settings) 手动核对。请在正常关机前主动恢复，避免同时从多台设备改动同一项。
- **快捷键被占用**　换一组快捷键或直接单击托盘。新组合注册失败时，原快捷键仍然有效。

## 从源码构建

在 Windows x64 的 PowerShell 中运行 `.\build.ps1 -Test`。脚本使用系统自带的 .NET Framework 编译器，首次从 NuGet 获取固定版本的 WebView2 SDK 并校验 SHA-256。测试使用模拟 Steam 页面和临时配置，不要求登录。另可用 Node.js 运行 `node tests/edge.js` 检查扩展通信。

成品是 `dist\SteamBlue-Windows-x64.zip` 及同名的 `.sha256` 文件。发布包只包含构建脚本明确列出的程序、依赖和说明文件。可用 `Get-FileHash .\SteamBlue-Windows-x64.zip` 对照发布页提供的校验值。

核心逻辑见[隐私切换与恢复](src/Switch.cs)、[网页请求](app/Edge/bridge.js)、[连接重试](src/RetryBridge.cs)和[快捷键](src/Hotkeys.cs)。[WebView2 第三方许可](third-party/WebView2-LICENSE.txt)仅适用于微软组件。

SteamBlue 是独立的第三方工具，与 Valve 无隶属关系。Steam 网页结构或接口变化可能影响使用。
