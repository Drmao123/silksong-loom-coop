[CmdletBinding(SupportsShouldProcess=$true)]
param([string]$GameDir)
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'Migrate-Legacy.ps1')
. (Join-Path $PSScriptRoot 'Upgrade-Bundle.ps1')
NoGame
$game=ChooseGame $GameDir
$package=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
if($package -eq $game -or $package.StartsWith($game+'\',[StringComparison]::OrdinalIgnoreCase) -or $game.StartsWith($package+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Extract the mod package outside the game folder.'}
NoLinks $game
NoLinks $package
$versions=Get-Content -LiteralPath (Join-Path $package 'game-version.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$payload=Get-Content -LiteralPath (Join-Path $package 'payload-sha256.json') -Raw -Encoding UTF8 | ConvertFrom-Json
VerifyFiles $game $versions
VerifyFiles $package $payload
$stateFile=Join-Path $game 'LoomCoop-Steam-install.json'
$state=$null
$upgrade=$false
if(Test-Path -LiteralPath $stateFile){
 NoLinks $stateFile
 $state=Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json
 if($state.Version -notin @($UpgradeVersions+$BundleVersion) -or $state.GameDir -ne $game -or $state.Status -ne 'Installed'){throw 'Different/invalid bundle state. Keep the current installation and ask for a compatible upgrade.'}
 VerifyFiles $game $state.InstalledFiles
 $upgrade=$state.Version -in $UpgradeVersions
 $upgradeRows=Get-Content -LiteralPath (Join-Path $package 'upgrade-hashes.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 if(@($upgradeRows).Count -lt 1 -or @($upgradeRows.RelativePath | Select-Object -Unique).Count -ne @($upgradeRows).Count){throw 'Invalid upgrade file list'}
 $expected=@($payload | Where-Object RelativePath -notlike 'payload\BepInEx\config\*')
 foreach($row in $expected){
  $relative=$row.RelativePath.Substring(8)
  $old=@($state.InstalledFiles | Where-Object RelativePath -eq $relative)
  $from=@($upgradeRows | Where-Object RelativePath -eq $relative)
  $hash=$row.SHA256
  if($upgrade -and $from.Count -eq 1){
   $hash=$from[0].OldHash.($state.Version)
   if(!$hash){
    # New since that version: it must not replace a file that the old one did not install.
    # An identical copy, such as music a player added by hand, is fine.
    $target=SafePath $game $relative
    if($old.Count -ne 0 -or ((Test-Path -LiteralPath $target) -and (FileHash $target) -ne $row.SHA256)){throw ('Unexpected existing file: '+$relative+'. Keep the current files and request a compatible upgrade.')}
    continue
   }
  }
  if($old.Count -ne 1 -or $old[0].SHA256 -ne $hash){throw 'Installed bundle revision differs. Keep the current files and request a compatible upgrade.'}
 }
}
$tops=@(Get-ChildItem -LiteralPath (Join-Path $package 'payload') -Force | ForEach-Object {$_.Name})
$support=@('Verify-TestCopy.ps1','installed-sha256.json','game-version.json','LoomCoop-Steam-install.json')
$conflicts=@('BepInEx','MelonLoader','Mods','Plugins','UserData','UserLibs','version.dll','dobby.dll','winhttp.dll','doorstop_config.ini','.doorstop_version','LoomCoop-test-profile.txt','steam_appid.txt')+$support
foreach($unknown in @('dxgi.dll','dinput8.dll','winmm.dll')){if(Test-Path -LiteralPath (Join-Path $game $unknown)){throw ('Other proxy loader detected: '+$unknown+'. Keep it and resolve compatibility first.')}}
foreach($name in $conflicts){NoLinks (SafePath $game $name) -Recurse}
if(!$PSCmdlet.ShouldProcess($game,('Back up saves into this mod package, install or upgrade bundled LoomCoop '+$BundleVersion+' while preserving existing worlds'))){return}
$backup=Join-Path $package ('Backups\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
NoLinks (Split-Path -Parent $backup)
New-Item -ItemType Directory -Path $backup | Out-Null
BackupSaves $backup $game
if($state){
 if($upgrade){Upgrade-InstalledBundle $game $package $backup $state $payload}
 Import-LegacyMultiplayer $backup $game
 Write-Host ('Installed and verified '+$BundleVersion+'. Migration checked. New save backup: '+$backup); return
}
$original=Join-Path $backup 'original-files'
New-Item -ItemType Directory -Path $original | Out-Null
$existing=@($conflicts | Select-Object -Unique | Where-Object {Test-Path -LiteralPath (Join-Path $game $_)})
$installed=@($payload | Where-Object RelativePath -notlike 'payload\BepInEx\config\*' | ForEach-Object{[pscustomobject]@{RelativePath=$_.RelativePath.Substring(8);SHA256=$_.SHA256}})
$journal=[pscustomobject]@{Version=$BundleVersion;GameDir=$game;BackupDir=$backup;OriginalNames=$existing;PayloadNames=@($tops+$support | Select-Object -Unique);Status='Preparing';InstalledFiles=$installed}
JsonFile $journal (Join-Path $backup 'transaction.json')
$moved=@(); $touched=@()
try {
 foreach($name in $existing){Move-Verified -LiteralPath (SafePath $game $name) -Destination (Join-Path $original $name);$moved+=$name}
 foreach($name in $tops){$touched+=$name;Copy-Item -LiteralPath (SafePath (Join-Path $package 'payload') $name) -Destination (Join-Path $game $name) -Recurse -Force}
 foreach($name in @('Verify-TestCopy.ps1','game-version.json')){$touched+=$name;Copy-Item -LiteralPath (Join-Path $package $name) -Destination (Join-Path $game $name)}
 $touched+='installed-sha256.json';JsonFile $installed (Join-Path $game 'installed-sha256.json')
 & (Join-Path $game 'Verify-TestCopy.ps1') -TestDir $game
 Import-LegacyMultiplayer $backup $game
 $journal.Status='Installed';$touched+='LoomCoop-Steam-install.json';JsonFile $journal $stateFile
 JsonFile $journal (Join-Path $backup 'transaction.json')
 Write-Host ('INSTALLED '+$BundleVersion+': '+$game)
 Write-Host ('SAVE + MOD BACKUP: '+$backup)
 Write-Host ('Start the game normally from Steam. All players must use '+$BundleVersion+'.')
}catch{
 $failure=$_
 $failed=Join-Path $backup 'failed-install'
 New-Item -ItemType Directory -Path $failed -Force | Out-Null
 foreach($name in @($touched | Select-Object -Unique)){if(Test-Path -LiteralPath (SafePath $game $name)){Move-Verified -LiteralPath (SafePath $game $name) -Destination (Join-Path $failed $name)}}
 foreach($name in $moved){Move-Verified -LiteralPath (SafePath $original $name) -Destination (Join-Path $game $name)}
 $journal.Status='RolledBack';JsonFile $journal (Join-Path $backup 'transaction.json')
 throw ('Install failed; original mod files restored. Backup retained: '+$backup+'. '+$failure)
}
