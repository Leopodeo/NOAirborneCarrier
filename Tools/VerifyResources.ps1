param([ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$Version = '1.3.0')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$required=[ordered]@{
  'AC91.Wing'=Join-Path $root 'Art/Over the gulf.png'
  'AC91.Lift'=Join-Path $root 'Art/Lowering.png'
  'AC91.Mechanics'=Join-Path $root 'Art/Mechanics.pcm'
  'AC91.Turntable'=Join-Path $root 'Art/Palisade.turn'
  'AC91.Engines'=Join-Path $root 'Art/Palisade.engines'
}
$file=Join-Path $root 'Build/NOAirborneCarrier.dll'
# Inspect the plugin's resource directory without loading game dependencies.
$dll=[System.Reflection.Assembly]::Load([IO.File]::ReadAllBytes($file))
$identity=$dll.GetName()
if($identity.Name -cne 'NOAirborneCarrier' -or $identity.Version -ne [version]"$Version.0"){
  throw "Expected NOAirborneCarrier $Version.0, found $($identity.Name) $($identity.Version)."
}
$names=$dll.GetManifestResourceNames()
foreach($id in $names){
  if($id -cnotin $required.Keys){throw "Unexpected resource $id"}
}
foreach($id in $required.Keys){
  if($id -cnotin $names){throw "Missing resource $id"}
  $source=Get-FileHash -LiteralPath $required[$id]
  $data=$dll.GetManifestResourceStream($id)
  try {
    if(!$data.Length){throw "Empty resource $id"}
    $actual=Get-FileHash -InputStream $data
    if($source.Hash -ne $actual.Hash){throw "Stale resource $id"}
    Write-Output "Verified $id, $($data.Length) bytes"
  } finally {$data.Dispose()}
}
if($required.Count -ne $names.Length){throw 'Duplicate embedded resources'}
foreach($ext in 'airframe','bridge','cabin','paint','png','zones'){
  $asset=Get-FileHash -LiteralPath (Join-Path $root "Art/Palisade.$ext")
  $copy=Get-FileHash -LiteralPath (Join-Path $root "Build/Palisade.$ext")
  if($asset.Hash -ne $copy.Hash){throw "Stale art file $ext"}
}
Write-Output ("Verified " + $identity.Name + " " + $identity.Version + " and six current art files.")

