$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $repo '.local\formatter-tests'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'native') -Destination $stage -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FormatterTests.cs') -Destination "$stage\native\FormatterTests.cs" -Force
if (!(Test-Path -LiteralPath "$stage\LocalAI")) {
    New-Item -ItemType Junction -Path "$stage\LocalAI" -Target (Join-Path $repo 'LocalAI') | Out-Null
}
$build = Get-Content -LiteralPath "$stage\native\Build.ps1" -Raw
$build = $build.Replace("'/target:winexe'", "'/target:exe', '/main:SpeechRestruct.FormatterTests'")
$build = $build.Replace('(Join-Path $PSScriptRoot ''Program.cs''),',
    '(Join-Path $PSScriptRoot ''FormatterTests.cs''), (Join-Path $PSScriptRoot ''Program.cs''),')
Set-Content -LiteralPath "$stage\native\BuildTests.ps1" -Value $build
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$stage\native\BuildTests.ps1"
if ($LASTEXITCODE -ne 0) { throw 'Formatter test compilation failed.' }
Push-Location $stage
try {
    & "$stage\SpeechRestruct.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Formatter tests failed.' }
} finally { Pop-Location }

