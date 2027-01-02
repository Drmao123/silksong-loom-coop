[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$GameDir)
. (Join-Path $PSScriptRoot '..\Common.ps1')
$game = (Get-SilksongInstall $GameDir).Path
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$managed = Join-Path $game 'Hollow Knight Silksong_Data\Managed'
$core = Join-Path $root 'payload\BepInEx\core'
$xvx = Join-Path $root 'payload\BepInEx\plugins\XvX'
if (!(Test-Path -LiteralPath $core)) {
    throw 'Run Expand-Payload.ps1 first to extract the bundled reference dependencies.'
}
$target = Join-Path $root '.refs'
NoLinks $target -Recurse
New-Item -ItemType Directory -Path $target -Force | Out-Null
$managedNames = @(
    'Assembly-CSharp.dll','com.rlabrecque.steamworks.net.dll','mscorlib.dll','netstandard.dll',
    'Newtonsoft.Json.dll','PlayMaker.dll','System.Core.dll','System.dll','TeamCherry.TK2D.dll',
    'UnityEngine.AnimationModule.dll','UnityEngine.AssetBundleModule.dll','UnityEngine.AudioModule.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ImageConversionModule.dll','UnityEngine.TextRenderingModule.dll','UnityEngine.UIModule.dll',
    'UnityEngine.dll','UnityEngine.IMGUIModule.dll','UnityEngine.InputLegacyModule.dll',
    'UnityEngine.Physics2DModule.dll','UnityEngine.UI.dll'
)
$files = @($managedNames | ForEach-Object { Join-Path $managed $_ }) +
    @((Join-Path $core '0Harmony.dll'), (Join-Path $core 'BepInEx.dll'), (Join-Path $xvx 'SilksongMultiplayer.dll'))
foreach ($file in $files) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw ('Missing reference: ' + $file) }
}
foreach ($file in $files) { Copy-Item -LiteralPath $file -Destination $target -Force }
Write-Host ('Local references prepared in ' + $target + '. Do not commit this folder.')
