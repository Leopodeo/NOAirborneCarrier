#requires -Version 5.1
<#
.SYNOPSIS
Verify or install the Palisade package for Nuclear Option with BepInEx 5.
.EXAMPLE
.\Install.ps1 -Game 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
.EXAMPLE
.\Install.ps1 -VerifyOnly
.EXAMPLE
.\Tools\Install.ps1 -Archive '.\Release\NOAirborneCarrier-1.5.1.zip' -Game 'D:\SteamLibrary\steamapps\common\Nuclear Option'
#>
[CmdletBinding(DefaultParameterSetName='Install')]
param(
    [Parameter(Mandatory, ParameterSetName='Install')][string]$Game,
    [Parameter(Mandatory, ParameterSetName='Verify')][switch]$VerifyOnly,
    [string]$Archive
)

$ErrorActionPreference = 'Stop'
$prefix = 'BepInEx/plugins/NOAirborneCarrier/'
# The package can only write these seven names. Commit the DLL last.
$payload = @('Palisade.airframe', 'Palisade.png', 'Palisade.paint', 'Palisade.zones',
             'Palisade.bridge', 'Palisade.cabin', 'NOAirborneCarrier.dll')
$expected = @('README.md', 'Install.ps1') + @($payload | ForEach-Object { "$prefix$_" })
$manifest = 'SHA256SUMS.txt'
$zip = $null

function Open-PackageFile([string]$Name) {
    if ($zip) {
        $entry = $zip.GetEntry($Name)
        if (!$entry -or !$entry.Length) { throw "Missing or empty package file $Name" }
        $size = $entry.Length
    } else {
        $entry = Get-Item -LiteralPath (Join-Path $PSScriptRoot $Name) -Force
        if ($entry.PSIsContainer -or !$entry.Length -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Expected a regular, nonempty package file at $Name"
        }
        $size = $entry.Length
    }
    if ($Name -eq $manifest -and $size -gt 4096) { throw 'Oversized checksum manifest.' }
    if ($zip) { return $entry.Open() }
    return [IO.File]::OpenRead($entry.FullName)
}

function Read-PackageHashes {
    if ($zip) {
        $names = @($zip.Entries | ForEach-Object { $_.FullName })
        if ($names.Count -ne ($expected.Count + 1)) { throw 'Unexpected ZIP entry count.' }
        foreach ($name in $expected + $manifest) {
            if ($name -cnotin $names) { throw "Missing ZIP entry $name" }
        }
    }
    $hashes = @{}
    $reader = [IO.StreamReader]::new((Open-PackageFile $manifest))
    try {
        while ($null -ne ($line = $reader.ReadLine())) {
            if ($line -notmatch '^([a-fA-F0-9]{64})  (.+)$' -or
                $Matches[2] -cnotin $expected -or $hashes.ContainsKey($Matches[2])) {
                throw 'Invalid entry in SHA256SUMS.txt.'
            }
            $hashes[$Matches[2]] = $Matches[1]
        }
    } finally { $reader.Dispose() }
    foreach ($name in $expected) {
        if (!$hashes.ContainsKey($name)) { throw "Missing checksum for $name" }
        $stream = Open-PackageFile $name
        try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hashes[$name] -ne $actual) { throw "Checksum mismatch for $name" }
    }
    return $hashes
}

function Assert-GameClosed {
    foreach ($process in Get-Process -Name NuclearOption -ErrorAction SilentlyContinue) {
        if (!$process.Path -or $process.Path -eq $exe) {
            throw 'Close Nuclear Option before installing the Palisade.'
        }
    }
}

function Assert-InstallPath([string]$Path, [bool]$Directory) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -ne $Directory -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected file type or link at $Path"
    }
}

