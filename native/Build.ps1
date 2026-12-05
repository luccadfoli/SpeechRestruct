param([string]$OutputPath)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$automation = Join-Path $framework 'WPF'
$speech = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll'
$output = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path (Split-Path -Parent $PSScriptRoot) 'SpeechRestruct.exe' }
$options = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
    "/win32icon:$(Join-Path $PSScriptRoot 'SpeechRestruct.ico')",
    "/out:$output",
    "/reference:$(Join-Path $framework 'System.Drawing.dll')",
    "/reference:$(Join-Path $framework 'System.Windows.Forms.dll')",
    "/reference:$(Join-Path $framework 'System.Web.Extensions.dll')",
    "/reference:$(Join-Path $framework 'System.Security.dll')",
    "/reference:$(Join-Path $automation 'UIAutomationClient.dll')",
    "/reference:$(Join-Path $automation 'UIAutomationTypes.dll')",
    "/reference:$speech",
    (Join-Path $PSScriptRoot 'Program.cs'),
    (Join-Path $PSScriptRoot 'AssemblyInfo.cs'),
    (Join-Path $PSScriptRoot 'Native.cs'),
    (Join-Path $PSScriptRoot 'DarkScrollbars.cs'),
    (Join-Path $PSScriptRoot 'ChatHistory.cs'),
    (Join-Path $PSScriptRoot 'ChatWindow.cs'),
    (Join-Path $PSScriptRoot 'Whisper.cs'),
    (Join-Path $PSScriptRoot 'LocalFormatter.cs'),
    (Join-Path $PSScriptRoot 'DictationInstructions.cs'),
    (Join-Path $PSScriptRoot 'EditingPlan.cs'),
    (Join-Path $PSScriptRoot 'DictationHistory.cs'),
    (Join-Path $PSScriptRoot 'PersonalDictionary.cs'),
    (Join-Path $PSScriptRoot 'DevicePreferences.cs'),
    (Join-Path $PSScriptRoot 'FormatterProfile.cs')
)
& (Join-Path $framework 'csc.exe') @options
if ($LASTEXITCODE -ne 0) { throw "SpeechRestruct compilation failed with exit code $LASTEXITCODE." }
Get-Item -LiteralPath $output
