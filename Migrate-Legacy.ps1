# Run only after NoGame and BackupSaves. Read the verified backup snapshot,
# never modify the original XvXMultiplayer directory or rename save IDs.
function Import-LegacyMultiplayer([string]$Backup,[string]$Game) {
 $legacy=SafePath $Backup 'system-saves\XvXMultiplayer'
 $destination=SafePath $Game 'LoomCoopTestData\XvX'
 NoLinks $destination -Recurse
 $rows=New-Object 'System.Collections.Generic.List[object]'
 $report=[pscustomobject]@{Revision=2;Status='Planning';Copied=0;Identical=0;Conflicts=0;Invalid=0;Entries=@()}
 $reportFile=Join-Path $Backup 'migration-report.json'
 if(Test-Path -LiteralPath $legacy){
  NoLinks $legacy -Recurse
  foreach($account in (Get-ChildItem -LiteralPath $legacy -Directory)){
   $steamId=[UInt64]0
   if($account.Name -notmatch '^[0-9]{1,20}$' -or ![UInt64]::TryParse($account.Name,[ref]$steamId) -or $steamId -eq 0){continue}
   foreach($kind in @('characters','worlds')){
    $folder=SafePath $account.FullName $kind
    if(!(Test-Path -LiteralPath $folder)){continue}
    foreach($file in (Get-ChildItem -LiteralPath $folder -File -Filter '*.json')){
     $id=[Guid]::Empty; $name=''; $errorText=''
     try{
      if(![Guid]::TryParseExact($file.BaseName,'N',[ref]$id)){throw 'Filename is not a save GUID'}
      $data=Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
      if($null -eq $data -or $data -is [Array] -or $data -isnot [PSCustomObject]){throw 'Save is not a JSON object'}
      if($data.Id -and $data.Id -ne $file.BaseName){throw 'Internal save ID differs from filename'}
      $name=[string]$data.Name
     }catch{$errorText=$_.Exception.Message}
     $relative=$account.Name+'\'+$kind+'\'+$file.Name
     if($errorText){
      $rows.Add([pscustomobject]@{RelativePath=$relative;Name=$name;Status='Invalid';Reason=$errorText;SHA256=''})
      continue
     }
     $target=SafePath $destination $relative
     $hash=FileHash $file.FullName
     $primaryConflict=(Test-Path -LiteralPath $target) -and (FileHash $target) -ne $hash
     foreach($candidate in @($file.FullName,($file.FullName+'.bak'))){
      if(!(Test-Path -LiteralPath $candidate)){continue}
      $rel=$account.Name+'\'+$kind+'\'+[IO.Path]::GetFileName($candidate)
      $dest=SafePath $destination $rel
      $candidateHash=FileHash $candidate
      $status='Pending';$reason=''
      if($primaryConflict){$status='Conflict';$reason='Existing primary save has different contents; entire entry left unchanged'}
      elseif(Test-Path -LiteralPath $dest){
       if((FileHash $dest) -eq $candidateHash){$status='Identical'}else{$status='Conflict';$reason='Existing file has different contents'}
      }
      if($candidate.EndsWith('.bak',[StringComparison]::OrdinalIgnoreCase)){
       try{
        $bak=Get-Content -LiteralPath $candidate -Raw -Encoding UTF8 | ConvertFrom-Json
        if($null -eq $bak -or $bak -isnot [PSCustomObject] -or ($bak.Id -and $bak.Id -ne $file.BaseName)){throw 'Invalid backup save ID/object'}
       }catch{$status='Invalid';$reason=$_.Exception.Message}
      }
      $rows.Add([pscustomobject]@{RelativePath=$rel;Name=$name;Status=$status;Reason=$reason;SHA256=$candidateHash})
     }
    }
   }
  }
 }
 $report.Entries=@($rows.ToArray())
 JsonFile $report $reportFile
 try{
  foreach($entry in $rows){
   if($entry.Status -ne 'Pending'){continue}
   $source=SafePath $legacy $entry.RelativePath
   $dest=SafePath $destination $entry.RelativePath
   NoLinks $dest
   if(Test-Path -LiteralPath $dest){
    if((FileHash $dest) -eq $entry.SHA256){$entry.Status='Identical'}else{$entry.Status='Conflict';$entry.Reason='Destination appeared after planning; left unchanged'}
    continue
   }
   New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
   $temp=$dest+'.loom-migrate-'+[Guid]::NewGuid().ToString('N')+'.tmp'
   try{
    [IO.File]::Copy($source,$temp,$false)
    if((FileHash $temp) -ne $entry.SHA256){throw 'Staged migration copy hash mismatch'}
    # Same-volume rename: cannot replace an existing destination. Interrupted
    # writes leave only .tmp files, never partial playable .json files.
    [IO.File]::Move($temp,$dest)
   }catch{
    if(Test-Path -LiteralPath $dest){
     $entry.Status='Conflict';$entry.Reason='Destination appeared during copy; left unchanged'
     JsonFile $report $reportFile
     continue
    }
    throw
   }
   $entry.Status='Copied'
   JsonFile $report $reportFile
  }
  $report.Status='Completed'
 }catch{
  $report.Status='Failed';JsonFile $report $reportFile
  throw
 }
 $report.Copied=@($rows | Where-Object Status -eq 'Copied').Count
 $report.Identical=@($rows | Where-Object Status -eq 'Identical').Count
 $report.Conflicts=@($rows | Where-Object Status -eq 'Conflict').Count
 $report.Invalid=@($rows | Where-Object Status -eq 'Invalid').Count
 JsonFile $report $reportFile
 Write-Host ('LEGACY MIGRATION: copied='+$report.Copied+'; identical='+$report.Identical+'; conflicts='+$report.Conflicts+'; invalid='+$report.Invalid)
 Write-Host ('Migration report: '+$reportFile)
 if($report.Conflicts -or $report.Invalid){Write-Warning 'Some legacy files were not imported. Current saves were kept. Inspect migration-report.json; original files are in system-saves.'}
}
