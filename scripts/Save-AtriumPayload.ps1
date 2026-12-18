# Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only
#
# Builds an Atrium payload folder for one Windows runtime identifier, so the elevated `atrium ensure` never downloads anything:
#   <Out>\payload.json          manifest (atriumVersion, rid, postgres {major, version, sha256}, files[] with sha256)
#   <Out>\tool\atrium.exe       the tool, published self-contained single file
#   <Out>\pgsql\{bin,lib,share} PostgreSQL from pins\postgres.json (zip checked against its SHA-256 before anything is unpacked)
# Every .exe/.dll below <Out> must match the machine of the runtime identifier (PE gate as Distill's Assert-PeMachine.ps1).
# Downloads go to -WorkDirectory (default <Out>.work), never into the repository; -PostgresZip uses an already downloaded zip
# (CI cache), which is checked against the pin as well. An existing <Out> is replaced.
#
# Example: pwsh scripts/Save-AtriumPayload.ps1 -Rid win-x64 -Out C:\build\atrium-payload-x64

#Requires -Version 7

[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Rid,
    [Parameter(Mandatory)][string]$Out,
    [string]$WorkDirectory,
    [string]$PostgresZip,
    [string]$AtriumVersion,
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$RepositoryRoot = Split-Path -Parent $PSScriptRoot
$PinFile = Join-Path $RepositoryRoot 'pins/postgres.json'
$ToolProject = Join-Path $RepositoryRoot 'src/Atrium.Tool/Atrium.Tool.csproj'
$PostgresParts = @('bin', 'lib', 'share')
$Sha256Pattern = '^[0-9a-f]{64}$'
$VersionPattern = '^[0-9]+\.[0-9]+\.[0-9]+$'
$MachineByRid = @{ 'win-x64' = 0x8664; 'win-arm64' = 0xAA64 }
$AnyCpuMachine = 0x014C
$PeExtensions = @('.exe', '.dll')

function Get-Sha256([string]$Path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant() }

function Get-PeInfo([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $reader = [IO.BinaryReader]::new($stream)
        if ($stream.Length -lt 64 -or $reader.ReadUInt16() -ne 0x5A4D) { return $null }
        $stream.Position = 0x3C
        $peOffset = $reader.ReadInt32()
        if ($peOffset -le 0 -or $peOffset -ge $stream.Length) { return $null }
        $stream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x4550) { return $null }
        $machine = $reader.ReadUInt16()
        $stream.Position = $peOffset + 24
        $magic = $reader.ReadUInt16()
        $dataDirectory = if ($magic -eq 0x20B) { 112 } else { 96 }
        $stream.Position = $peOffset + 24 + $dataDirectory + 14 * 8
        return [pscustomobject]@{ Machine = [int]$machine; Managed = ($reader.ReadUInt32() -ne 0) }
    }
    finally { $stream.Dispose() }
}

$pins = Get-Content -Raw -LiteralPath $PinFile | ConvertFrom-Json
$pin = $pins.PSObject.Properties[$Rid].Value
if (-not $pin) { throw "$PinFile has no entry for $Rid." }
if ($pin.sha256 -notmatch $Sha256Pattern) { throw "$PinFile names no SHA-256 for $Rid." }

if (-not $AtriumVersion) {
    $AtriumVersion = (& dotnet msbuild $ToolProject -getProperty:Version).Trim()
}
if ($AtriumVersion -notmatch $VersionPattern) { throw "'$AtriumVersion' is not a major.minor.patch version." }

$output = [IO.Path]::GetFullPath($Out)
if (-not $WorkDirectory) { $WorkDirectory = "$output.work" }
$work = [IO.Path]::GetFullPath($WorkDirectory)
foreach ($folder in @($output, $work)) {
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
}

if (-not $PostgresZip) {
    $PostgresZip = Join-Path $work 'postgres.zip'
    Write-Host "Downloading PostgreSQL $($pins.version) for $Rid"
    Invoke-WebRequest -UseBasicParsing -Uri $pin.url -OutFile $PostgresZip
}
$zipSha256 = Get-Sha256 $PostgresZip
if ($zipSha256 -ne $pin.sha256) { throw "PostgreSQL zip has SHA-256 $zipSha256, the pin is $($pin.sha256); nothing was unpacked." }

$expanded = Join-Path $work 'expanded'
Expand-Archive -LiteralPath $PostgresZip -DestinationPath $expanded
$zipRoot = if ($pin.root) { Join-Path $expanded $pin.root } else { $expanded }
$pgsql = Join-Path $output 'pgsql'
New-Item -ItemType Directory -Force -Path $pgsql | Out-Null
foreach ($part in $PostgresParts) {
    Move-Item -LiteralPath (Join-Path $zipRoot $part) -Destination (Join-Path $pgsql $part)
}
$postgresExe = Join-Path $pgsql 'bin/postgres.exe'
$binaryMajor = (Get-Item -LiteralPath $postgresExe).VersionInfo.ProductMajorPart
if ($binaryMajor -ne [int]$pins.major) { throw "postgres.exe is version $binaryMajor, the pin names $($pins.major)." }

Write-Host "Publishing atrium ($Configuration, $Rid, $AtriumVersion)"
& dotnet publish $ToolProject -c $Configuration -r $Rid -o (Join-Path $output 'tool') "-p:Version=$AtriumVersion" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with $LASTEXITCODE." }
Get-ChildItem -LiteralPath (Join-Path $output 'tool') -Filter '*.pdb' | Remove-Item -Force

$expected = $MachineByRid[$Rid]
$offenders = foreach ($file in Get-ChildItem -LiteralPath $output -Recurse -File | Where-Object { $PeExtensions -contains $_.Extension.ToLowerInvariant() }) {
    $info = Get-PeInfo $file.FullName
    if (-not $info) { continue }
    if (-not (($info.Machine -eq $expected) -or ($info.Managed -and $info.Machine -eq $AnyCpuMachine))) {
        '{0}: machine 0x{1:X4}' -f $file.FullName.Substring($output.Length + 1), $info.Machine
    }
}
if ($offenders) { throw "PE gate: files do not run as $Rid`n$($offenders -join "`n")" }

$files = foreach ($file in Get-ChildItem -LiteralPath $output -Recurse -File | Sort-Object FullName) {
    [ordered]@{ path = $file.FullName.Substring($output.Length + 1).Replace('\', '/'); sha256 = Get-Sha256 $file.FullName }
}
$manifest = [ordered]@{
    atriumVersion = $AtriumVersion
    rid = $Rid
    postgres = [ordered]@{ major = [int]$pins.major; version = $pins.version; sha256 = $pin.sha256 }
    files = @($files)
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'payload.json') -Encoding utf8NoBOM
Remove-Item -LiteralPath $expanded -Recurse -Force

Write-Host "Atrium payload $AtriumVersion ($Rid) in ${output}: $(@($files).Count) files, PostgreSQL $($pins.version) (zip SHA-256 $zipSha256)."
