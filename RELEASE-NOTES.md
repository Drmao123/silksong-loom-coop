# 联机织忆圣所 0.3.5 测试包

完整包包含 BepInEx 5.4.23.3、XvX 0.17.1、织忆圣所 Godhome 0.23.0、原依赖与 LoomCoop 0.3.5。不含游戏本体、世界、存档或账号。已有独立副本用 hotfix；新玩家用 complete。所有参与者必须使用同一份 0.3.5，更新后重新建房。

## 本轮修正及复测顺序

1. **Esc 后 F1 房间设置**：让 XvX 的打开、保持打开和返回菜单判断认可实时 Esc 菜单。只修改房间设置的三个暂停判断，不更改全局 `isPaused` 或时间倍率。进入联机大厅后按 Esc、F1，修改权限仍由原版房主/客机规则决定；先不保存任何设置，检查界面能停留、返回 Esc 后鼠标可用、队友和世界继续运行。
2. **客机噬钟兽、炽焰之父 BGM**：同步房主实际执行的原生音乐提示和混音快照；客机解析自己本地同一状态机里的原生资源，处理加载期间的延后与重复包。不包含或传输音乐文件，不改变用户音量及 Godhome 音乐偏好。分别检查两只 Boss 从开场进入战斗后的音乐。
3. **噬钟兽战吼卡住**：同步场景主控的真实阶段，而不是把主控一直当成几何控制器冻结；收到开场结束后完成那次原生战吼的 END/ROAR EXIT。检查无需 F5、无需挨打即可恢复操作。
4. **丝母偶尔消失**：增加本体 renderer 显隐跟随房主，保留她正常技能的隐藏。不复制本体移动/动画或接管全部手部、碰撞体。
5. **巨型螺蝇卡场、房主化茧后不能推进**：同步两只本体及场景主控/AI/死亡检查，保持原生 B 本体向 A 转发伤害的关系和一滴血哨兵，只对真正承受血量的 A 缩放一次。原生“房主死亡取消最后一击”改为队伍存活判断；全员倒地仍失败。判胜要求原生最终 KILL HIT 和联合血量证据，不以超时/客机画面判胜。先正常通关，再测试房主化茧、队友完成最后一击后能否进入下一关。
6. **噬钟兽击杀后弹琴、四门退出连战**：在原生特殊死亡及 Wait For Both Left 边界确认胜利，阻止后续剧情/演奏流程覆盖联机结果。雕像应自动返回大厅；门内应按全员判胜确认进入下一关，不需要弹琴。尤其检查四门第一关，若只有单角色，可先检查进场/退出，完整双人结果需两台机器确认。

另补客机日志中的 ChaseObjectGround 空目标重定向保护，沿用 GetXDistance 保护。原生动作仍执行，不修改全局 Hero 引用。本包保留 0.3.4 及此前修正。

**397 项核心离线检查、Release 编译和原生资源结构检查通过。这些检查不能替代真实双人验收。** 本轮 Boss/BGM、房主倒地时的门内推进及 F1 完整交互仍按上述步骤在同版机器复测；不是已完成全部实机验收的承诺。遇到异常先保留两端日志和 Boss/门/阶段，暂勿按 F5 覆盖现场，再取消本场返回大厅。

## 给测试者及安装 agent

1. 保存并关闭所有丝之歌进程，完整解压收到的 ZIP。
2. **更新**：已有测试目录应含 `LoomCoop-test-profile.txt`、`Launch-Test.ps1`、`Verify-TestCopy.ps1`。在 hotfix 解压目录执行，将路径换成自己的实际独立副本：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

安装器校验旧文件和新载荷、备份系统存档、旧适配插件、配置、记录及日志；失败时回滚插件与安装清单。不要绕过未知哈希报错强制覆盖。世界文件不覆盖。

3. **新安装**：用 complete，在完整包解压目录执行。正式游戏路径换成玩家自己的路径，目标须是尚不存在的独立目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test'
```

4. 各自使用自己的 Steam 账号并保持在线，用测试目录里的 `Launch-Test.ps1` 启动。不要用 Steam 库“开始游戏”启动测试副本。
5. `BepInEx/LogOutput.log` 应出现 `Loom Coop 0.3.5 active`、`participants=dynamic(1-3)`、`simulation=False`，且适配插件没有加载异常。版本不一致不能一起测试。
6. 房主读入联机圣所世界并重新建房，队友加入同一大厅。支持 1～3 人，默认真实血量倍率为 1 / 1.5 / 2；连战整轮名单固定，中途断线应取消本轮，回大厅重新开始。

排错日志：独立副本 `BepInEx/LogOutput.log` 与 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong\Player.log`。世界和通关记录位于独立副本 `LoomCoopTestData`。本轮不自动进行新的卡顿采样。正式 Steam 游戏目录不修改。
