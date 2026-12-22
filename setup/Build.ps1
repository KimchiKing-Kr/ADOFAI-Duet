# Packs loader\, payload\ and notices\ from -Stage into one DuetSetup.exe. Nothing else has to ship with it.
param([string]$Stage = $PSScriptRoot, [string]$Out = (Join-Path $PSScriptRoot 'DuetSetup.exe'), [switch]$Fixture)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (!(Test-Path $csc)) { throw '.NET Framework C# compiler was not found.' }
$Stage = (Resolve-Path -LiteralPath $Stage).Path.TrimEnd('\')
foreach ($need in 'payload\Duet.dll', 'loader\winhttp.dll', 'loader\doorstop_config.ini', 'loader\.doorstop_version',
    'loader\BepInEx\core\BepInEx.dll', 'notices\UnityDoorstop-LGPL-2.1.txt', 'notices\THIRD-PARTY-NOTICES.md') {
    if (!(Test-Path -LiteralPath (Join-Path $Stage $need))) { throw "Missing from the stage folder: $need" }
}
$options = @('/nologo', '/codepage:65001', '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', "/out:`"$Out`"")
if ($Fixture) { $options += '/define:FIXTURE', '/target:exe' } else { $options += '/target:winexe' }
foreach ($folder in 'loader', 'payload', 'notices') {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Stage $folder) -Recurse -File -Force) {
        $options += "/resource:`"$($file.FullName)`",$($file.FullName.Substring($Stage.Length + 1).Replace('\', '/'))"
    }
}
$response = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllLines($response, [string[]]($options + "`"$PSScriptRoot\Installer.cs`""), (New-Object Text.UTF8Encoding $true))
    & $csc "@$response"
    if ($LASTEXITCODE) { throw 'Installer compilation failed' }
}
finally { Remove-Item -LiteralPath $response }
"Built $Out. Do not commit it."
