# 第三方声明

## 织忆圣所

作者为 passionsugar，项目为 [silksong-godhome](https://github.com/passionsugar/silksong-godhome)。署名：silksong-godhome by passionsugar and contributors。整合包使用 [0.28.5 官方发布](https://github.com/passionsugar/silksong-godhome/releases/tag/v0.28.5)的原版插件、语言、数据、石像图和神居战斗音乐文件，未作修改。该版本的源码和数据采用 MPL 2.0 许可，全文见 [LICENSES/Godhome-MPL-2.0.txt](LICENSES/Godhome-MPL-2.0.txt)，对应源码见 [v0.28.5](https://github.com/passionsugar/silksong-godhome/tree/v0.28.5)。0.28.3 及更早版本的 MIT 声明见 [LICENSES/Godhome-MIT.txt](LICENSES/Godhome-MIT.txt)。

石像图由原作者依照《丝之歌》的 Boss 原画重画，原画归 Team Cherry 所有，不在上述许可范围内，详见 [LICENSES/Godhome-NOTICE.md](LICENSES/Godhome-NOTICE.md)。神居战斗音乐 `music/godhome.mp3` 由 passionsugar 使用 Suno 生成，不是游戏原声，许可与代码相同，说明见同一文件。

## XvX 联机模组

原作者为 XvX，[原发布页](https://www.nexusmods.com/hollowknightsilksong/mods/90?tab=description)。原发布页允许在其他站点上传并要求注明作者，禁止出售其素材，也要求在使用生成式 AI 修改其文件前先询问作者。本包中的 XvX 0.17.1 文件保持原始字节。独立的 LoomCoop 插件通过运行时补丁进行适配，没有改写 XvX 文件。XvX 文件不由本项目的 MIT 许可证重新授权。

## 加载器与库

以下组件以独立文件分发。其许可证见 `LICENSES`，对应源码和项目地址如下。

- [BepInEx 5.4.23.3](https://github.com/BepInEx/BepInEx/tree/v5.4.23.3)，MIT。
- [UnityDoorstop 4.4.0](https://github.com/NeighTools/UnityDoorstop/tree/v4.4.0)，LGPL-2.1。未修改其二进制文件，源码与构建说明见上述版本页面。
- [Harmony](https://github.com/pardeike/Harmony) 与 [HarmonyX](https://github.com/BepInEx/HarmonyX)，MIT。
- [Mono.Cecil](https://github.com/jbevain/cecil) 与 [MonoMod](https://github.com/MonoMod/MonoMod)，MIT。
- [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json)，MIT。

各项目的许可条款适用于对应的文件。若发现署名或许可遗漏，请通过本仓库的 Issues 告知。

## SilksongWardrobe cooperative adaptation
Source: https://github.com/Zmarfan/SilksongWardrobe
Author: Zmarfan. Source commit: 9878da6abffbbbae13fdabb76c66fe1c81d4f89b (2025-10-27).
Included upstream components: assets/MaterialTextures/Knight (dress/base layers), assets/shaders, Extensions/ColorExtensions.cs.
Original README is preserved in LICENSES/SilksongWardrobe-README.md. Upstream did not supply a separate LICENSE file at this commit; no alternative license is asserted for upstream assets/code. Game imagery remains attributable to its original rights holders.
Cooperative changes: a dedicated texture service instead of global material replacement; per-player renderer property overrides; three purely local default-dress modes; custom skins retain the existing XvX skin loader. The standalone upstream plugin is not installed in addition to this adapter.