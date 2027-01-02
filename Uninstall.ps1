[CmdletBinding(SupportsShouldProcess=$true)]
param([string]$GameDir)
. (Join-Path $PSScriptRoot 'Common.ps1')
NoGame
$game=ChooseGame $GameDir
NoLinks $game
$stateFile=Join-Path $game 'LoomCoop-Steam-install.json'
NoLinks $stateFile
$state=Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json
if($state.Version -notin @($UpgradeVersions+$BundleVersion) -or $state.GameDir -ne $game -or $state.Status -ne 'Installed'){throw 'Invalid installation state'}
$backup=[IO.Path]::GetFullPath($state.BackupDir)
NoLinks $backup -Recurse
$journal=Get-Content -LiteralPath (Join-Path $backup 'transaction.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($journal.GameDir -ne $game -or $journal.Status -ne 'Installed'){throw 'Backup transaction mismatch'}
foreach($name in @($journal.PayloadNames)+@($journal.OriginalNames)){
 if([IO.Path]::GetFileName($name) -ne $name -or $name -notin @('BepInEx','MelonLoader','Mods','Plugins','UserData','UserLibs','version.dll','dobby.dll','winhttp.dll','doorstop_config.ini','.doorstop_version','LoomCoop-test-profile.txt','steam_appid.txt','Verify-TestCopy.ps1','installed-sha256.json','game-version.json','LoomCoop-Steam-install.json')){throw 'Invalid backup entry'}
 NoLinks (SafePath $game $name) -Recurse
}
foreach($name in $journal.OriginalNames){if(!(Test-Path -LiteralPath (SafePath (Join-Path $backup 'original-files') $name))){throw ('Missing original backup: '+$name)}}
if(!$PSCmdlet.ShouldProcess($game,'Archive current bundle and restore previous loaders; keep current saves and world records')){return}
$removed=Join-Path $backup ('removed-bundle-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $removed | Out-Null
$archived=@();$restored=@()
try{
 foreach($name in $journal.PayloadNames){if(Test-Path -LiteralPath (SafePath $game $name)){Move-Verified -LiteralPath (SafePath $game $name) -Destination (Join-Path $removed $name);$archived+=$name}}
 foreach($name in $journal.OriginalNames){$restored+=$name;Copy-Item -LiteralPath (SafePath (Join-Path $backup 'original-files') $name) -Destination (Join-Path $game $name) -Recurse}
}catch{
 foreach($name in $restored){if(Test-Path -LiteralPath (SafePath $game $name)){Move-Verified -LiteralPath (SafePath $game $name) -Destination (Join-Path $removed ('restore-incomplete-'+$name))}}
 foreach($name in $archived){Move-Verified -LiteralPath (SafePath $removed $name) -Destination (Join-Path $game $name)}
 throw
}
$journal.Status='Uninstalled';JsonFile $journal (Join-Path $backup 'transaction.json')
Write-Host ('UNINSTALLED; previous mod environment restored. Backup: '+$backup)
Write-Host 'Current system saves and LoomCoopTestData were kept. Old saves were not restored over your new progress.'
