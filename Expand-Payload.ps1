[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$distribution = SafePath $root 'distribution'
NoLinks $distribution -Recurse
$manifest = Get-Content -LiteralPath (Join-Path $distribution 'parts.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$expected = Get-Content -LiteralPath (Join-Path $root 'payload-sha256.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$payload = SafePath $root 'payload'
function Test-Payload {
    NoLinks $payload -Recurse
    VerifyFiles $root $expected
    $actual = @(Get-ChildItem -LiteralPath $payload -Recurse -File -Force)
    if ($actual.Count -ne @($expected).Count) { throw 'Unexpected files in the extracted payload. Move the generated payload folder aside and retry.' }
}
if (Test-Path -LiteralPath $payload) {
    Test-Payload
    Write-Host 'Existing payload verified.'
    return
}
if (@($manifest.Parts).Count -lt 1) { throw 'Missing payload parts.' }
foreach ($part in $manifest.Parts) {
    if ($part.Name -notmatch '^payload-[0-9]{2}\.bin$') { throw 'Invalid payload part name.' }
    $file = SafePath $distribution $part.Name
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (FileHash $file) -ne $part.SHA256) {
        throw ('Missing or damaged payload part: ' + $part.Name + '. Download and extract the complete repository again.')
    }
}
$tempName = '.unpack-' + [Guid]::NewGuid().ToString('N')
$temp = SafePath $root $tempName
New-Item -ItemType Directory -Path $temp | Out-Null
NoLinks $temp
$archive = SafePath $temp 'payload.zip'
$output = [IO.File]::Create($archive)
try {
    foreach ($part in $manifest.Parts) {
        $input = [IO.File]::OpenRead((SafePath $distribution $part.Name))
        try { $input.CopyTo($output) } finally { $input.Dispose() }
    }
} finally { $output.Dispose() }
if ((FileHash $archive) -ne $manifest.ArchiveSHA256) { throw ('Archive checksum failed. Temporary folder kept: ' + $temp) }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $zip.Entries) {
        $name = $entry.FullName.Replace('/', '\')
        if (!$name.StartsWith('payload\', [StringComparison]::OrdinalIgnoreCase) -or
            $name -match '(^|\\)\.\.?($|\\)' -or [IO.Path]::IsPathRooted($name) -or
            !$seen.Add($name) -or (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000) {
            throw ('Unsafe archive entry: ' + $entry.FullName)
        }
        $null = SafePath $temp $name
    }
    if ($zip.Entries.Count -ne @($expected).Count) { throw 'Unexpected archive file count.' }
} finally { $zip.Dispose() }
[IO.Compression.ZipFile]::ExtractToDirectory($archive, $temp)
VerifyFiles $temp $expected
[IO.Directory]::Move((SafePath $temp 'payload'), $payload)
[IO.File]::Delete($archive)
[IO.Directory]::Delete($temp)
Test-Payload
Write-Host 'Payload extracted and verified.'
