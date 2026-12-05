#define AppVersion "0.11.0"
#ifndef AppBinary
  #define AppBinary "..\SpeechRestruct.exe"
#endif
#ifdef WorkflowTest
  #define InstallName "SpeechRestruct Installer Test"
  #define InstallId "SpeechRestruct.InstallerTest"
  #define ConfigKey "Software\SpeechRestructInstallerTest"
  #define SetupFile "SpeechRestruct-Installer-Test"
#else
  #define InstallName "SpeechRestruct"
  #define InstallId "SpeechRestruct.Windows"
  #define ConfigKey "Software\SpeechRestruct"
  #define SetupFile "SpeechRestruct-Setup"
#endif

[Setup]
AppId={#InstallId}
AppName={#InstallName}
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\{#InstallName}
DefaultGroupName={#InstallName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
WizardStyle=modern
SetupIconFile=SpeechRestruct.ico
UninstallDisplayIcon={app}\SpeechRestruct.exe
UninstallDisplayName={#InstallName}
OutputBaseFilename={#SetupFile}
OutputDir=..\
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
#ifndef WorkflowTest
AppMutex=Local\SpeechRestruct.Desktop
#endif

[Files]
Source: "{#AppBinary}"; DestDir: "{app}"; DestName: "SpeechRestruct.exe"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Whisper\*.dll"; DestDir: "{app}\Whisper"; Flags: ignoreversion
Source: "..\Whisper\whisper-cli.exe"; DestDir: "{app}\Whisper"; Flags: ignoreversion
Source: "..\Whisper\ggml-small.en-q5_1.bin"; DestDir: "{app}\Whisper"; Flags: ignoreversion
Source: "..\Whisper\*license.txt"; DestDir: "{app}\Whisper"; Flags: ignoreversion
Source: "..\LocalAI\*.dll"; DestDir: "{app}\LocalAI"; Flags: ignoreversion
Source: "..\LocalAI\llama-server.exe"; DestDir: "{app}\LocalAI"; Flags: ignoreversion
Source: "..\LocalAI\qwen2.5-1.5b-instruct-q4_k_m.gguf"; DestDir: "{app}\LocalAI"; Flags: ignoreversion
Source: "..\LocalAI\*license.txt"; DestDir: "{app}\LocalAI"; Flags: ignoreversion
Source: "..\Prerequisites\VC_redist.x64.exe"; Flags: dontcopy

[Icons]
Name: "{code:ShortcutFolder}\{#InstallName}"; Filename: "{app}\SpeechRestruct.exe"; Parameters: "--show-settings"; WorkingDir: "{app}"

[Registry]
Root: HKCU; Subkey: "{#ConfigKey}"; ValueType: dword; ValueName: "FormatterProvider"; ValueData: "{code:ChosenProvider}"
Root: HKCU; Subkey: "{#ConfigKey}"; ValueType: string; ValueName: "FormatterEndpoint"; ValueData: "{code:ChosenEndpoint}"
Root: HKCU; Subkey: "{#ConfigKey}"; ValueType: string; ValueName: "FormatterModel"; ValueData: "{code:ChosenModel}"

[Run]
Filename: "{app}\SpeechRestruct.exe"; Parameters: "--show-settings"; Description: "Open SpeechRestruct"; Flags: postinstall nowait skipifsilent

[Code]
var
  ModelPage, ShortcutPage: TInputOptionWizardPage;
  OllamaPage, CompatiblePage: TInputQueryWizardPage;
  FilePage: TInputFileWizardPage;
  FolderPage: TInputDirWizardPage;
  ConfigKey: String;

procedure InitializeWizard;
var
  SavedProvider: Cardinal;
  Value: String;
#ifdef WorkflowTest
  Requested: String;
#endif
begin
  ConfigKey := '{#ConfigKey}';
  ModelPage := CreateInputOptionPage(wpSelectDir, 'Local formatting model',
    'Choose what edits your dictation',
    'Speech recognition uses the bundled Whisper engine. Choose a formatter running on this PC.',
    True, False);
  ModelPage.Add('Qwen2.5 1.5B Instruct (recommended, included)');
  ModelPage.Add('Use my own installed Ollama model');
  ModelPage.Add('Use my own OpenAI-compatible local server');
  ModelPage.Add('Use my own GGUF model file');

  OllamaPage := CreateInputQueryPage(ModelPage.ID, 'Your Ollama model', 'Connect to Ollama',
    'Start Ollama and install your model first. Run ollama list and enter the exact model tag. Use a local model, such as llama3.2:3b.');
  OllamaPage.Add('Ollama address:', False);
  OllamaPage.Add('Model tag:', False);
  OllamaPage.Values[0] := 'http://127.0.0.1:11434';

  CompatiblePage := CreateInputQueryPage(OllamaPage.ID, 'Your local API', 'Connect to LM Studio or llama.cpp',
    'Start your local server and load a chat model. Use the exact model ID listed at /v1/models. The server must accept requests from this PC without an API key.');
  CompatiblePage.Add('Local server address:', False);
  CompatiblePage.Add('Model ID:', False);
  CompatiblePage.Values[0] := 'http://127.0.0.1:1234/v1';

  FilePage := CreateInputFilePage(CompatiblePage.ID, 'Your model file', 'Choose a local GGUF',
    'Choose an instruction-tuned GGUF model. Setup leaves the file in its current folder. You can switch back to Qwen2.5 in Local AI later.');
  FilePage.Add('GGUF model:', 'GGUF models (*.gguf)|*.gguf', '.gguf');

  ShortcutPage := CreateInputOptionPage(FilePage.ID, 'Shortcut location', 'Where should Setup put the app shortcut?',
    'Pick where you want to launch SpeechRestruct.', True, False);
  ShortcutPage.Add('Desktop');
  ShortcutPage.Add('Start menu');
  ShortcutPage.Add('Another folder');
  ShortcutPage.SelectedValueIndex := 1;
  FolderPage := CreateInputDirPage(ShortcutPage.ID, 'Shortcut folder', 'Choose where the shortcut goes',
    'Setup puts the shortcut there. The app itself stays in the install directory you selected.', False, '');
  FolderPage.Add('Folder:');
  FolderPage.Values[0] := ExpandConstant('{userdocs}');

  ModelPage.SelectedValueIndex := 0;
  if RegQueryDWordValue(HKCU, ConfigKey, 'FormatterProvider', SavedProvider) then
  begin
    if SavedProvider <= 3 then ModelPage.SelectedValueIndex := SavedProvider;
    if SavedProvider = 1 then
    begin
      if RegQueryStringValue(HKCU, ConfigKey, 'FormatterEndpoint', Value) then OllamaPage.Values[0] := Value;
      if RegQueryStringValue(HKCU, ConfigKey, 'FormatterModel', Value) then OllamaPage.Values[1] := Value;
    end;
    if SavedProvider = 2 then
    begin
      if RegQueryStringValue(HKCU, ConfigKey, 'FormatterEndpoint', Value) then CompatiblePage.Values[0] := Value;
      if RegQueryStringValue(HKCU, ConfigKey, 'FormatterModel', Value) then CompatiblePage.Values[1] := Value;
    end;
    if SavedProvider = 3 then
      if RegQueryStringValue(HKCU, ConfigKey, 'FormatterModel', Value) then FilePage.Values[0] := Value;
  end;
#ifdef WorkflowTest
  Requested := ExpandConstant('{param:TESTMODEL|}');
  if Requested <> '' then
  begin
    ModelPage.SelectedValueIndex := 2;
    CompatiblePage.Values[1] := Requested;
  end;
  Requested := ExpandConstant('{param:TESTSHORTCUT|}');
  if Requested <> '' then
  begin
    ShortcutPage.SelectedValueIndex := 2;
    FolderPage.Values[0] := Requested;
  end;
#endif
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := ((PageID = OllamaPage.ID) and (ModelPage.SelectedValueIndex <> 1)) or
    ((PageID = CompatiblePage.ID) and (ModelPage.SelectedValueIndex <> 2)) or
    ((PageID = FilePage.ID) and (ModelPage.SelectedValueIndex <> 3)) or
    ((PageID = FolderPage.ID) and (ShortcutPage.SelectedValueIndex <> 2));
end;

function ValidLocalAddress(Value: String; Compatible: Boolean): Boolean;
var
  Rest, PortText, Path: String;
  Slash, Index, Port: Integer;
begin
  Result := False;
  Value := Lowercase(Trim(Value));
  if Pos('http://localhost:', Value) = 1 then Rest := Copy(Value, 18, Length(Value))
  else if Pos('http://127.0.0.1:', Value) = 1 then Rest := Copy(Value, 18, Length(Value))
  else exit;
  Slash := Pos('/', Rest);
  if Slash > 0 then
  begin
    PortText := Copy(Rest, 1, Slash - 1);
    Path := Copy(Rest, Slash, Length(Rest));
    if (Path <> '/') and not (Compatible and ((Path = '/v1') or (Path = '/v1/'))) then exit;
  end
  else PortText := Rest;
  if (Length(PortText) = 0) or (Length(PortText) > 5) then exit;
  for Index := 1 to Length(PortText) do
    if (PortText[Index] < '0') or (PortText[Index] > '9') then exit;
  Port := StrToIntDef(PortText, 0);
  Result := (Port > 0) and (Port <= 65535);
end;

function NextButtonClick(PageID: Integer): Boolean;
var Page: TInputQueryWizardPage;
begin
  Result := True;
  if PageID = FilePage.ID then
  begin
    if (Lowercase(ExtractFileExt(FilePage.Values[0])) <> '.gguf') or
      (Copy(FilePage.Values[0], 1, 2) = '\\') or not FileExists(FilePage.Values[0]) then
    begin
      MsgBox('Choose a GGUF file that already exists on this PC.', mbError, MB_OK);
      Result := False;
    end;
    exit;
  end;
  if PageID = OllamaPage.ID then Page := OllamaPage
  else if PageID = CompatiblePage.ID then Page := CompatiblePage
  else exit;
  if not ValidLocalAddress(Page.Values[0], PageID = CompatiblePage.ID) then
  begin
    MsgBox('Enter a loopback HTTP address with a port, such as http://127.0.0.1:11434 or http://127.0.0.1:1234/v1.', mbError, MB_OK);
    Result := False;
  end
  else if (Trim(Page.Values[1]) = '') or (Length(Page.Values[1]) > 200) then
  begin
    MsgBox('Enter the exact ID of a model already installed on this PC.', mbError, MB_OK);
    Result := False;
  end;
end;

function ChosenProvider(Param: String): String;
begin
  Result := IntToStr(ModelPage.SelectedValueIndex);
end;

function ChosenEndpoint(Param: String): String;
begin
  case ModelPage.SelectedValueIndex of
    1: Result := Trim(OllamaPage.Values[0]);
    2: Result := Trim(CompatiblePage.Values[0]);
  else
    Result := '';
  end;
end;

function ChosenModel(Param: String): String;
begin
  case ModelPage.SelectedValueIndex of
    1: Result := Trim(OllamaPage.Values[1]);
    2: Result := Trim(CompatiblePage.Values[1]);
    3: Result := Trim(FilePage.Values[0]);
  else
    Result := 'qwen2.5:1.5b';
  end;
end;

function ShortcutFolder(Param: String): String;
begin
  case ShortcutPage.SelectedValueIndex of
    0: Result := ExpandConstant('{userdesktop}');
    2: Result := FolderPage.Values[0];
  else
    Result := ExpandConstant('{userprograms}');
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Value: String;
begin
  if Step <> usUninstall then exit;
#ifdef WorkflowTest
  RegDeleteKeyIncludingSubkeys(HKCU, '{#ConfigKey}');
#else
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SpeechRestruct', Value)
    and (CompareText(Value, '"' + ExpandConstant('{app}\SpeechRestruct.exe') + '" --background') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SpeechRestruct');
#endif
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Installed, Major, Minor: Cardinal;
  Code: Integer;
  RuntimeKey: String;
begin
  Result := '';
  RuntimeKey := 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64';
  if RegQueryDWordValue(HKLM64, RuntimeKey, 'Installed', Installed) and (Installed = 1)
    and RegQueryDWordValue(HKLM64, RuntimeKey, 'Major', Major) and (Major = 14)
    and RegQueryDWordValue(HKLM64, RuntimeKey, 'Minor', Minor) and (Minor >= 51)
    and FileExists(ExpandConstant('{sys}\vcomp140.dll')) then exit;
  ExtractTemporaryFile('VC_redist.x64.exe');
  if not ShellExec('runas', ExpandConstant('{tmp}\VC_redist.x64.exe'), '/install /quiet /norestart',
    '', SW_SHOW, ewWaitUntilTerminated, Code) then
    Result := 'Approve the Microsoft Visual C++ runtime installation to continue.'
  else if (Code = 3010) or (Code = 1641) then NeedsRestart := True
  else if (Code <> 0) and (Code <> 1638) then
    Result := Format('The Microsoft Visual C++ runtime could not be installed (error %d).', [Code]);
end;
