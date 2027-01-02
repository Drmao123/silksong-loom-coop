# Loom Coop 0.2.2 客机进 Boss 未响应修复

供已经安装 0.2.1 完整包的两名测试玩家使用。两端必须更新到 0.2.2。仅更新独立测试副本，不安装到正式 Steam 游戏，不增加单人模式，仍要求 2 人就绪。

## 本次修复

客机阻止本地 Boss 状态切换时，原补丁只跳过 PlayMaker.SwitchState，却保留 switchToState。PlayMaker.UpdateStateChanges 在该标志非空时会持续调用 SwitchState，因此可在 Unity 主线程无限重试。现在拒绝客机本地切换时同时清除待切换项；房主和收到的权威网络状态继续执行原来的切换。

房主事故日志确实出现双方加载完成、开始战斗，随后队友失联并取消。首次收到的客机日志只到标题画面，不能单独证明它就是本次卡死的原因。保留新的实测日志，用复测确认。

## 对方 agent 安装步骤

1. 先保留故障日志，尤其不要反复重启游戏。若已经重启，还要保留系统存档目录下的 Player-prev.log。可在包目录运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Collect-Diagnostics.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

把路径替换为实际独立测试目录。脚本只在本地收集 BepInEx/LogOutput.log、Player.log、Player-prev.log、适配 DLL 哈希和适配配置，不含存档、不上传。日志可能包含 Steam 编号，分享前可查看。

2. 两端都退出游戏。在包目录运行预检查，再去掉 -WhatIf 安装：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

脚本校验旧副本和新 DLL，先备份系统用户存档、旧适配 DLL、安装清单、世界统计及日志，再只替换适配插件的两份 DLL 并更新清单。备份目录显示在 HOTFIX READY 后面。不改前置模组、人数、模拟开关或世界统计内容。出现校验失败时保留原文，不跳过校验。

3. 通过原副本 Launch-Test.ps1 启动。两端确认左上角和加载日志版本为 0.2.2，participants=2、simulation=False。不要混用 0.2.1。

4. 原房主退出并重新创建房间，双方重新加入。仍使用原来的同一个圣所世界，以保留已有世界编号。不要在之前 Fault/Returning 状态的会话继续点雕像。

## 按阶段验收

第一轮只测进场，不攻击：两端到大厅并等待至少 5 秒，房主选择苔藓之母和素织。两端进入战场后先观察 15 秒。确认客机窗口响应、Boss 移动/招式基本一致，房主日志有 `All 2 players loaded`。若再次卡住，立即收集双方日志，不反复点击或连续重启。

第二轮测伤害与自然通关：两人轮流攻击，避免调试秒杀、无敌或模拟判胜。正常击杀后确认两端返回大厅。记录雕像统计和双方 records JSON 中该 Boss 的 Attempts、Clears、TierClears、BestTime、Revision。该轮成功应只增加一次通关；之前失败场次可能已有尝试次数，但不能有通关。

第三轮测持久化：双方正常退出并重新启动，房主重开房间，加入同一世界，核对上述通关记录仍存在。再次正常击杀后，通关数应只再增加一次。客机保存的权威摘要与房主 Bosses 统计应一致。

记录位于测试副本 LoomCoopTestData/records/房主Steam编号/世界编号.json。不手动更改 JSON，不把退出游戏后的新日志误当成上一轮事故日志。实测结果分别报告“进场响应”“Boss 同步”“自然击杀返回”“重启后记录”，未测的写未验证。

本补丁修复一个确定的状态机死循环风险，不代表真实双人/三人验收已通过。若发现血量、招式或通关统计差异，暂停下一轮并保留证据。
