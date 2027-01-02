# 联机织忆圣所 0.3.1 完整模组包

给测试者和协助安装的 agent：先完整解压，再按本文操作。完整包包含 BepInEx 5.4.23.3、XvX 联机 0.17.1、织忆圣所 Godhome 0.23.0、原配套前置和 LoomCoop 0.3.1。无需另外下载这两个模组。

本包不含游戏本体、玩家存档、Steam 账号或房主世界。需要测试者自己的 Steam 游戏。请让房主直接发送 ZIP；房主电脑上的本地文件路径不是公共下载地址。

## 版本与验证范围

- 支持 1～3 名玩家，不要求凑齐三个人。两个人可以继续测试；第三人安装后可以单独创建圣所世界，或加入同版本房主。
- 默认 Boss 血量倍率为单人 1、双人 1.5、三人 2。房主在每场开始时锁定参战人数和倍率。
- 已包含此前 Esc 不暂停世界、菜单鼠标、全灭回大厅解除茧并补满状态、末代裁决者/钟道兽加载、幽影客机命中与回丝、兽蝇笼子召唤同步的修正。上述项目有旧版本的真实双人反馈；0.3.1 集成后仍需回归。
- 本包包含左侧门后连战：逐场同步、休息点全员准备、整轮完成记录保存。**这部分仅完成实现与离线检查，尚未完成 Unity 实机及双人全门通关验收。遇到问题请保留日志，不要视为已验证的稳定功能。**
- 舞者动作同步已改善，仍可能偶发冲刺与布网/投技重叠；0.3.1 新增三叶草俯冲攻击池的房主权威激活，仍需联机验收，未宣称所有混合动作根治。
- 295 项核心离线检查通过，Release 编译无警告、无错误。三人原生联机尚未验收。客机磁盘尖峰的根因仍未确认。

“完整包”指包含所需模组与环境，不表示所有 Boss 和连战流程均已验收。不要同时启用别的加载器或额外模组来做这一轮基线测试。

## 选择文件

| 你的情况 | 使用的 ZIP |
|---|---|
| 新玩家，尚未建立独立测试副本 | `LoomCoop-0.3.1-complete.zip` |
| 已用旧完整包建立可校验的独立测试副本 | `LoomCoop-0.3.1-hotfix.zip` |

所有参战者必须使用同一份 0.3.1 构建，不能与 0.2.9 或 0.3.0 混用。没有固定人数要求，不需要修改 `RequiredPlayers`。

## 新玩家安装：完整包

1. 关闭所有丝之歌进程，保持自己的 Steam 在线。选择一个不存在的新目录，预留一份游戏本体所需的空间。保留正式 Steam 游戏目录。
2. 在完整解压后的包目录打开 PowerShell。把下方 `GameDir` 改为自己 Steam 游戏的路径，`TargetDir` 改为一个新的独立目录，先预检，再安装：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test-030' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test-030'
```

脚本检查游戏构建与包哈希，再复制基础游戏、安装模组。它不会修改源游戏，不复制源目录中的 MelonLoader、Mods 或旧 BepInEx；已有目标目录会被拒绝，不能强行覆盖。版本不一致时先让双方核对 Steam 游戏构建，不绕过检查。

3. 到新的测试目录，用专用脚本启动：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test-030\Launch-Test.ps1'
```

以后每次都用此脚本启动。它先校验游戏和模组，再备份系统存档到测试目录下 `LoomCoopTestData\prelaunch-saves-时间`。不要用 Steam 的“开始游戏”代替，以免启动正式副本。独立副本的游戏进程仍会访问系统存档目录，因此启动前备份不能省略。

## 老玩家升级：更新包

双方先关闭游戏。在更新包解压目录运行，替换为自己原有独立测试副本的路径：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

必须有原完整包建立的标记、校验清单和启动脚本；更新包允许从已交付的旧版（含 0.2.9、0.3.0）升级。安装器先校验旧版，再备份系统存档、适配 DLL、配置、日志和记录到 `LoomCoopTestData\hotfix-backup-时间`，最后替换两份适配 DLL 和校验脚本；安装失败会尝试回滚。不删除现有世界，不导入他人的存档。若提示未知文件哈希，请保留报错，不手动删掉校验。

## 启动后核对

界面应显示 `0.3.1`。`BepInEx\LogOutput.log` 应出现：

```text
Loom Coop 0.3.1 active in independent test profile; participants=dynamic(1-3); simulation=False
```

若有插件加载异常，先停止开战。配置 `BepInEx\config\local.loomcoop.experimental.cfg` 必须保持：

```ini
[Development]
EnableExperimentalRuntime = true
LocalFlowSimulation = false
AutoFlowSimulation = false

[Cooperation]
BossHpOnePlayer = 1
BossHpTwoPlayers = 1.5
BossHpThreePlayers = 2
```

血量倍率由房主设置，范围 1～20，人数增加时不能降低。客机采用本场房主给定倍率，不复制房主的存档或整份配置。关闭模拟队友、自动判胜、无敌、调试秒杀和回归诊断开关。

## 建房与手办房测试

新房主在多人菜单勾选“下一次新建世界使用织忆圣所模式”后创建世界；已有联机圣所世界可以继续。客机加入同一房间和世界，等待所有人进入大厅及版本握手，再由房主选择 Boss/难度。每个人使用自己的 Steam 账号。

先用苔藓之母素织验证：双方进入同一战场；客机先消耗丝，再普攻确认命中特效和回丝；正常击败后两端都返回大厅，通关次数和最快用时一致。重启同一世界检查记录保留。之后再测幽影、末代裁决者、钟道兽等回归项目。

