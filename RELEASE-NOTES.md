# 联机织忆圣所 0.3.4 测试包

完整包包含 BepInEx 5.4.23.3、XvX 0.17.1、织忆圣所 Godhome 0.23.0、依赖与 LoomCoop 0.3.4。更新包用于现有独立副本。不含游戏本体、存档、账号或房主世界。请直接发送 ZIP；本地文件链接不是公共下载地址。

## 本轮修正及复测重点

1. 三叶草舞者白圈：补上该场景的 Join Ring/Join Glow 显示及动画进度同步，不再只处理机枢舞者的白圈。
2. 三叶草舞者角落聚合：进入原子招式状态前应用房主位置与朝向，重置旧的插值目标，防止还停在上一处角落就进入聚合/旋转。
3. 丝母投技：放线模式及线的显示/碰撞由房主同步。只有玩家本人的角色与实际丝线碰撞体相交时才请求投技；房主核对当前线、位置及状态，选定一名受害者。旁观者不执行受害者的控制、伤害、无敌标记。投技动作使用独立角色引用，不改 PlayMaker 全局 Hero。
4. 丝母落石：左右中场地及放线附属状态机走房主权威；客机不再自行选择/触发多块区域。沿用原生选定区域的效果和攻击。
5. 高塔蕾丝：增加本体位置、贴图帧、显示及碰撞同步，主控原子状态也带初始位置与朝向，针对开场趴地/错姿态但攻击已经发生、后来恢复的现象。不会接管其所有子物体/投技角色。
6. 炽焰之父：收到房主离开开场阶段时，补完本地那一次原生战吼的 END/ROAR EXIT，避免长开场里延迟的停止动作被后续状态跳过。
7. 门后队友不可见：增加每名玩家自己的场景、倒地/隐藏及本体显隐状态定期同步，带进程会话和序号；旧场消息不能覆盖更新的状态。保留 F4 隐藏队友偏好、正常过场隐藏和观战规则。
8. 失心蕾丝“有血但动不了/F5后无敌”：倒地可以保留正数血量，不代表仍可操作。保留复活次数限制；本场观察到倒地后，静态身体和倒地标记不一致时恢复为倒地状态。倒地静态身体暂停常规移动物理，减少对静态刚体写速度的日志。联机挑战内停用通用 F5/自动强制清锁，避免把死亡、投技或过场锁清成不完整状态；异常时用“取消本场并返回大厅”，不要用 F5 代替复活。该项仍需复现确认。

另加客机日志里 GetXDistance 索敌空引用的局部保护。正式 Steam 游戏不修改；安装器只支持带测试标记的独立副本。

**374 项核心离线检查、Release 编译、原生场景资源路径检查通过。本轮八项改动需要同版双人实测，尚不表示已经全部验收。** 特别核对丝母未被抓者仍可移动且不掉投技伤害、受害者正常解控，以及失心蕾丝倒地/复活/全灭后的状态。本包保留此前的修正。

建议顺序：三叶草白圈/聚合 → 蕾丝开场 → 炽焰之父开场解控 → 丝母放线和落石 → 正常倒地/扶起、复活次数用尽、全灭回大厅 → 门连战转场及队友显隐。两端保留本轮日志，勿混用 0.3.3 与 0.3.4；遇到卡住先留日志再取消/重启。

## 给测试者及安装 agent

1. 双方保存并关闭所有丝之歌进程，再完整解压 ZIP。
2. 已有独立测试副本时用 `LoomCoop-0.3.4-hotfix.zip`。路径应含 `LoomCoop-test-profile.txt`、`Verify-TestCopy.ps1`、`Launch-Test.ps1`。将下列 `D:\Silksong-LoomCoop-Test` 换成自己的实际测试目录，在解压后的更新包目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

安装器检查原文件哈希，自动备份系统存档、旧插件、配置、通关记录及日志；替换失败会回滚插件与安装清单。世界文件不覆盖。遇到未知哈希时保留报错，检查是否选错目录/混入其他模组，勿绕过检查强制复制。

3. 新玩家用 `LoomCoop-0.3.4-complete.zip`。在完整包目录执行，两个路径均换成自己的路径，目标须是尚不存在的独立目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test'
```

4. 保持 Steam 在线并使用各自账号。安装完成后运行测试目录内的 `Launch-Test.ps1`；启动器会校验文件并备份存档。不要通过 Steam 库的“开始游戏”启动这一轮测试，那会打开正式版。
5. `BepInEx/LogOutput.log` 应出现 `Loom Coop 0.3.4 active`、`participants=dynamic(1-3)`、`simulation=False`，且适配插件没有加载异常。双方必须使用同一份 0.3.4，不能与 0.3.2 混用。
6. 房主重新建房/读入联机圣所世界，客机从联机菜单加入；同一大厅内选择雕像或左侧门。支持 1～3 人，默认血量倍率 1/1.5/2。连战的整轮参战名单保持固定；途中有人断开会取消本轮，回大厅后重新开始。

系统存档目录：`%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong`。世界及记录位于独立副本的 `LoomCoopTestData`。本轮没有开启新的卡顿采样。