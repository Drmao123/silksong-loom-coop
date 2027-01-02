$ErrorActionPreference='Stop'
$BundleVersion='0.4.6'
# Older bundles that upgrade-hashes.json can update in place.
$UpgradeVersions=@('0.4.0','0.4.1','0.4.2','0.4.3','0.4.4','0.4.5')
function SafePath([string]$Root,[string]$Relative) {
 $rootFull=[IO.Path]::GetFullPath($Root).TrimEnd('\')
 if([IO.Path]::IsPathRooted($Relative)){throw 'Absolute manifest path rejected'}
 $path=[IO.Path]::GetFullPath((Join-Path $rootFull $Relative))
 if(!$path.StartsWith($rootFull+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Path escapes its root'}
 return $path
}
function NoLinks([string]$Path,[switch]$Recurse) {
 $probe=[IO.Path]::GetFullPath($Path)
 while($probe){
  if((Test-Path -LiteralPath $probe) -and ((Get-Item -LiteralPath $probe -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw ('Junction/symlink unsupported: '+$probe)}
  $next=Split-Path -Parent $probe
  if($next -eq $probe){break}; $probe=$next
 }
 if($Recurse -and (Test-Path -LiteralPath $Path)){
  # Inspect directories before descending; never traverse a reparse point.
  foreach($item in (Get-ChildItem -LiteralPath $Path -Force)){
   if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw ('Linked content unsupported: '+$item.FullName)}
   if($item.PSIsContainer){NoLinks $item.FullName -Recurse}
  }
 }
}
function Read-SteamKeyValues([string]$File) {
 # Read the actual object tree; do not match a nested backup's "path" or
 # "installdir" using a first-match search across the whole file.
 NoLinks $File
 if((Get-Item -LiteralPath $File).Length -gt 2097152){throw 'Steam metadata is too large'}
 $text=[IO.File]::ReadAllText($File)
 $tokens=[Collections.Generic.List[string]]::new()
 $pattern=[regex]'\G(?:\s+|//[^\r\n]*|"(?:\\.|[^"\\])*"|[{}])'
 $at=0
 while($at -lt $text.Length){
  $token=$pattern.Match($text,$at)
  if(!$token.Success){throw 'Malformed Steam metadata'}
  $value=$token.Value
  if($value[0] -eq '"' -or $value -eq '{' -or $value -eq '}'){$tokens.Add($value)}
  if($tokens.Count -gt 100000){throw 'Too many Steam metadata entries'}
  $at+=$value.Length
 }
 $tree=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
 $stack=[Collections.Generic.Stack[object]]::new();$stack.Push($tree)
 $at=0
 while($at -lt $tokens.Count){
  $key=$tokens[$at];$at++
  if($key -eq '}'){
   if($stack.Count -le 1){throw 'Unbalanced Steam metadata'}
   $null=$stack.Pop();continue
  }
  if($key[0] -ne '"' -or $at -ge $tokens.Count){throw 'Invalid Steam metadata key'}
  $key=[regex]::Replace($key.Substring(1,$key.Length-2),'\\(["\\])','$1')
  $parent=$stack.Peek()
  if($parent.ContainsKey($key)){throw 'Duplicate Steam metadata key'}
  $value=$tokens[$at];$at++
  if($value -eq '{'){
   if($stack.Count -ge 32){throw 'Steam metadata nesting is too deep'}
   $child=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
   $parent.Add($key,$child);$stack.Push($child)
  }elseif($value[0] -eq '"'){
   $parent.Add($key,[regex]::Replace($value.Substring(1,$value.Length-2),'\\(["\\])','$1'))
  }else{throw 'Invalid Steam metadata value'}
 }
 if($stack.Count -ne 1){throw 'Unbalanced Steam metadata'}
 return ,$tree
}
function Test-SteamLibraryRoot([string]$Path) {
 try{
  if(!$Path -or ![IO.Path]::IsPathRooted($Path)){return $false}
  $full=[IO.Path]::GetFullPath($Path).TrimEnd('\')
  # A library nested inside another installed app is a backup/content copy.
  if($full -match '(?i)(^|\\)steamapps\\(common|workshop)(\\|$)' -or $full -match '(?i)(^|\\)wallpaper_engine\\config_backups(\\|$)'){return $false}
  NoLinks $full
  return Test-Path -LiteralPath $full -PathType Container
 }catch{return $false}
}
function Get-SilksongInstall([string]$GameDir) {
 if(!$GameDir -or ![IO.Path]::IsPathRooted($GameDir)){throw 'Select the actual Steam Silksong folder, not the mod package or a backup.'}
 $game=[IO.Path]::GetFullPath($GameDir).TrimEnd('\')
 if([IO.Path]::GetFileName($game) -ieq 'Hollow Knight Silksong.exe'){$game=Split-Path -Parent $game}
 NoLinks $game
 $common=Split-Path -Parent $game
 $apps=Split-Path -Parent $common
 $library=Split-Path -Parent $apps
 if([IO.Path]::GetFileName($common) -ine 'common' -or [IO.Path]::GetFileName($apps) -ine 'steamapps' -or !(Test-SteamLibraryRoot $library)){
  throw 'Not the actual Steam game location. Use Steam > Silksong > Properties > Installed Files > Browse; Wallpaper/backup folders are excluded.'
 }
 $manifest=Join-Path $apps 'appmanifest_1030300.acf'
 if(!(Test-Path -LiteralPath $manifest -PathType Leaf)){throw 'Silksong Steam manifest appmanifest_1030300.acf is missing from this library.'}
 $data=Read-SteamKeyValues $manifest
 $app=$data['AppState']
 if($app -isnot [Collections.Generic.Dictionary[string,object]] -or $app['appid'] -isnot [string] -or $app['appid'] -cne '1030300'){
  throw 'Steam app ID does not identify Hollow Knight: Silksong (1030300).'
 }
 $name=$app['installdir']
 if($name -isnot [string] -or !$name -or $name -in @('.','..') -or $name.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or $name.Contains('\') -or $name.Contains('/')){
  throw 'Invalid Silksong install directory in Steam manifest.'
 }
 if((SafePath $common $name) -ine $game){throw 'Selected folder does not match the Silksong directory registered in Steam.'}
 foreach($file in @('Hollow Knight Silksong.exe','UnityPlayer.dll','Hollow Knight Silksong_Data\Managed\Assembly-CSharp.dll')){
  $path=SafePath $game $file;NoLinks $path
  if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw ('Incomplete Silksong installation: '+$file)}
 }
 [pscustomobject]@{Path=$game;AppId='1030300';Manifest=$manifest;BuildId=$app['buildid']}
}
function SteamCandidates([string[]]$Roots) {
 if(!$Roots){
  $Roots=@()
  # Prefer the live Steam client, then explicit Steam registry/library entries.
  foreach($process in (Get-Process -Name steam -ErrorAction SilentlyContinue)){
   try{if($process.Path){$Roots+=(Split-Path -Parent $process.Path)}}catch{}
  }
  foreach($key in @('HKCU:\Software\Valve\Steam','HKLM:\SOFTWARE\WOW6432Node\Valve\Steam','HKLM:\SOFTWARE\Valve\Steam')){
   $reg=Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
   if($reg){foreach($prop in @('SteamPath','InstallPath')){if($reg.$prop){$Roots+=([string]$reg.$prop)}}}
  }
  foreach($key in @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 1030300','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 1030300')){
   $reg=Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
   if($reg.InstallLocation){try{$info=Get-SilksongInstall ([string]$reg.InstallLocation);$Roots+=(Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $info.Path)))}catch{}}
  }
  if(${env:ProgramFiles(x86)}){$Roots+=(Join-Path ${env:ProgramFiles(x86)} 'Steam')}
  foreach($drive in (Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' -ErrorAction SilentlyContinue)){
   $Roots+=($drive.DeviceID+'\SteamLibrary');$Roots+=($drive.DeviceID+'\Steam')
  }
 }
 $libraries=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 foreach($root in $Roots){
  if(!(Test-SteamLibraryRoot $root)){continue}
  $root=[IO.Path]::GetFullPath($root).TrimEnd('\');$null=$libraries.Add($root)
  foreach($relative in @('steamapps\libraryfolders.vdf','config\libraryfolders.vdf')){
   $vdf=Join-Path $root $relative
   if(!(Test-Path -LiteralPath $vdf -PathType Leaf)){continue}
   try{
    $data=Read-SteamKeyValues $vdf;$folders=$data['libraryfolders']
    if($folders -isnot [Collections.Generic.Dictionary[string,object]]){continue}
    foreach($item in $folders.GetEnumerator()){
     if($item.Key -notmatch '^\d+$'){continue}
     $path=if($item.Value -is [string]){$item.Value}elseif($item.Value -is [Collections.Generic.Dictionary[string,object]]){$item.Value['path']}else{$null}
     if($path -is [string] -and (Test-SteamLibraryRoot $path)){$null=$libraries.Add([IO.Path]::GetFullPath($path).TrimEnd('\'))}
    }
   }catch{Write-Verbose ('Skipped invalid Steam library metadata: '+$vdf)}
  }
 }
 $found=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 foreach($library in $libraries){
  $manifest=Join-Path $library 'steamapps\appmanifest_1030300.acf'
  if(!(Test-Path -LiteralPath $manifest -PathType Leaf)){continue}
  try{
   $data=Read-SteamKeyValues $manifest;$app=$data['AppState']
   if($app -isnot [Collections.Generic.Dictionary[string,object]] -or $app['installdir'] -isnot [string]){continue}
   $candidate=Get-SilksongInstall (SafePath (Join-Path $library 'steamapps\common') $app['installdir'])
   $null=$found.Add($candidate.Path)
  }catch{Write-Verbose ('Skipped non-Silksong/incomplete/backup candidate in '+$library)}
 }
 foreach($candidate in ($found | Sort-Object)){Write-Output $candidate}
}
function ChooseGame([string]$GameDir) {
 if($GameDir){return (Get-SilksongInstall $GameDir.Trim('"')).Path}
 $choices=@(SteamCandidates)
 if($choices.Count -eq 1){Write-Host ('Found Hollow Knight: Silksong [Steam 1030300]: '+$choices[0]);return $choices[0]}
 if($choices.Count -gt 1){
  for($i=0;$i -lt $choices.Count;$i++){Write-Host ('['+($i+1)+'] Hollow Knight: Silksong [Steam 1030300] - '+$choices[$i])}
  $choice=Read-Host 'Multiple verified Silksong installs found. Enter number'
  $number=0
  if([int]::TryParse($choice,[ref]$number) -and $number -ge 1 -and $number -le $choices.Count){return (Get-SilksongInstall $choices[$number-1]).Path}
  throw 'Invalid selection; nothing installed'
 }
 Write-Host 'No verified Steam Silksong install was found. No files have been changed.'
 Write-Host 'In Steam, open Silksong > Properties > Installed Files > Browse. Copy that folder path.'
 $manual=(Read-Host 'Paste the actual Silksong folder (not the mod package/Wallpaper/backup)').Trim('"')
 if(!$manual){throw 'No game selected'}
 (Get-SilksongInstall $manual).Path
}
function VerifyFiles([string]$Root,$Rows) {
 # PS 5.1's Get-FileHash module can inherit WhatIf during first import and
 # suppress its internal property lookup. This scope performs reads only.
 $WhatIfPreference=$false
 foreach($row in $Rows){
  $file=SafePath $Root $row.RelativePath
  NoLinks $file
  if(!(Test-Path -LiteralPath $file -PathType Leaf) -or (FileHash $file) -ne $row.SHA256){throw ('File/version mismatch: '+$file)}
 }
}
function FileHash([string]$File) {
 $stream=[IO.File]::OpenRead($File); $sha=[Security.Cryptography.SHA256]::Create()
 try {return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}
 finally {$sha.Dispose();$stream.Dispose()}
}
function NoGame {
 if(Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue){throw 'Save and close all Silksong instances, then retry. Nothing installed.'}
}
function JsonFile($Value,[string]$File){$Value | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $File -Encoding UTF8}
function Move-Verified([string]$LiteralPath,[string]$Destination) {
 $src=[IO.Path]::GetFullPath($LiteralPath).TrimEnd('\')
 $dst=[IO.Path]::GetFullPath($Destination).TrimEnd('\')
 if($src -eq [IO.Path]::GetPathRoot($src).TrimEnd('\') -or $src -eq $dst -or $dst.StartsWith($src+'\',[StringComparison]::OrdinalIgnoreCase) -or $src.StartsWith($dst+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe archive path'}
 NoLinks $src -Recurse; NoLinks $dst
 if(Test-Path -LiteralPath $dst){throw ('Archive destination exists: '+$dst)}
 $folder=(Get-Item -LiteralPath $src -Force).PSIsContainer
 Copy-Item -LiteralPath $src -Destination $dst -Recurse -Force
 if($folder){
  $rows=@(Get-ChildItem -LiteralPath $src -Recurse -File -Force | ForEach-Object{[pscustomobject]@{RelativePath=$_.FullName.Substring($src.Length+1);SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
  VerifyFiles $dst $rows
 }elseif((Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash){throw 'Archive copy mismatch'}
 # Both absolute paths were checked, links rejected, and the copy verified.
 # Copy + remove also works when Steam and the mod folder use different drives.
 Remove-Item -LiteralPath $src -Recurse -Force
}
function BackupSaves([string]$Backup,[string]$Game) {
 $saveRoot=Join-Path $env:USERPROFILE 'AppData\LocalLow\Team Cherry\Hollow Knight Silksong'
 if(Test-Path -LiteralPath $saveRoot){
  NoLinks $saveRoot -Recurse
  Copy-Item -LiteralPath $saveRoot -Destination (Join-Path $Backup 'system-saves') -Recurse
 }else{Set-Content -LiteralPath (Join-Path $Backup 'NO-SYSTEM-SAVES.txt') -Value 'No system save directory existed at install time.'}
 if(Test-Path -LiteralPath (Join-Path $Game 'LoomCoopTestData')){
  NoLinks (Join-Path $Game 'LoomCoopTestData') -Recurse
  Copy-Item -LiteralPath (Join-Path $Game 'LoomCoopTestData') -Destination (Join-Path $Backup 'LoomCoopTestData') -Recurse
 }
 $rows=@(Get-ChildItem -LiteralPath $Backup -Recurse -File -Force | ForEach-Object{[pscustomobject]@{RelativePath=$_.FullName.Substring($Backup.Length+1);SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
 JsonFile $rows (Join-Path $Backup 'save-backup-sha256.json')
 VerifyFiles $Backup $rows
}
