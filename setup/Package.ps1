#requires -Version 7
# Builds everything a release ships, from this repository and the official BepInEx download. No game files.
param([string]$Out = (Join-Path $PSScriptRoot '..\artifacts'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path "$PSScriptRoot\..").Path
$version = [regex]::Match((Get-Content -Raw "$root\src\Plugin.cs"), 'BepInPlugin\(Id, "Duet", "([0-9.]+)"\)').Groups[1].Value
if (!$version) { throw 'No version in src\Plugin.cs' }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") { throw "Tag $env:GITHUB_REF_NAME does not match version $version" }

# Never clear a folder given by hand. It may hold something else.
if ((Test-Path -LiteralPath $Out) -and ((Test-Path -LiteralPath $Out -PathType Leaf) -or (Get-ChildItem -LiteralPath $Out -Force | Select-Object -First 1))) {
    throw "The output folder is not empty: $Out. Nothing was changed. Empty it or choose another with -Out."
}
$stage = Join-Path $Out 'stage'; $files = Join-Path $Out 'release'
New-Item -ItemType Directory $stage, $files, "$stage\payload" | Out-Null
$Out = (Resolve-Path $Out).Path

# The loader runs inside the game, so accept only the exact official file.
$loader = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip'
$expected = '6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755'
Invoke-WebRequest $loader -OutFile "$Out\loader.zip"
$actual = (Get-FileHash "$Out\loader.zip" -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw "BepInEx download has the wrong SHA-256: $actual" }
[IO.Compression.ZipFile]::ExtractToDirectory("$Out\loader.zip", "$stage\loader")
Remove-Item "$stage\loader\changelog.txt"
Copy-Item "$root\setup\notices" $stage -Recurse

dotnet build "$root\compile\Compile.csproj" -c Release -o "$Out\plugin" "-p:BepInExDir=$stage\loader\BepInEx" -p:RestoreLockedMode=true
if ($LASTEXITCODE) { throw 'Plugin build failed' }
Copy-Item "$Out\plugin\Duet.dll" "$stage\payload"

& "$PSScriptRoot\Build.ps1" -Stage $stage -Out "$files\DuetSetup.exe"

function Zip([string]$Folder, [string]$Name) { [IO.Compression.ZipFile]::CreateFromDirectory($Folder, "$files\$Name") }
# For NeoUMM and existing BepInEx 5 installations
New-Item -ItemType Directory "$Out\mod\BepInEx\plugins" | Out-Null
Copy-Item "$stage\payload\Duet.dll" "$Out\mod\BepInEx\plugins"
Zip "$Out\mod" 'Duet-BepInEx.zip'
# For copying by hand
Copy-Item "$stage\loader" "$Out\copy" -Recurse
New-Item -ItemType Directory "$Out\copy\BepInEx\plugins" -Force | Out-Null
Copy-Item "$stage\payload\Duet.dll" "$Out\copy\BepInEx\plugins"
Copy-Item "$stage\notices" "$Out\copy\BepInEx\Duet-Notices" -Recurse
Zip "$Out\copy" 'Duet-Copy-Windows-x64.zip'

Get-ChildItem $files -File | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.Name)" } | Set-Content "$Out\SHA256SUMS.txt"
Move-Item "$Out\SHA256SUMS.txt" $files
"Duet $version"; "Duet.dll $((Get-FileHash "$stage\payload\Duet.dll").Hash.ToLower())"; Get-Content "$files\SHA256SUMS.txt"
