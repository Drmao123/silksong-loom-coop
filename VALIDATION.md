# 0.4.6 validation

- Built against public reference assemblies, not the live game: zero errors. 621 Core checks passed.
- Every Godhome member that LoomCoop binds by name resolves in the official 0.28.5 DLL. Bundled Godhome files match the official release byte for byte.
- PowerShell 7 with a simulated Steam library: clean installation, repeat installation, upgrades, rollback, refusal of modified files and uninstall passed. Not run on Windows PowerShell 5.1.
- No in-game or multiplayer test was performed.

# 0.4.5 validation

- Release build: zero warnings/errors. 621 Core checks passed, including all three local dress policies, custom skin exclusion and two-view independence.
- Windows PowerShell 5.1: clean 0.4.4 -> 0.4.5 fixture, WhatIf no mutation, preserved current configuration/world/save data, backup verified, original uninstall pointer retained, repeat installation, uninstall restoration, injected post-copy failure rollback, unknown prior DLL rejected. Upgrade replaces two existing DLLs and adds ten Wardrobe service/resource files.
- Native Unity startup: SilksongWardrobe Coop Adapter 0.4.5 and LoomCoop 0.4.5 loaded successfully, simulation=False. Actual upstream compute shader prepared all four Knight dress atlases.
- Native inactive-renderer checks: Original/BlueTeammates/BlueSelf, shared-material isolation across two renderers, custom texture handoff, returning to native texture and preservation of unrelated MaterialPropertyBlock values all passed. Tests do not modify the hero, saves or network.
- Actual menu: three modes and original custom-skin entry opened. Selecting BlueSelf saved the local choice and updated the menu label. Entering the sanctum with the dedicated test character displayed the blue dress and unchanged head.
- After testing, development diagnostics were disabled and the prior local configuration restored. Public payload has diagnostics off by default and uses Original as the initial display mode.
- No two-computer multiplayer acceptance was performed. Remote animation variants, imported skin combinations and both machines selecting different local modes remain live acceptance items. No new appearance mode is published by the adapter to Steam or to peer packets; the existing imported-skin synchronization remains active.

The bundle contains no personal saves, logs, backups or native game executable. Share this ZIP, not an installer directory that has already generated Backups.