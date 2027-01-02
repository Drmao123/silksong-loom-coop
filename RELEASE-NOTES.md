# 联机织忆圣所完整测试包 0.2.1

给协助安装的 agent：请完整阅读本文，然后在玩家电脑上执行。目标是让没有任何前置模组的玩家，用自己的 Steam 丝之歌建立一个独立双人测试副本。无需另找 XvX 或织忆圣所下载。

## 包内内容与范围

包含 BepInEx 5.4.23.3、XvX 联机 0.17.1、织忆圣所 Godhome 0.23.0、I18N 1.1.1、DataManager 1.2.2，以及 Loom Coop 联机适配实验插件 0.2.1。payload 内为安装文件，安装脚本负责复制到新目录。房主本次游戏版本为 1.1.33502，具体文件以 game-version.json 为准。

这是双人实测包，两端都必须使用本包的适配 DLL 和数据表。它仍未通过真实双人或三人 Boss 战验收。108 项自动检查通过；之前的单角色演练已进入战场、模拟判胜并返回大厅，这不能证明网络战斗正确。角色常规进度暂不保存，仅保存按世界区分的合作挑战统计。

本包不含游戏本体、原游戏程序集、玩家存档、账号配置或日志。使用玩家自己安装的 Windows x64 Steam 游戏，且游戏文件必须与房主版本匹配，见 game-version.json。大厅使用丝之歌素材，前作神居和附加神居音乐关闭；没有加入钓鱼等其他模组。

0.2.1 取消了适配插件之前强制施加的 30 帧限制，保留游戏原来的帧率与垂直同步设置。还缓存反射查询，将等待加载时重复冻结组件的扫描降至每秒最多 4 次。实际性能需在本机记录，不承诺特定帧率。

## 必须遵守的安装边界

- 仅创建独立测试目录，禁止往 Steam 原游戏目录覆盖文件、删除 MelonLoader 或修改玩家已有配置。
- TargetDir 必须尚不存在，且与原游戏目录、压缩包解压目录互不包含。预留至少 12 GB 空间。遇到失败保留日志，选择另一个新目标；不得自动删除旧目录。
- 安装前关闭游戏。启动时使用玩家自己的 Steam 账号。不得复制房主账号数据或要求玩家提供 Steam 密码。
- 不要使用 Steam 的“开始游戏”按钮启动测试，也不要依赖快捷方式；那可能打开正式游戏。必须运行测试副本的 Launch-Test.ps1。
- 独立目录不能完全隔离 Unity 的系统用户存档。Launch-Test.ps1 会先备份存档，再启动测试。不得跳过这一步，不得自动恢复或覆盖玩家现有存档。
- 首轮保持 RequiredPlayers=2，模拟队友和模拟判胜均关闭。不要给玩家开启调试无敌或秒杀。

## agent 安装步骤

1. 将 ZIP 完整解压到普通本地文件夹，例如 D:\LoomCoop-Package。不要在 ZIP 内直接运行脚本。无需管理员权限。
2. 找到玩家自己的丝之歌目录。Steam 的“管理 → 浏览本地文件”可以定位；agent 也可以只读 HKCU:\Software\Valve\Steam 和 steamapps/libraryfolders.vdf，然后查找相应库的 steamapps/common/Hollow Knight Silksong。不要假定与房主的盘符一致。
3. 核对该目录内有 Hollow Knight Silksong.exe、UnityPlayer.dll、Hollow Knight Silksong_Data 和 MonoBleedingEdge。选择尚不存在的目标目录，例如 D:\Silksong-LoomCoop-Test。
4. 在包目录中运行以下预检查，替换两个路径：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test' -WhatIf
```

5. 预检查通过后，去掉末尾 -WhatIf 执行安装。脚本核对游戏版本、包内文件 SHA256 和目录边界，复制基础游戏文件，再装入本包的加载器和模组。不会复制原安装中的 BepInEx、MelonLoader、Mods 等目录，也不会修改源目录。已有模组不影响复制规则。
6. 安装结束必须看到 `PASS: game build, packaged files, loader isolation and real two-player settings.` 和 `READY:`。也可单独执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test\Verify-TestCopy.ps1'
```

7. 确认 Steam 已登录、其他丝之歌进程均已退出，然后启动：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test\Launch-Test.ps1'
```

启动脚本会把 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong` 备份到测试目录的 LoomCoopTestData/prelaunch-saves-时间戳，随后直接启动该测试目录的 EXE。

