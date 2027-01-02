# 联机织忆圣所 0.3.3 测试包

完整包包含 BepInEx 5.4.23.3、XvX 0.17.1、织忆圣所 Godhome 0.23.0、所需依赖和 LoomCoop 0.3.3；更新包用于已安装旧测试包的独立副本。包内不含游戏本体、存档、Steam 账号或房主世界。请房主直接发送 ZIP；房主的本地文件链接不是公共下载地址。

## 这次修正什么

1. 痛苦/悲伤的特罗比奥：同步第三幕 Boss 场景内两道门的开关、贴图与碰撞，客机不再依赖它自己是否触发关门事件。
2. 三叶草舞者：同步两名舞者本体的渲染开关，防止客机带等待的开场步骤留下“记忆影子”隐形状态。保留原版幽影材质及需要隐身的招式，不强制整场常亮。
3. 针姬：主控的招式、朝向和蓄力变量由房主一并发送；蓄力特效的显示、动画帧和 Charge/Charged 状态一起同步，客机不再通过独立计时器修改主控的蓄力标记。沿用原版由房主决定的出招时机。
4. 炽焰之父：它没有常规 HealthManager。旧版一直等不到加载条件，双方各自跑原生流程，最终超时退出连战。本版用七个专用原生状态机检查就绪，加载期间拦截伤害并保留一次性开场 ENTER；开战后由房主统一处理四臂/核心伤害、阶段、召唤坐标与弯曲火弹方向。血量及原生“累计命中次数”上限均随人数缩放。四臂破坏只算第一阶段，核心确实结束后才判胜，连战仍需全员确认再进入下一关。

保留 0.3.2 及此前的修正。345 项核心离线检查、编译和本地场景资源绑定检查通过；**本轮新修正尚未完成真实双人战斗验收，也未声称全部 Boss/所有门连战稳定。** 不把模拟结果当作实机结果。

## 给测试者及安装 agent

1. 双方保存并关闭所有丝之歌进程，再完整解压 ZIP。
2. 已有独立测试副本时用 `LoomCoop-0.3.3-hotfix.zip`。路径应含 `LoomCoop-test-profile.txt`、`Verify-TestCopy.ps1`、`Launch-Test.ps1`。将下列 `D:\Silksong-LoomCoop-Test` 换成自己的实际测试目录，在解压后的更新包目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

安装器检查原文件哈希，自动备份系统存档、旧插件、配置、通关记录及日志；替换失败会回滚插件与安装清单。世界文件不覆盖。遇到未知哈希时保留报错，检查是否选错目录/混入其他模组，勿绕过检查强制复制。

3. 新玩家用 `LoomCoop-0.3.3-complete.zip`。在完整包目录执行，两个路径均换成自己的路径，目标须是尚不存在的独立目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test'
```

4. 保持 Steam 在线并使用各自账号。安装完成后运行测试目录内的 `Launch-Test.ps1`；启动器会校验文件并备份存档。不要通过 Steam 库的“开始游戏”启动这一轮测试，那会打开正式版。
5. `BepInEx/LogOutput.log` 应出现 `Loom Coop 0.3.3 active`、`participants=dynamic(1-3)`、`simulation=False`，且适配插件没有加载异常。双方必须使用同一份 0.3.3，不能与 0.3.2 混用。
6. 房主重新建房/读入联机圣所世界，客机从联机菜单加入；同一大厅内选择雕像或左侧门。支持 1～3 人，默认血量倍率 1/1.5/2。连战的整轮参战名单保持固定；途中有人断开会取消本轮，回大厅后重新开始。

## 建议复测顺序

- 痛苦的特罗比奥：两端开战后各尝试靠近左右门，确认门闭合且无法走出；结束后正常返回。
- 三叶草舞者：第一阶段能看到两名舞者，第二阶段仍正常；观察瞬移/隐身招式未被常亮覆盖。
- 针姬：两端比较蓄力开始、蓄满提示与实际释放，不单独缩短或跳过原版保留蓄力的动作。
- 炽焰之父：先用雕像完成双人完整战斗；核对双方能共同打四臂、核心、进入真实结束，返回后次数只加一次。再在门连战进入该关，确认不再停在 Loading、打完能进入下一关。只打掉四臂不可算通关。

出错时保留双方当轮 `BepInEx/LogOutput.log`、系统存档目录下的 `Player.log` 和实际表现。说明主客机、Boss、阶段、是否死亡/断线；先留日志再重启。无需自行启用模拟、诊断开关或运行采样器。本轮没有新增卡顿采样，磁盘尖峰根因仍待证据。

系统存档目录：`%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight Silksong`。测试世界和通关记录在独立副本的 `LoomCoopTestData`。包里的校验清单用于传输/安装完整性核对，不代表真实多人验收。
