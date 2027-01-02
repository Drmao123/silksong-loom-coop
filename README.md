# 联机织忆圣所 · LoomCoop 0.4.6

在《空洞骑士：丝之歌》的织忆圣所中，与 Steam 好友一起挑战雕像 Boss 和门内连战。整合适配由本仓库维护，各原始模组归各自作者所有。

## 下载与安装

1. 前往 [0.4.5 完整版 Release](https://github.com/Drmao123/silksong-loom-coop/releases/tag/v0.4.5)，下载 **LoomCoop-0.4.5-Steam-Complete.zip**。
2. 完整解压到游戏目录之外的普通文件夹，保存进度并关闭《丝之歌》，双击 **Install.bat**。
3. 安装器自动查找 Steam 本体，校验游戏和模组文件，将存档与旧模组环境备份到解压目录的 `Backups`。原联机人物和世界仅迁移缺失项，同 ID 冲突保留已有数据并记录。
4. 从 Steam 启动游戏。在多人模式创建或加入同一房间，选择圣所世界或在世界栏下排点击 **新建圣所**。普通世界仍用 **新建**。单人也可以直接进入圣所。
5. 所有玩家使用相同版本。走到雕像前选择 Boss 和难度，门内可进行连战。

无需预先安装 BepInEx、织忆圣所、XvX 联机模组或皮肤模组。安装器只支持 Windows Steam 版及通过 `game-version.json` 校验的游戏构建。找不到时可从 Steam 的 **丝之歌 → 属性 → 已安装文件 → 浏览** 获取本体目录并按提示填写。遇到版本不匹配请停止安装并保留报错。

直接下载仓库时也可以用 **Code → Download ZIP**，完整解压后运行 Install.bat。脚本会校验并展开 `distribution` 中的分卷。不要在压缩包内运行。

## 0.4.6 圣所更新与战斗音乐

织忆圣所更新到 0.28.5，并附带神居战斗音乐。在游戏的“声音”设置里选“神居”“全部”或“原版”，只影响自己。选“全部”时，连战中的音乐会一直接着放，遇到有专属曲的 Boss 或休息点才换。

## 0.4.5 新增本机皮肤视角

在多人模式左下角点击 **皮肤**，选择下列模式。选择只保存在本机，不会发送给队友。

| 模式 | 自己的默认角色 | 队友的默认角色 |
| --- | --- | --- |
| 统一原色 | 红裙 | 红裙 |
| 区分队友 | 红裙 | 深蓝裙 |
| 区分自己 | 深蓝裙 | 红裙 |

例如，两人都选“区分队友”时，各自都看到自己红裙、对方蓝裙。导入的自定义皮肤保留，原来的选择、导入和下载入口位于同一窗口的 **导入／选择自定义皮肤**。预渲染视频不会换色。换色需要显卡支持计算着色器，失败时保留原色并在日志中记录原因。

## 战斗与房间

- 房主可在房间设置中调整血量加成，下一场按实际参战人数计算。高人数的实际兼容性和性能仍需验证。
- 房主可设置客机选择 Boss 的权限。审批模式下，房主用数字 1–9 选择请求，H 同意，K 拒绝，请求 7 秒后过期。
- 支持队友掉线后继续当前战斗，连战中可在下一场归队。房主掉线仍会结束本场或本轮。
- 保留此前的 Boss 场地、阶段血量、伤害统计、死亡化茧、连战回程和多人同步修正。
- 0.4.4 修正蓝血受伤与倒地判定、回大厅后的控制恢复、远端残留刀光及连战提前退出的防护。0.4.5 在其基础上加入本机皮肤视角。

## 存档与卸载

- 支持从 0.4.0–0.4.5 升级。安装前自动备份，并保留首次安装的卸载备份。重复安装会校验当前文件。
- 关闭游戏后运行 **Uninstall.bat** 可恢复首次安装前的模组环境。当前存档和圣所世界保留。
- 请保留 `Backups`。分享时使用原始 Release ZIP，安装后的文件夹可能包含私人存档和日志。
- 发生问题时，请分别保存两端的 `BepInEx/LogOutput.log` 与游戏 `Player.log`。公开日志前请移除个人信息。

## 验证与历史版本

0.4.6 只更新织忆圣所、补上战斗音乐并调整升级脚本，联机适配代码除版本号外没有改动。621 项离线检查通过，模拟目录中的安装、升级、回滚和卸载通过。尚未进游戏实测。

0.4.5 编译无警告和错误，621 项离线检查通过，PowerShell 5.1 安装、升级、卸载和回滚测试通过。本机已检查皮肤菜单、着色器及蓝裙显示。双方独立视角和多人实战仍需联机验收，详见 [VALIDATION.md](VALIDATION.md)。

历史安装包、热修和测试候选见 [Releases](https://github.com/Drmao123/silksong-loom-coop/releases)。旧热修需要对应基础版本，候选包未经完整实机验收。每个版本的说明标明包的用途。

## 原作与许可

- **织忆圣所** 由 [passionsugar](https://github.com/passionsugar) 和贡献者创作。本包使用 [silksong-godhome 0.28.5](https://github.com/passionsugar/silksong-godhome/releases/tag/v0.28.5)，包括其中的神居战斗音乐。passionsugar 在本仓库的 [PR #1](https://github.com/Drmao123/silksong-loom-coop/pull/1) 中贡献了适配和归队功能。许可见 [Godhome-NOTICE](LICENSES/Godhome-NOTICE.md) 和 [MPL 2.0](LICENSES/Godhome-MPL-2.0.txt)。
- **XvX 联机模组** 由 [XvX](https://space.bilibili.com/595413732) 创作，见 [原发布页](https://www.nexusmods.com/hollowknightsilksong/mods/90?tab=description)。原始文件保持不变，适配通过独立插件完成。
- **SilksongWardrobe** 由 [Zmarfan](https://github.com/Zmarfan/SilksongWardrobe) 创作。本包使用其分层贴图、着色器和换色方式，按玩家绘制对象适配。上游提交与许可说明见 [第三方声明](THIRD-PARTY-NOTICES.md) 和 [原 README](LICENSES/SilksongWardrobe-README.md)。该提交没有单独的 LICENSE 文件。
- 本仓库的适配源码和安装脚本采用 [MIT](LICENSE)。第三方组件适用各自条件。BepInEx 等依赖的许可和素材说明见 [第三方声明](THIRD-PARTY-NOTICES.md)。

本项目为非官方同人模组，与 Team Cherry 无关。游戏本体和原声音乐不包含在本仓库中。

## 开发与构建

需要 Windows、.NET 10 SDK 和合法安装的对应 Steam 游戏。将下方路径替换为本机目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Expand-Payload.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Prepare-References.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong'
dotnet build .\src\Plugin\Plugin.csproj -c Release
dotnet run --project .\tests\Tests.csproj -c Release
```

`.refs` 只在本机生成并被 Git 忽略。请勿提交游戏程序集、存档或日志。分卷和解包文件分别由 `distribution/parts.json` 与 `payload-sha256.json` 校验。
