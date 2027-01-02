# 联机织忆圣所 0.2.5：测试者 / agent 安装说明

本版支持在同一套联机圣所世界中，由 1、2、3 名真实玩家开战，不再要求固定人数。按每场开始时的实际参战人数确定 Boss 血量。包含 0.2.4 的断线返回和原初罪者开场修复。

**门后 Boss 连战尚未接入，本版仍只支持手办房挑战。不要把“可以走到门前”当作连战已支持。** 两端多人效果仍需真实玩家复测；自动检查不能代替联机验收。

## 下载哪个包

向房主获取下面两个 ZIP 中适合自己的一个，下载到本地并完整解压，不要在压缩包里直接运行脚本。这里没有公共网盘地址；房主需要把 ZIP 文件发给测试者，测试者不能通过房主电脑的本地路径下载。

| 情况 | 需要的文件 |
|---|---|
| 没装过模组，或还没有独立测试副本 | `LoomCoop-0.2.5-complete.zip`，含 BepInEx、XvX 0.17.1、Godhome 0.23.0 和原配套前置 |
| 已用旧完整包建立独立副本，适配版本 0.2.1～0.2.4 | `LoomCoop-0.2.5-hotfix.zip`，只更新适配插件和测试校验脚本 |

完整包不包含游戏本体、Steam 账号、玩家存档或他人的世界记录。测试者应使用自己的 Steam 游戏，且游戏构建必须与房主一致；安装脚本会检查版本。所有参战者都应升级到 0.2.5，不混用旧版。

## 首次安装：使用完整包

1. 关闭丝之歌。保留自己的正式 Steam 安装，选一个不存在的新目录作为测试副本，预留约一份游戏本体所需的空间。不要选 Steam 游戏原目录、现有测试副本或链接/联接目录。
2. 在解压后的完整包目录打开 PowerShell，按自己电脑的实际位置替换下面两条路径：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test-025' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-TestCopy.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Hollow Knight Silksong' -TargetDir 'D:\Silksong-LoomCoop-Test-025'
```

脚本验证游戏/包哈希后复制基础游戏并安装模组，不改源游戏，不导入源目录的 MelonLoader、Mods 或其他旧模组。目标已经存在时会拒绝，不能强行覆盖。出现版本不一致或哈希失败时保留报错，先解决问题，不绕过检查。

3. 保持自己的 Steam 在线。在新测试目录运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'D:\Silksong-LoomCoop-Test-025\Launch-Test.ps1'
```

每次从这个脚本启动：它先校验测试副本并备份系统存档，再启动对应测试游戏。不要改用 Steam 的“开始游戏”按钮，以免启动正式安装。

## 已有测试副本：使用更新包

两端先关闭游戏。确认目标根目录有 `LoomCoop-test-profile.txt`、`installed-sha256.json`、`Verify-TestCopy.ps1`、`Launch-Test.ps1`，然后在解压后的更新包目录运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test' -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

脚本核对旧版和新文件，备份系统存档、旧适配 DLL、配置、校验脚本、安装清单、日志和世界记录到测试目录 `LoomCoopTestData\hotfix-backup-时间`，再替换两份适配 DLL、更新清单及 `Verify-TestCopy.ps1`。发生安装错误时尝试回滚。不会删除已有世界，也不会把房主存档覆盖到客机。

更新完成后仍使用该副本的 `Launch-Test.ps1` 启动。旧配置里的 `RequiredPlayers = 2` 即使保留也不再生效，不需要手动改成 1。

## 启动检查与进入同一世界

- 游戏多人菜单/圣所提示应显示 `0.2.5`、`1～3 人，自适应人数`。
- `BepInEx\LogOutput.log` 应出现 `participants=dynamic(1-3); simulation=False`，没有适配插件加载异常。
- 配置必须保持 `EnableExperimentalRuntime=true`、`LocalFlowSimulation=false`、`AutoFlowSimulation=false`。不要打开模拟队友、自动判胜、调试秒杀或无敌来验证真实通关。
- 新房主在多人菜单勾选“下一次新建世界使用织忆圣所模式”后创建世界；已有联机圣所世界可直接继续，无需重建。客机加入房主的同一房间和世界，等待同版本握手，再由房主选择 Boss/难度。
- 只有房主一人也可开始真实挑战；两人/三人在场则等待本场所有参战者加载完成。房主控制 Boss 血量和判胜，原世界记录继续保留。

## 血量配置

关闭游戏后，在**房主测试副本** `BepInEx\config\local.loomcoop.experimental.cfg` 的 `[Cooperation]` 下设置：

```ini
BossHpOnePlayer = 1
BossHpTwoPlayers = 1.5
BossHpThreePlayers = 2
```

分别为单人、双人、三人相对基础血量的倍率。默认原初罪者为 1300 / 1950 / 2600；其他 Boss 按各自基础血量计算。允许 1～20，且人数增加时倍率不能降低。非整数血量向上取整。客机服从房主本场发送的倍率，不要求复制房主整份配置。

每场开战时锁定参战者和倍率；中途新加入的玩家先在大厅等待，下一场一起参加，不会让打到一半的 Boss 突然回血。参战者掉线仍取消本场并安全返回，再按新人数重新挑战。当前最多支持三名参战者。

插件修改实际 `hp/initHp`，并关闭本场 XvX 原有的额外伤害折算，避免重复放大。基础回复量/回复上限同步缩放。复杂 Boss 的脚本直接改血、阶段血线和特殊回血仍需实测，不宣称所有 Boss 的阶段机制都已验收。

## 推荐测试顺序

1. 一个人：苔藓之母素织 → 进入战场 → 取消返回 → 再次进入，确认无需第二人。
2. 两个人：同场加载，交替普攻，确认客机命中与回丝；日志 `PARTY HP` 应显示 `players=2; factor=1.5`（默认配置）。
3. 三个人可用时复测同样流程，默认 `players=3; factor=2`。
4. 战斗中客机退出，房主安全回大厅；重进后房主不退出世界也能再次开战。
5. 原初罪者等待完整开场，不按 F5；结束后两端操作/HUD/受伤正常。
6. 正常击杀返回，只增加一次通关，重启同一世界后次数和最好用时保留。记录每项通过、失败或未测。

## 出错与回退

先保留日志再重启。在解压后的完整包或更新包目录运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Collect-Diagnostics.ps1 -TestDir 'D:\Silksong-LoomCoop-Test'
```

该脚本生成本地诊断 ZIP，不上传、不包含存档。分享前检查日志内容，并说明 Boss、难度、谁是房主、人数、操作顺序及卡住画面。不要直接发 Steam 登录信息或整份存档。

更新回退：关闭游戏，用同一次 `hotfix-backup-时间` 中的 `LoomCoop` 两份 DLL、`installed-sha256.json`、`Verify-TestCopy.ps1` 恢复到对应位置，再运行恢复后的校验脚本。不要随意覆盖世界记录；插件回退通常不要求回退玩家数据。

已进行单人挑战后，旧 0.2.4 可能无法读取新增的一人场次回执；这时先完整保留 0.2.5 的世界记录，让 agent 处理兼容后再回退，不能直接删除新记录。

本版核心自动检查 171 项通过。运行时、安装验证及仍未验证的范围见 `validation.txt`。门后连战仍在后续开发，本包不包含该功能。