function Get-InstalledHash([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        Assert-InstallPath $Path $false
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
}

function Install-Palisade {
    $gameRoot = (Get-Item -LiteralPath $Game -Force).FullName
    $exe = Join-Path $gameRoot 'NuclearOption.exe'
    $loader = Join-Path $gameRoot 'BepInEx'
    $plugins = Join-Path $loader 'plugins'
    $target = Join-Path $plugins 'NOAirborneCarrier'
    $backups = Join-Path $gameRoot 'NOAirborneCarrier-backups'
    Assert-InstallPath $gameRoot $true
    Assert-InstallPath $exe $false
    Assert-InstallPath $loader $true
    foreach ($dll in 'core\BepInEx.dll', 'core\0Harmony.dll') {
        Assert-InstallPath (Join-Path $loader $dll) $false
    }
    Assert-GameClosed
    foreach ($dir in $plugins, $target) {
        [void][IO.Directory]::CreateDirectory($dir)
        Assert-InstallPath $dir $true
    }

    $id = [guid]::NewGuid().ToString('N').Substring(0, 12)
    $changes = @(foreach ($name in $payload) {
        $path = Join-Path $target $name
        $old = Get-InstalledHash $path
        $new = $hashes["$prefix$name"]
        if ($old -ne $new) {
            [pscustomobject]@{
                Name = $name
                Path = $path
                Pending = Join-Path $target ".$id.$name.tmp"
                Old = $old
                New = $new
                Staged = $false
                Applied = $false
            }
        }
    })
    $backup = $null
    try {
        foreach ($file in $changes) {
            $stream = Open-PackageFile "$prefix$($file.Name)"
            try {
                $output = [IO.File]::Open($file.Pending, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
                $file.Staged = $true
                try { $stream.CopyTo($output) } finally { $output.Dispose() }
            } finally { $stream.Dispose() }
            if ((Get-InstalledHash $file.Pending) -ne $file.New) { throw "Failed to stage $($file.Name)" }
        }
        Assert-GameClosed
        foreach ($file in $changes) {
            if ((Get-InstalledHash $file.Path) -ne $file.Old) { throw "File changed during install at $($file.Path)" }
            if ($file.Old) {
                if (!$backup) {
                    [void][IO.Directory]::CreateDirectory($backups)
                    Assert-InstallPath $backups $true
                    $backup = Join-Path $backups "$(Get-Date -Format yyyyMMdd-HHmmss)-$id"
                    [void][IO.Directory]::CreateDirectory($backup)
                    Assert-InstallPath $backup $true
                }
                [IO.File]::Replace($file.Pending, $file.Path, (Join-Path $backup $file.Name))
            } else {
                [IO.File]::Move($file.Pending, $file.Path)
            }
            $file.Applied = $true
        }
        foreach ($name in $payload) {
            if ((Get-InstalledHash (Join-Path $target $name)) -ne $hashes["$prefix$name"]) {
                throw "Post-install checksum mismatch for $name"
            }
        }
    } catch {
        # Undo only our own successful writes. Never overwrite a concurrent edit.
        for ($i = $changes.Count - 1; $i -ge 0; $i--) {
            $file = $changes[$i]
            if (!$file.Applied) { continue }
            try {
                if ((Get-InstalledHash $file.Path) -ne $file.New) { throw 'File changed during rollback.' }
                if ($file.Old) {
                    [IO.File]::Replace((Join-Path $backup $file.Name), $file.Path, $file.Pending)
                } else {
                    [IO.File]::Move($file.Path, $file.Pending)
                }
            } catch {
                Write-Warning "Check $($file.Path) manually. Rollback failed. $_ Look for backups in $backup"
            }
        }
        throw
    } finally {
        foreach ($file in $changes) {
            if ($file.Staged -and [IO.File]::Exists($file.Pending)) { [IO.File]::Delete($file.Pending) }
        }
    }
    [pscustomobject]@{
        Plugin = 'NOAirborneCarrier'
        Installed = $target
        VerifiedFiles = $payload.Count
        ChangedFiles = $changes.Count
        Backup = $backup
    }
}

try {
    if ($Archive) {
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $Archive).FullName)
    }
    $hashes = Read-PackageHashes
    if ($VerifyOnly) {
        [pscustomobject]@{ VerifiedFiles = $hashes.Count; Checksums = 'SHA256' }
    } else {
        Install-Palisade
    }
} finally {
    if ($zip) { $zip.Dispose() }
}