只有一人也可以开始；两人开战则等待两人加载完毕，三人同理。单 Boss 战中途新加入者等待下一场；连战中途新加入者等待整轮结束，再重新组队。参战者掉线会取消当前挑战/整轮并返回，不记中断为通关。不要在挑战中途换房主。

Esc 菜单和背包只挡住自己的操作，世界与 Boss 继续运行，不会提供无敌保护。

## 左侧门后连战：待实机验收

当前接入的是织忆圣所原大厅的门。`local.silksong.godhome.cfg` 中 `[Experimental] Hk1Godhome = false` 必须保持关闭；前作神居实验大厅的门转场不在本版支持范围。原有门解锁条件保留。

房主在所有队员都在大厅时选择已解锁的门，锁定本轮 1～3 名成员。请先测试第一关、第二关和取消返回，再测试休息点与整轮通关，不必一次测完所有门。

- 每一关等全员加载完成再开打；全员确认判胜后进入下一关。
- 休息点补给、配装后，每个人点击适配层的“休息完成，准备继续”，等本轮所有队员准备好再走。走原生出口也会请求准备，不应单独传走。
- 连战沿用原生的逐场生命、丝和补给携带规则；上一场倒地者会解除茧。回大厅才走完整恢复流程。
- 只有完整打完本门全部 Boss 才写入整轮通关；取消、全灭、掉线和辅助模拟不算通关。正常整轮完成后应核对两端门记录，并重启检查保存。
- 若进入空场、转场持续加载或休息点不能继续，先保存两端日志，再取消本轮；不要用 F5 强行跳过来当作验收通过。

记录位于测试目录 `LoomCoopTestData\records`，单 Boss 与连战分别保存为 `<世界GUID>.json`、`<世界GUID>.runs.json`。不要删记录来解决同步问题，也不要把房主整份世界/存档发给客机覆盖。

## 收集问题与回退

记录 Boss、难度、人数、主/客机、发生时间、操作顺序及双方画面差别。先保留日志，再重启。包目录内运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Collect-Diagnostics.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-030'
```

脚本只生成本地诊断 ZIP，不上传，不含存档；分享前检查日志中的路径等信息。磁盘采样脚本 `Capture-Stutter.ps1` 也包含在包内，仅在房主通知需要采样时运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Capture-Stutter.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-030' -DurationSeconds 300
```

回退先关闭游戏，从同一次 `hotfix-backup-时间` 恢复 `LoomCoop` 的两份 DLL、`installed-sha256.json` 和 `Verify-TestCopy.ps1`，运行校验后再启动。两份 DLL 必须成套恢复。保留新生成的 `.runs.json`，不要把旧 Boss 记录覆盖到新记录上；旧 0.2.9 不提供本版连战流程。新建副本遇到问题可保留目录供排查，继续使用此前的独立副本。不要覆盖正式游戏。

详细离线检查结果见 `core-tests.txt` 和 `validation.txt`。本包没有公共发布链接，需由房主把 ZIP 发给测试者。

## 0.3.1 新修正：这次优先回归的 Boss

- 噬钟者：上下两组 Coil 体节同名，旧联机通道按名字哈希寻址可能串位置。本版对这类体节停用有歧义的原生位置/FSM通道，改用完整场景相对路径同步相关头尾、虫墙和体节的位姿、贴图帧、网格翻转及碰撞体开关。渲染和碰撞同一帧应用，避免只改贴图而留下错误伤害范围。
- 尼莱斯：左右 Wall Spike 独立于 Boss 血量对象，旧版未同步。本版同一快照包含两侧墙的显示和实际伤害碰撞体状态，客机不再自行推进这两个墙的控制器。
- 生质拉克斯：身体父对象的位移/摆动与子物体 Head 原先分开同步；本版把父身体、头部局部位置、原有受击框一并同步，客机暂停独立的头部位置插值和身体摆动。不增加身体伤害目标，保留只有头部能受击的机制。附加场景与宿主入口分别校验。
- 颅骨暴君：包括髓骨洞窟和入侵骸底镇两种版本，加入幽影已使用的房主确认反馈补偿。保留房主的真实免疫/方向规则，只在实际扣血后恢复客机漏掉的表现与合法回丝，不重复伤害或奖励。
- 三叶草：客机不再独立 Shuffle 俯冲攻击池，由房主同步实际池对象的激活，原生动画仍播放；机枢/三叶草其他附属动作仍需观察。
- 门连战：延续 0.3.0 的逐场、休息点、整轮记录；本版战斗计时排除加载、休息和每关胜后等待队友确认的时间。不会猜测并改写旧版最好时间。

上述是本版代码修正范围，尚无本轮真实双人反馈。请先双方用苔藓之母确认基本功能，再依次回归噬钟者、尼莱斯两侧换墙、生质拉克斯浮沉/冲刺时头身位置、颅骨暴君普通织针/工具命中与回丝、三叶草；最后测试门的前两关、休息点、取消与整轮完成。双方保留同一轮日志，记录发生时间。完整多 Boss/门后实机验收未完成，不能将编译或核心检查视为全部修复通过。

几何快照只在上述三个 Boss（噬钟者、尼莱斯、生质拉克斯）、本场参战期间处理；使用内存和网络，不逐帧写磁盘日志，也不会全局关闭其他 Boss 的碰撞体。网络快照持续中断会取消本场而不记通关。测试中若视觉或碰撞仍异常，请先保留证据再取消。
同步快照使用压缩和有序号的完整帧，丢弃旧帧并用后续新帧恢复，避免把高频几何更新塞进可靠控制消息队列。最终合并包尚未进行真实双人回归；早期候选的启动/Harmony检查通过不代表这次新增生质拉克斯也已实机通过。
