# Called only after Install.ps1 validates the game, package and installed files,
# and creates a verified save backup. Preserve the first uninstall backup.
function Upgrade-InstalledBundle([string]$Game,[string]$Package,[string]$Backup,$State,$Payload) {
 $statePath=Join-Path $Game 'LoomCoop-Steam-install.json'
 $manifestPath=Join-Path $Game 'installed-sha256.json'
 $manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
 $entries=Get-Content -LiteralPath (Join-Path $Package 'upgrade-hashes.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 # OldHash maps a source version to its file hash. A version that is missing
 # there did not install the file, so the file is new for that upgrade.
 $replaced=@($entries | Where-Object {$_.OldHash.($State.Version)})
 $added=@($entries | Where-Object {!$_.OldHash.($State.Version)})
 $previous=Join-Path $Backup 'upgrade-original'
 New-Item -ItemType Directory -Path $previous | Out-Null
 foreach($name in @('LoomCoop-Steam-install.json','installed-sha256.json')){
  Copy-Item -LiteralPath (Join-Path $Game $name) -Destination $previous
 }
 foreach($entry in $replaced){
  $rows=@($manifest | Where-Object RelativePath -eq $entry.RelativePath)
  if($rows.Count -ne 1 -or $rows[0].SHA256 -ne $entry.OldHash.($State.Version)){throw 'Installed manifest does not match the supported upgrade source'}
  $copy=SafePath $previous $entry.RelativePath
  New-Item -ItemType Directory -Path (Split-Path -Parent $copy) -Force | Out-Null
  Copy-Item -LiteralPath (SafePath $Game $entry.RelativePath) -Destination $copy
 }
 $snapshot=@(Get-ChildItem -LiteralPath $previous -Recurse -File | ForEach-Object{[pscustomobject]@{RelativePath=$_.FullName.Substring($previous.Length+1);SHA256=(FileHash $_.FullName)}})
 VerifyFiles $previous $snapshot
 $journal=[pscustomobject]@{FromVersion=$State.Version;ToVersion=$BundleVersion;GameDir=$Game;OriginalUninstallBackup=$State.BackupDir;Status='Prepared'}
 JsonFile $journal (Join-Path $Backup 'upgrade-transaction.json')
 NoGame
 $created=@()
 try {
  foreach($entry in $added){
   $target=SafePath $Game $entry.RelativePath
   NoLinks $target
   $row=[pscustomobject]@{RelativePath=$entry.RelativePath;SHA256=@($Payload | Where-Object RelativePath -eq ('payload\'+$entry.RelativePath))[0].SHA256}
   if(Test-Path -LiteralPath $target){
    if((FileHash $target) -ne $row.SHA256){throw ('Unexpected existing file: '+$entry.RelativePath)}
   }else{
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    $created+=$target
    Copy-Item -LiteralPath (SafePath $Package ('payload\'+$entry.RelativePath)) -Destination $target
   }
   $State.InstalledFiles=@($State.InstalledFiles)+$row
   $manifest=@($manifest)+$row
  }
  foreach($entry in $replaced){
   Copy-Item -LiteralPath (SafePath $Package ('payload\'+$entry.RelativePath)) -Destination (SafePath $Game $entry.RelativePath) -Force
   $expected=@($Payload | Where-Object RelativePath -eq ('payload\'+$entry.RelativePath))
   @($State.InstalledFiles | Where-Object RelativePath -eq $entry.RelativePath)[0].SHA256=$expected[0].SHA256
   @($manifest | Where-Object RelativePath -eq $entry.RelativePath)[0].SHA256=$expected[0].SHA256
  }
  $State.Version=$BundleVersion
  JsonFile $manifest $manifestPath
  JsonFile $State $statePath
  VerifyFiles $Game $State.InstalledFiles
  & (Join-Path $Game 'Verify-TestCopy.ps1') -TestDir $Game
  $journal.Status='Installed';JsonFile $journal (Join-Path $Backup 'upgrade-transaction.json')
 }catch{
  $failure=$_
  # Only paths this run created, all absent beforehand. An empty new folder is harmless.
  foreach($target in $created){if(Test-Path -LiteralPath $target){Remove-Item -LiteralPath $target -Force}}
  foreach($entry in $replaced){Copy-Item -LiteralPath (SafePath $previous $entry.RelativePath) -Destination (SafePath $Game $entry.RelativePath) -Force}
  foreach($name in @('LoomCoop-Steam-install.json','installed-sha256.json')){Copy-Item -LiteralPath (Join-Path $previous $name) -Destination (Join-Path $Game $name) -Force}
  VerifyFiles $Game $snapshot.Where({$_.RelativePath -notin @('LoomCoop-Steam-install.json','installed-sha256.json')})
  $journal.Status='RolledBack';JsonFile $journal (Join-Path $Backup 'upgrade-transaction.json')
  throw ('Upgrade failed; previous files and metadata restored. Backup: '+$Backup+'. '+$failure)
 }
 Write-Host ('UPDATED '+$BundleVersion+': '+$Game)
 Write-Host ('SAVE + UPDATE BACKUP: '+$Backup)
 Write-Host ('Original uninstall backup kept: '+$State.BackupDir)
}
