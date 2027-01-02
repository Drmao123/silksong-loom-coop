# 0.3.9.1 独立副本更新包

此包用于已有独立测试副本；Steam 原版一键安装请使用 Steam-OneClick 包。
关闭游戏，解压本包，运行：

powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Apply-Hotfix.ps1 -TestDir 'D:\Silksong-LoomCoop-Package-QA-20261228'

替换成你的真实独立副本路径，先加 -WhatIf 可预检。安装器备份旧 DLL、存档、记录和配置；不用于正式 Steam 目录。

新建世界按钮改为上排导入/导出/删除、下排新建/新建圣所；取消下一次勾选，直接创建并选中圣所。去除三人限制，按原 XvX Steam 房间容量200作技术边界，四人以上仅离线检查，未实机验证流畅性。血量加成、阶段比例、连战和记录按实际名单。所有人必须使用完全相同的0.3.9.1。保留先前039的修正。
