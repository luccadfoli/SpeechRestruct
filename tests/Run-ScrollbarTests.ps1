$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $repo '.local\scrollbar-tests'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $stage 'DarkScrollbarTests.exe'
& $compiler /nologo /target:exe "/out:$output" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $repo 'native\DarkScrollbars.cs') (Join-Path $PSScriptRoot 'DarkScrollbarTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Scrollbar test compilation failed.' }
& $output
if ($LASTEXITCODE -ne 0) { throw 'Scrollbar regression checks failed.' }
