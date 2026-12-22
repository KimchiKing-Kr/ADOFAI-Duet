# A used output folder stops the release build before it changes or downloads anything.
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ('duet-package-' + [guid]::NewGuid().ToString('N'))
try {
    foreach ($name in 'notes.txt', 'release\DuetSetup.exe') {
        $out = Join-Path $work ([guid]::NewGuid().ToString('N')); $file = Join-Path $out $name
        New-Item -ItemType Directory (Split-Path $file) -Force | Out-Null
        Set-Content -LiteralPath $file 'keep me'
        $message = ''
        try { & "$PSScriptRoot\..\setup\Package.ps1" -Out $out | Out-Null } catch { $message = "$_" }
        if ($message -notlike 'The output folder is not empty*') { throw "Did not stop for ${name}: $message" }
        $left = @(Get-ChildItem -LiteralPath $out -Recurse -File -Force)
        if ($left.Count -ne 1 -or $left[0].FullName -ne $file -or (Get-Content -LiteralPath $file) -ne 'keep me') { throw "Changed $name" }
    }
    'PASS package: a used output folder is left alone'
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
