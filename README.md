# 联机织忆圣所 · LoomCoop 0.4.0

在《空洞骑士：丝之歌》的织忆圣所中，与 Steam 好友一起挑战雕像 Boss 和门内连战。整合适配由本仓库维护，原始模组归各自作者所有。

## 原作与重要贡献

**织忆圣所由 [passionsugar](https://github.com/passionsugar) 和原项目贡献者创作。** 原作项目为 [silksong-godhome](https://github.com/passionsugar/silksong-godhome)，本整合包使用 [0.28.4](https://github.com/passionsugar/silksong-godhome/releases/tag/v0.28.4)。

passionsugar 还在本仓库的 [PR #1](https://github.com/Drmao123/silksong-loom-coop/pull/1) 中贡献了 0.28.4 适配、掉线后继续战斗及连战归队功能。对应源码采用 [MPL 2.0](LICENSES/Godhome-MPL-2.0.txt)，原作者的完整许可说明见 [Godhome-NOTICE](LICENSES/Godhome-NOTICE.md)。

联机基础模组由 [XvX](https://space.bilibili.com/595413732) 创作，见 [原发布页](https://www.nexusmods.com/hollowknightsilksong/mods/90?tab=description)。各组件的许可和素材说明见 [第三方声明](THIRD-PARTY-NOTICES.md)。

## 一键安装

1. 在 GitHub 页面点击 **Code → Download ZIP**，完整解压到游戏目录以外的普通文件夹。不要在压缩包内直接运行。
2. 保存进度并关闭所有《丝之歌》进程。
3. 双击解压目录中的 **Install.bat**。脚本会自动查找 Steam 丝之歌，校验游戏版本与模组文件，先把存档和原模组环境备份到本目录的 **Backups**，再安装或升级。
4. 安装成功后从 Steam 启动。进入多人模式，在世界栏下排选择 **新建圣所**，再选择人物开始游戏。普通世界仍使用 **新建**。
5. 多人游玩时请所有人使用相同的 **0.4.0**，创建或加入同一房间，进入大厅后开始挑战。单人也可以直接进入圣所世界。

**无需预先安装 BepInEx、织忆圣所或 XvX 联机模组。** 安装器会从仓库内校验过的分卷中解出所需组件。请保留整个解压目录，尤其是 `distribution` 和 `Backups`。

如果找不到游戏，按提示在 Steam 中打开 **丝之歌 → 属性 → 已安装文件 → 浏览**，粘贴实际游戏目录。脚本只接受 Steam 清单中 App ID 为 1030300、文件齐全且版本校验通过的本体目录。Wallpaper Engine 备份等同名目录会被排除。版本不匹配时请停止安装并保留报错。

## 安装与存档安全

- 已有 XvX 人物和世界会从备份快照迁移到整合目录。只复制缺失的有效数据，已有同 ID 的不同内容会保留目标，并在 `Backups/本次备份/migration-report.json` 记录冲突。
- 升级已安装的 0.3.9.1 或 0.3.9.2 会保留现有配置、世界和原始卸载备份。重复安装会校验、备份并补齐缺失旧数据。
- 运行 **Uninstall.bat** 会归档整合环境并恢复首次安装前的加载器和模组。当前存档和整合世界保留，旧存档不会覆盖新进度。
- 请保留首次安装生成的 **Backups**。转发给别人时请分享原始下载内容，避免把自己的备份和存档一并发出去。
- 安装器支持 Windows Steam 版与本包校验通过的游戏构建。其他版本和修改过的本体不保证兼容。

## 使用提示

- 房主在多人模式建房，队友加入后进入圣所大厅。走到雕像前互动，选择难度开战。左侧门用于连战。
- 房间设置中的 Boss 血量加成按每名额外参战者计算，下一场生效。人数受联机模组及游戏实际性能限制。高人数的实机兼容性仍需验证。
- 房间内所有玩家应使用相同版本。战斗异常时先记录两端现象，再保留 `BepInEx/LogOutput.log` 和游戏 `Player.log` 供排查。分享日志前请检查并移除私人信息。

## 掉线与重连

- **队友掉线不再取消已经开打的战斗。** 其余玩家继续，当前 Boss 血量不变。还在第一场的就绪或加载阶段时掉线，仍会取消并返回大厅，重新选择即可。
- **连战中掉线的队友可以归队。** 重新进入房间并回到圣所大厅后，等当前这场打完，下一场 Boss 开始时自动加入。归队者满状态入场。休息点不接人，会等到下一场 Boss。
- 不支持打到一半插入当前这场。单挑雕像时掉线的队友，请在大厅等下一次挑战。
- 每场 Boss 血量按该场实际参战人数计算。连战通关记录照常计入。有人在分出胜负前掉线的那一场按受过伤处理，整轮不计无伤。
- 同一名队友连续两次归队加载失败后，本轮不再等待。连战开始后新加入房间的玩家仍需等下一轮。
- **房主掉线仍会结束本场或本轮。** Boss、连战进度和记录都由房主保存，无法转移给队友。

## 验证情况

已使用本机 Steam 游戏程序集重新编译适配插件，570 项离线检查通过。Windows PowerShell 5.1 下的模拟安装、从 0.3.9.2 升级、旧人物迁移和卸载检查通过。多人联机和掉线归队仍需实机验证。

## 原作者、许可与致谢

- **织忆圣所 / The Loom of Recollection** 由 **passionsugar** 创作。[原仓库](https://github.com/passionsugar/silksong-godhome) · [原版教程](https://www.bilibili.com/video/BV1a7Ucz8ESx/) · [原仓库许可证](https://github.com/passionsugar/silksong-godhome/blob/main/LICENSE)。本包使用未改动的 0.28.4 官方发布文件。该版本起采用 MPL 2.0 许可，全文见 [Godhome-MPL-2.0.txt](LICENSES/Godhome-MPL-2.0.txt)，作者的许可说明与旧版 MIT 声明见 [Godhome-NOTICE.md](LICENSES/Godhome-NOTICE.md)。对应源码见 [v0.28.4](https://github.com/passionsugar/silksong-godhome/tree/v0.28.4)。
- **Silksong Steam multiplayer mod / XvX 联机模组** 由 **XvX** 创作。[原发布页](https://www.nexusmods.com/hollowknightsilksong/mods/90?tab=description) · [作者主页](https://space.bilibili.com/595413732)。本包使用未改动的 0.17.1 原版文件。作者要求署名并禁止出售其素材，具体以原发布页为准。
- **BepInEx 5.4.23.3** 及其依赖来自 [BepInEx](https://github.com/BepInEx/BepInEx)。加载器和其他组件各有自己的许可证，见 [第三方声明](THIRD-PARTY-NOTICES.md)。
- 本仓库的适配源码和安装脚本使用 [MIT 许可证](LICENSE)。第三方文件仍适用各自的许可和发布条件。适配插件通过运行时 Harmony 补丁与原模组协作，不修改其磁盘上的原版 DLL。原作者未对本适配版提供官方支持。

本项目为非官方同人模组，与 Team Cherry 无关。本仓库不另外提取或分发游戏本体与原声音乐。XvX 原版附带的皮肤资源遵循其原发布页的条件。可选的前作内容由原模组在用户本机读取。

## 开发与构建

需要 Windows、.NET 10 SDK 和上述版本的 Steam 游戏。先运行 `Expand-Payload.ps1` 解出依赖，再从仓库根目录运行以下命令。将游戏路径换成自己的实际目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Expand-Payload.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Prepare-References.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong'
dotnet build .\src\Plugin\Plugin.csproj -c Release
dotnet run --project .\tests\Tests.csproj -c Release
```

本地引用保存在已忽略的 `.refs`，不会进入仓库。构建结果位于各项目的 `bin/Release`。游戏程序集仅从本机合法安装中读取，请勿提交。分卷清单 `distribution/parts.json` 和 `payload-sha256.json` 用于安装前校验。
