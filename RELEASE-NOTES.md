# 联机织忆圣所 0.2.7 测试补丁

双方必须关闭游戏并安装本 ZIP 中同一份 DLL，再重新建房。适用于已有独立测试副本的测试者，支持已知 0.2.1～最终0.2.6；不安装到正式 Steam 目录。不含游戏本体、玩家存档或世界记录。由房主转发 ZIP，没有公共下载地址。

## 安装（给测试者 agent）

完整解压 ZIP，在解压目录执行。将 TestDir 替换为本机真正的独立测试目录，不要照抄房主目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-025' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test-025'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test-025\Launch-Test.ps1'
```

先关闭全部丝之歌进程。脚本验证独立副本标记、文件哈希与真实玩家设置，备份系统存档、原适配 DLL、配置、校验器、世界记录和日志，再替换两个适配 DLL；失败回滚被改文件。遇未知哈希或版本不匹配时保留错误，不跳过校验。备份位于测试目录 `LoomCoopTestData\hotfix-backup-时间`。本包不改变人数/血量配置或开启模拟。

启动日志应显示 `Loom Coop 0.2.7`、`participants=dynamic(1-3); simulation=False`。可用 `hotfix-hashes.json` 的 NewHash 核对两 DLL。双方都退出旧房，再由房主新建房间、加载原联机圣所世界，客机加入。

## 本次实现与待验收范围

- 修正实时 Esc 菜单被原生输入更新反复隐藏鼠标：沿用原生鼠标可见性及手柄判断，不暂停世界。
- 从 Boss 场景返回大厅后，在转场完成且角色可恢复时调用 XvX 原有站起流程，解除茧、恢复物理/碰撞、广播站起、结束观战，回满生命和丝。不清空其他模组输入锁，不添加场内无限复活。单人原生死亡/场地故障也进入取消返回屏障，失败不记胜利。
- Boss 缓存在 ToFight 建立时不再延迟应用人数倍率；加载就绪必须先完成 HP 缩放，避免开打十秒后才把受损血量放大。
- 钟道兽/末代裁决者每场最多三次 `ARENA DIAG`，记录 Boss 活跃性、坐标、生命和相关 FSM，供排查空场。**本包尚未确定或修复这两只 Boss 的空场根因。**

Release 编译零错误/警告，174项 Core 检查通过。这些不等同于 Unity 实机或双人验收；上述游戏行为需要双方实际验证。旧通关记录保留，不回写历史血量或时间。

**门后的联机连战仍未实现；攻击预告/轨迹、笼子与小怪位置不同步仍待排查。本包不宣称已修复这些问题。客机间歇性磁盘卡顿也尚未定位根因。**

## 建议测试顺序

1. 大厅中双方分别开 Esc：鼠标可见并能点击菜单；关菜单后能行动，世界不暂停。
2. 普通 Boss 开战：日志 PARTY HP 应先于 All players loaded；普攻命中与回丝正常。
3. 本场主动全灭或自然全灭：都返回大厅，角色正常、能走能攻、生命/丝满；不增加通关数，再进场也正常。
4. 末代裁决者/钟道兽空场：等待首批 ARENA DIAG 后保存双方 BepInEx/LogOutput.log 和 Player.log，记录具体 Boss、主客机所见。不要用 F5 或调试判胜掩盖故障。

采样仅在房主明确组织测试时运行。`Capture-Stutter.ps1 -TestDir '本机测试路径' -DurationSeconds 300` 只读采样，生成本地 ZIP，不上传；发现卡顿记下本地时间、Boss及持续时长。进程 I/O 包括 Steam IPC，不等于物理磁盘读写。

## 回滚

先关闭游戏，再把对应备份中的 `LoomCoop` 内两个 DLL、`Verify-TestCopy.ps1`、`installed-sha256.json` 恢复到原位置，然后运行校验器。回滚插件文件不删除新通关记录，不自动用旧存档覆盖现有进度。双方一起回滚，不能混版联机。
