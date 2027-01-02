# 联机织忆圣所 0.3.6 测试包

包含此前版本修正，并继续处理丝母客机短暂消失及房间设置血量不生效。完整包含 BepInEx 5.4.23.3、XvX 0.17.1、Godhome 0.23.0、原依赖和 LoomCoop 0.3.6；不含游戏本体、存档、世界或账号。所有玩家必须更新同一份 0.3.6，更新后重新建房。

## 本轮行为

**血量由你在 F1 房间设置中自由调节。** 不固定成 +1500%，也不固定成旧的两人 ×1.5。房主设置的“Boss 血量加成”仍表示每多一名玩家增加多少：

| 房间加成示例 | 1 人总血量 | 2 人总血量 | 3 人总血量 |
| --- | --- | --- | --- |
| +0% | ×1 | ×1 | ×1 |
| +25% | ×1 | ×1.25 | ×1.5 |
| +100% | ×1 | ×2 | ×3 |
| +1500%（仅示例） | ×1 | ×16 | ×31 |

原房间滑条范围不变，0～2000%。热更新不会覆盖房主当前保存的值。任意时刻 Esc → F1 修改并保存，**从下一场生效，本场血量不变**；门连战在进入下一场时重新读取，包括休息点保存后的设置。参战人数仍以整轮既定名单为准，途中断开仍取消本轮。左上角显示本场实际确定的总倍率。客机跟随房主开战快照，不使用自己的本地配置。

适配层会将选定倍率应用于真实 Boss HP 一次，并阻止原联机伤害除法再次叠加。旧配置文件里 `Cooperation/BossHpOnePlayer/TwoPlayers/ThreePlayers` 不再使用，旧键可能作为历史内容保留，调血量请直接使用 F1。此改动针对圣所 Boss，不更改玩家面具或原房间权限。

**丝母**：上一版只跟随 root renderer 显隐，本版还同步根位置/旋转/朝向、贴图帧/颜色、显隐及根碰撞，防止渲染器开着却停在隐藏帧、错误姿态或旧插值位置。移动、硬直、阶段及攻击状态机统一跟随房主；共31个明确状态机、21条触丝接触区域。客机回放阶段表现时不自行 SetHP/AddHP。保持房主正常技能中的隐藏，不把所有模型强制常亮，不接管全部手部几何。

**413 项核心离线检查、Release 编译和原生资源路径检查通过，不能替代双人验收。** 本版丝母修复需要重新观察与复测；不要把检查通过理解为客机问题已实机全过。

## 给安装 agent

1. 双方保存并关闭丝之歌，完整解压 ZIP。
2. 已有独立副本：使用 hotfix，测试目录应含 `LoomCoop-test-profile.txt`、`Verify-TestCopy.ps1`、`Launch-Test.ps1`。在解压的 hotfix 目录执行，将路径换成玩家自己的实际目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

安装器校验载荷/旧文件，备份系统存档、旧适配、记录、配置与日志，失败时回滚插件/校验清单。世界文件不覆盖。未知哈希应保留报错并核对目录，不强行绕过。

3. 新玩家：使用 complete，目标目录必须尚不存在，正式游戏路径改成自己的路径。在解压的 complete 目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test'
```

4. 各自使用自己的 Steam 账号在线，通过测试目录 `Launch-Test.ps1` 启动。日志应有 `Loom Coop 0.3.6 active`、`participants=dynamic(1-3)`、`simulation=False`，适配插件没有加载异常。双方重新建房，勿混用 0.3.5。

## 复测

先在大厅打开 Esc/F1，任选加成保存（不用设置成文中的示例值）。两人进入一场雕像战，核对左上总倍率为 `1+房主加成/100`。如在本场保存另一个值，本场倍率保持原值；返回大厅再开场才使用新值。门内也检查下一关及休息点后下一关是否读取新值。可保留 `PARTY HP` 日志核对基准与真实倍率。

再同版双人打丝母，重点观察移动/转身、连续命中、阶段切换及投技结束时是否短暂消失，检查双方位置/朝向及碰撞是否对齐。遇到异常先保留两端 `BepInEx/LogOutput.log` 与系统存档目录 `Player.log`，注明录像时间点，不按 F5 掩盖现场，再取消本场返回大厅。

正式 Steam 目录不改动；世界及记录在独立副本 `LoomCoopTestData`。本包不自动进行卡顿采样或战斗模拟。
