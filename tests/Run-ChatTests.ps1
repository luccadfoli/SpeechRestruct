param([switch]$Model)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $repo '.local\chat-tests'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'native') -Destination $stage -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ChatTests.cs') -Destination "$stage\native\ChatTests.cs" -Force
$build = Get-Content -LiteralPath "$stage\native\Build.ps1" -Raw
$build = $build.Replace("'/target:winexe'", "'/target:exe', '/main:SpeechRestruct.ChatTests'")
$build = $build.Replace('(Join-Path $PSScriptRoot ''Program.cs''),', '(Join-Path $PSScriptRoot ''ChatTests.cs''), (Join-Path $PSScriptRoot ''Program.cs''),')
Set-Content -LiteralPath "$stage\native\BuildTests.ps1" -Value $build
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$stage\native\BuildTests.ps1"
if ($LASTEXITCODE -ne 0) { throw 'Chat test compilation failed.' }
if ($Model -and !(Test-Path -LiteralPath "$stage\LocalAI")) { New-Item -ItemType Junction -Path "$stage\LocalAI" -Target (Join-Path $repo 'LocalAI') | Out-Null }
if ($Model) { & "$stage\SpeechRestruct.exe" --model } else { & "$stage\SpeechRestruct.exe" }
if ($LASTEXITCODE -ne 0) { throw 'Chat tests failed.' }
