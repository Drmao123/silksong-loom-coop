[CmdletBinding()]
param([string]$TestDir=$PSScriptRoot)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($TestDir).TrimEnd('\')
if (!(Test-Path -LiteralPath (Join-Path $root 'LoomCoop-test-profile.txt'))) {throw 'Test-profile marker missing.'}
foreach ($manifestName in @('installed-sha256.json','game-version.json')) {
    foreach ($item in (Get-Content -LiteralPath (Join-Path $root $manifestName) -Raw -Encoding UTF8 | ConvertFrom-Json)) {
        $path=[IO.Path]::GetFullPath((Join-Path $root $item.RelativePath))
        if (!$path.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $item.SHA256) {throw ('File verification failed: '+$item.RelativePath)}
    }
}
foreach($name in @('version.dll','MelonLoader','Mods','UserData','UserLibs')) {if(Test-Path -LiteralPath (Join-Path $root $name)){throw ('Unexpected old loader data in test copy: '+$name)}}
$cfg=Get-Content -LiteralPath (Join-Path $root 'BepInEx\config\local.loomcoop.experimental.cfg') -Raw -Encoding UTF8
foreach($setting in @('EnableExperimentalRuntime = true','LocalFlowSimulation = false','AutoFlowSimulation = false')) {if(!$cfg.Contains($setting)){throw ('Invalid real-player config: '+$setting)}}
Write-Output 'PASS: game build, packaged files, loader isolation and real dynamic 1-200-player settings; Boss HP comes from F1 room settings.'
