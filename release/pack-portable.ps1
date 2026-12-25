# Builds the portable zip: the normal release zip plus MelonLoader and a private .NET 6 runtime, so a player installs
# nothing else. Run release/pack.ps1 first; this reuses its zip, so both downloads contain the same mod files.
# Run from anywhere: pwsh release/pack-portable.ps1
#
# MelonLoader looks for a bundled runtime in MelonLoader\Dependencies\dotnet before any installed one.
# Deliberately NOT bundled: Unity's own assemblies and the Il2CppAssemblies generated from the game. They aren't ours to
# redistribute, and MelonLoader downloads / generates them on the first launch.
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$relDir = $PSScriptRoot
$cache  = Join-Path $relDir "cache"
New-Item -ItemType Directory -Force $cache | Out-Null

# Official, unmodified downloads, pinned by the checksum their publisher lists.
$melon = @{ File = "MelonLoader-0.7.5.x64.zip"; Algorithm = "SHA256"
    Url  = "https://github.com/LavaGang/MelonLoader/releases/download/v0.7.5/MelonLoader.x64.zip"
    Hash = "d9907a43f57b8301e5564273e06c143b2acff10df1dfa3722f07ef7ad628e9fc" }
$dotnet = @{ File = "dotnet-runtime-6.0.36-win-x64.zip"; Algorithm = "SHA512"
    Url  = "https://builds.dotnet.microsoft.com/dotnet/Runtime/6.0.36/dotnet-runtime-6.0.36-win-x64.zip"
    Hash = "935db5c6cee19f2c016e67168bfae7b491044735de76c673abb3b125dd325fd5e779d7efe12ba80178d46689ae70a25e558a3fa846417d44c5f4ca256e7f4bf2" }
foreach ($d in $melon, $dotnet) {
    $d.Path = Join-Path $cache $d.File
    if (-not (Test-Path $d.Path)) { Write-Host "Downloading $($d.File)..."; Invoke-WebRequest $d.Url -OutFile $d.Path }
    if ((Get-FileHash $d.Path -Algorithm $d.Algorithm).Hash -ne $d.Hash) { throw "Checksum mismatch: $($d.Path)" }
}

$miLine = (Select-String -Path (Join-Path (Split-Path $relDir -Parent) "src\AccessMod.cs") -Pattern 'MelonInfo\(typeof').Line
$m = [regex]::Match($miLine, '"(\d+\.\d+\.\d+)"')
if (-not $m.Success) { throw "Could not parse mod version from AccessMod.cs." }
$name = "ImABlindHuman-v$($m.Groups[1].Value)"
$modZip = Join-Path $relDir "$name.zip"
if (-not (Test-Path $modZip)) { throw "$modZip not found. Run pack.ps1 first." }

# Stage: mod zip, then MelonLoader, then .NET.
$stageRoot = Join-Path $relDir "stage\portable"
$stage = Join-Path $stageRoot "$name-portable"
if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
Expand-Archive $modZip $stage
Expand-Archive $melon.Path $stage
Expand-Archive $dotnet.Path (Join-Path $stage "MelonLoader\Dependencies\dotnet")

# README: swap the requirements and install sections, and add the extra licenses.
$readme = Join-Path $stage "README.md"
$text = Get-Content $readme -Raw
$start = $text.IndexOf("## Requirements"); $end = $text.IndexOf("## Keyboard")
if ($start -lt 0 -or $end -lt $start) { throw "README.md sections not found." }
$text = $text.Substring(0, $start) + (Get-Content (Join-Path $relDir "README-portable-install.md") -Raw) + $text.Substring($end)
$text = $text.TrimEnd() + "`n`n" + @'
This portable zip also contains unmodified copies of MelonLoader 0.7.5
(https://github.com/LavaGang/MelonLoader, Apache-2.0; license in `MelonLoader\Documentation\`) and
the .NET 6.0.36 runtime (https://dotnet.microsoft.com, MIT; license and notices in
`MelonLoader\Dependencies\dotnet\`).
'@ + "`n"
Set-Content $readme $text -NoNewline

$zip = Join-Path $relDir "$name-portable.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# No wrapper folder: the zip extracts straight into the game folder.
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -CompressionLevel Optimal
Write-Host ("Built: {0} ({1:N0} bytes)" -f $zip, (Get-Item $zip).Length)
