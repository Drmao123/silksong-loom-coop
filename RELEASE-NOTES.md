# 联机织忆圣所 0.2.8 测试补丁

适用：已有独立测试副本，运行过已知0.2.1～0.2.7的测试者。双方关闭丝之歌，完整解压同一 ZIP 后更新，再重新建房。不安装到 Steam 正式目录。由房主转发 ZIP，本说明没有公共下载地址。

## 给测试者 agent 的安装步骤

替换为本机真实的独立测试目录，先预检再安装。请勿照抄房主路径，不在压缩包内部运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-025' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-025'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test-025\Launch-Test.ps1'
```

脚本验证测试标记、源文件哈希、真实玩家配置；备份系统存档、原适配DLL、校验器、配置、世界记录和日志后更新，仅替换适配插件/校验器并更新安装清单，失败回滚文件。备份在 `LoomCoopTestData\hotfix-backup-时间`。出现未知哈希不要跳过，保留错误让房主核查。

两端启动日志应显示 `Loom Coop 0.2.8`、`participants=dynamic(1-3); simulation=False`。按 `hotfix-hashes.json` 的 NewHash 核对两 DLL；不能与0.2.7混用。运行中更新被拒绝。若卡在加载无法正常退出，先保留日志，再只结束本机独立测试游戏进程；不要关闭正在运行的正式游戏或删除存档。

## 本次改动

- 加载屏障不再关闭/再启用 PlayMakerFSM，避免触发 OnDisable/Stop、重启状态并丢失 REFIGHT/BATTLE START 等一次性开场事件。等待队友时拦住登记状态机的 Update/FixedUpdate/LateUpdate，保留状态与原生事件路径，放行后继续。保留物理和敌人同步的加载屏障。
- 钟道兽等附加战场的权威状态、伤害、击杀、命中效果、人数倍率和所有权判断同时覆盖名录中的入口场景与真正 Boss 场景。
- 返回主菜单在原生保存回调成功（或明确不保存）之后结束本适配场次，清理圣所运行态。退出期间不把 Quit_To_Menu 当错误战场，不再同时发起回大厅的 Single 场景加载。原生保存失败则保留场次，不提前丢弃存档快照。标题界面清理保留，新一轮读档清除退出标记。
- 继承0.2.7鼠标、化茧回大厅恢复及HP就绪屏障。

Release编译零错误/警告、174项Core检查通过。另有可选的实际PlayMaker隔离检查，用于确认加载期间事件保留、动作停止逐帧更新、放行不重新进入状态；结果见房主验收报告。**这不替代实际Boss或多人测试，具体已验收范围另见报告。**

## 测试依据与边界

0.2.7双人实测：双方Esc有鼠标且可点返回；双苔藓之母自然全灭回大厅，双方恢复能走能攻且满生命/丝；主机日志wasCocoon=True→False、hp10/silk18、Dynamic，通关数未增加。两只Boss先缩放再放行开战。

同轮0.2.7两端复现末代裁决者和钟道兽空场，原生场景与生命组件存在但Boss回到Dormant。主机随后返回主菜单停在加载，客机可返回；主机日志有Quit_To_Menu→Godhome场地错误→回大厅的重叠转场。0.2.8针对上述代码路径修正，**不能在实际复测前宣称两只Boss与主机退出已通过**。

门后联机连战仍待实现。机枢舞者/三叶草王子预告与动作、残暴的兽蝇笼子与小怪位置不同步仍待排查。客机间歇磁盘卡顿未确认根因，不把本版称为卡顿根治。

## 建议验收

1. 两端同版开新房，从原联机圣所世界进末代裁决者素织，核对双方看到Boss从高处落下并正常开战；正常打完、核对通关记录，再回大厅。
2. 钟道兽素织，核对附加战场Boss正常出现、客机能命中回丝、血量和结算一致。
3. 主机从大厅Esc返回主菜单，应进入Menu_Title，不停在加载；重新读档建房再挑战。也需覆盖从战场退出，退出取消不记胜利，保留原有记录。
4. Esc鼠标、全灭解除茧、普通Boss重进作为回归；三人及门后连战没有验收结论。

调试模拟开关保持false，不使用F5/F8或模拟判胜代替真实开场、死亡和通关测试。采样需房主组织，`Capture-Stutter.ps1`只写本地诊断ZIP、不上传；卡顿时记录准确时间及Boss。进程I/O含SteamIPC，不等于物理磁盘吞吐。

## 回滚

关闭游戏后，从对应备份恢复 `LoomCoop` 中两个DLL到插件目录，恢复 `Verify-TestCopy.ps1` 和 `installed-sha256.json` 到测试根目录，再校验。双方同步回滚。不删除新记录，也不自动用旧存档覆盖现有进度。
