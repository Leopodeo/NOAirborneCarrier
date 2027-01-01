#requires -Version 5.1
<#
.SYNOPSIS
Build a verified, drag-and-drop ZIP from the existing shipping build.
.EXAMPLE
$release = & .\Tools\Release.ps1
& .\Tools\Install.ps1 -Archive $release.Archive -Game 'D:\SteamLibrary\steamapps\common\Nuclear Option'
#>
[CmdletBinding()]
param([ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$Version = '1.4.1')

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'Build'
$out = Join-Path $root 'Release'
$packageName = "NOAirborneCarrier-$Version"
$archive = Join-Path $out "$packageName.zip"
$id = [guid]::NewGuid().ToString('N')
$pending = Join-Path $out "$packageName.$id.partial"

# Build can contain local test binaries. Never enumerate its contents.
$sources = [ordered]@{
    'README.md'   = Join-Path $root 'README.md'
    'Install.ps1' = Join-Path $PSScriptRoot 'Install.ps1'
}
foreach ($name in 'NOAirborneCarrier.dll', 'Palisade.airframe', 'Palisade.png', 'Palisade.paint',
                  'Palisade.zones', 'Palisade.bridge', 'Palisade.cabin') {
    $sources["BepInEx/plugins/NOAirborneCarrier/$name"] = Join-Path $build $name
}

function Assert-ReleasePath([string]$Path, [bool]$Directory) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -ne $Directory -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected file type or link at $Path"
    }
    if (!$Directory -and !$item.Length) { throw "Empty release input at $Path" }
}

Assert-ReleasePath $build $true
foreach ($source in $sources.Values) { Assert-ReleasePath $source $false }
# Read assembly metadata only. A stale Build must never acquire the new release label.
$identity = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $build 'NOAirborneCarrier.dll'))
if ($identity.Name -cne 'NOAirborneCarrier' -or $identity.Version -ne [version]"$Version.0") {
    throw "Expected NOAirborneCarrier $Version.0, found $($identity.Name) $($identity.Version). Rebuild before packaging."
}
[void][IO.Directory]::CreateDirectory($out)
Assert-ReleasePath $out $true

function New-ReleaseEntry([string]$Name) {
    # Textures and icons already contain compressed data.
    $level = [IO.Compression.CompressionLevel]::Optimal
    if ($Name -match '\.(paint|cabin|zones|png)$') { $level = [IO.Compression.CompressionLevel]::NoCompression }
    $entry = $zip.CreateEntry($Name, $level)
    $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
    return $entry.Open()
}

$zip = [IO.Compression.ZipFile]::Open($pending, [IO.Compression.ZipArchiveMode]::Create)
try {
    try {
        $lines = foreach ($name in $sources.Keys) {
            $source = [IO.File]::OpenRead($sources[$name])
            try {
                $hash = (Get-FileHash -InputStream $source -Algorithm SHA256).Hash
                $source.Position = 0
                $entry = New-ReleaseEntry $name
                try { $source.CopyTo($entry) } finally { $entry.Dispose() }
                "$hash  $name"
            } finally { $source.Dispose() }
        }
        $bytes = [Text.Encoding]::ASCII.GetBytes(($lines -join "`n") + "`n")
        $entry = New-ReleaseEntry 'SHA256SUMS.txt'
        try { $entry.Write($bytes, 0, $bytes.Length) } finally { $entry.Dispose() }
    } finally { $zip.Dispose() }

    # Re-open and verify every ZIP member before publishing the archive.
    & (Join-Path $PSScriptRoot 'Install.ps1') -Archive $pending -VerifyOnly | Out-Null
    $digest = (Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash
    $previous = $null
    if (Test-Path -LiteralPath $archive) {
        Assert-ReleasePath $archive $false
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $digest) {
            $previous = Join-Path $out "$packageName.previous-$id.zip"
            [IO.File]::Replace($pending, $archive, $previous)
        }
    } else {
        [IO.File]::Move($pending, $archive)
    }
    [pscustomobject]@{
        Package = $packageName
        Archive = $archive
        SHA256 = $digest
        Bytes = (Get-Item -LiteralPath $archive).Length
        Previous = $previous
    }
} finally {
    if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) }
}