8. 检查该副本的 BepInEx/LogOutput.log，应有以下版本的 Loading 条目：XvX 0.17.1、I18N 1.1.1、DataManager 1.2.2、Godhome 0.23.0、Loom Coop Experimental 0.2.1；应有 `participants=2; simulation=False` 和 `Chainloader startup complete`。游戏进入多人菜单后，左上角应显示 `联机织忆圣所 0.2.1 · 2 人测试`，不得显示“单角色模拟”。若 Harmony 报错、缺依赖或适配运行被禁用，停止进入世界并保留日志。

已知日志情况：本机 BepInEx 启动时出现 `Unable to start Unity log writer`，随后仍完成 Chainloader 启动并进入游戏。不要把它等同于联机适配成功；以上版本条目、启用标志和实际画面均需检查。XvX 的部分 AccessTools 缺少 OnFixedUpdate/OnLateUpdate 警告也应保留原文；若后续出现异常堆栈或启动未完成，则停止排查。

## 双人连接与验收

两位玩家都使用 0.2.1。房主旧副本仍是 0.2.0 时不能混用，需要房主 agent 更新独立副本的两份 LoomCoop DLL，或双方分别用本包创建全新测试副本。不要往正式游戏安装。

1. 两端进入“多人模式”，各自新建测试角色。房主勾选左上角“下一次新建世界使用织忆圣所模式”，再创建一个新世界。
2. 房主创建 XvX 房间，玩家自行交换房间号或发送 Steam 邀请。协助者用“输入房间号”加入。默认使用 Steam P2P，不需要输入第三方中转服务器或改路由器。
3. 房主进入自己的 `[联机圣所]` 世界。协助者通过 XvX 的加入房主世界流程进入同一世界；不要由协助者另建一个同名世界。两端到达大厅后等待至少 5 秒进行版本握手。
4. 由房主选择苔藓之母挑战。确认两端进入战场、等待全部加载后 Boss 才开始行动。两人轮流攻击，对照位置、招式、血量变化。
5. 正常击杀 Boss，确认双方返回大厅，通关统计只增加一次。退出游戏后仍用 Launch-Test.ps1 启动，再进入同一世界，检查记录保留。
6. 再挑战一次，确认 Boss 重置。另测一人倒地、全员倒地和断线；取消的场次不应增加通关统计。暂不支持战斗中补位、房主迁移、万神殿和前作神居。

记录位置：测试目录的 LoomCoopTestData/records/房主Steam编号/世界编号.json。房主写权威统计，协助者保存收到的统计副本。不要在游戏运行中手动编辑记录。

## 卡顿和失败排查

- 游戏版本不匹配：记录报错中的文件名。通过 Steam 正常更新/验证游戏，让双方使用相同版本；不要用包内以外的游戏 DLL 覆盖，也不要取消哈希检查。若仍不一致，向房主反馈，重新生成匹配双方版本的包。
- 目标已存在：换一个尚不存在的目标目录，禁止强制覆盖。
- 包校验失败：重新完整解压或重新传输 ZIP，禁止跳过校验。
- 看不到左上角标识：核对启动进程的完整路径和 BepInEx/LogOutput.log。不要反复启动 Steam 正式游戏。
- 版本握手失败：两端 DLL、bosses.json、kit.json、pantheons.json 和人数必须一致。
- 卡顿：保持游戏在前台，等场景加载稳定后观察日志 `PERF scene=...; focused=True; fps=...; worstMs=...; over34ms=...; over50ms=...; target=...; vsync=...`。它每 10 秒汇总一次，不逐帧写盘。标题、加载、大厅、Boss 战的数据分别记录，切后台的数据不能拿来比较游戏帧率。0.2.1 本身不设置 30 帧上限；若 target=30，继续检查游戏自身设置和其他组件。
- 不要同时开两份游戏压测。不要自动关闭玩家的其他软件、修改系统电源/显卡全局配置、关闭防护或重装驱动。
- 存档备份失败或启动失败：停止，不要绕过备份。提供具体错误。

agent 完成后向玩家报告：原游戏路径、测试路径、安装校验结果、实际加载的五个模组版本、是否备份存档、是否加入房主、实际完成了哪些战斗步骤，以及稳定场景下的 PERF 摘要。未进行的实测明确写“未验证”。反馈两端日志前可遮盖无关 Steam 编号，不要上传玩家存档。
