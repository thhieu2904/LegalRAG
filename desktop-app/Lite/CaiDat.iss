; Installer of the lite edition. Built by scripts\Package-Lite.ps1, which passes Nguon (the files to install) and PhienBan (the version).
#define Ten "Trung tâm HCC Long Phú"
#define TenQuanTri "Quản trị HCC Long Phú"

[Setup]
AppId={{6E0B7C52-3B0E-4B52-9C53-7A1D0C5B2F11}
AppName={#Ten}
AppVersion={#PhienBan}
AppPublisher=Trung tâm HCC Long Phú
VersionInfoVersion={#PhienBan}
; The password and the MISA sign-in belong to one Windows account, so no administrator rights.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={code:DefaultDir}
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
DirExistsWarning=no
UsePreviousAppDir=yes
UninstallFilesDir={app}\HeThong
UninstallDisplayIcon={app}\HccLongPhu.exe
CloseApplications=yes
RestartApplications=no
OutputBaseFilename=CaiDat-HCC
SetupIconFile=..\Assets\Hcc.ico
WizardStyle=modern
; Both apps carry the same runtime; a large dictionary stores it once.
Compression=lzma2/ultra64
SolidCompression=yes
LZMADictionarySize=262144
LZMAUseSeparateProcess=yes

[Languages]
Name: "vi"; MessagesFile: "compiler:Default.isl,TiengViet.isl"

[Tasks]
Name: "nguoidan"; Description: "{#Ten} (app cho người dân)"
Name: "quantri"; Description: "{#TenQuanTri} (có mật khẩu)"

[InstallDelete]
Type: filesandordirs; Name: "{app}\HeThong\Web"

[Dirs]
Name: "{app}\DuLieu"; Flags: uninsneveruninstall; Check: FirstTime

[Files]
Source: "{#Nguon}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userdesktop}\{#Ten}"; Filename: "{app}\HccLongPhu.exe"; Tasks: nguoidan
Name: "{userdesktop}\{#TenQuanTri}"; Filename: "{app}\HeThong\HccQuanTri.exe"; Tasks: quantri

[Run]
Filename: "{app}\HccLongPhu.exe"; Description: "Mở app cho người dân"; Flags: postinstall nowait skipifsilent
Filename: "{app}\HeThong\HccQuanTri.exe"; Description: "Mở app quản trị"; Flags: postinstall nowait skipifsilent

[Code]
var
  PasswordPage: TInputQueryWizardPage;

function GetDriveType(Root: String): Cardinal;
external 'GetDriveTypeW@kernel32.dll stdcall';

function DefaultDir(Param: String): String;
begin
  if GetDriveType('D:\') = 3 then Result := 'D:\HCC' else Result := 'C:\HCC';
end;

{ A machine that had data before keeps its warning about a lost folder: no empty folder then. }
function FirstTime: Boolean;
begin
  Result := not FileExists(ExpandConstant('{localappdata}\HccLongPhu\cau-hinh-gan-nhat.json'))
    and not FileExists(ExpandConstant('{localappdata}\HccLongPhu\duong-dan.json'));
end;

function HasPassword: Boolean;
begin
  Result := FileExists(ExpandConstant('{localappdata}\HccLongPhu\quan-tri.json'));
end;

function HasWebView2: Boolean;
var
  Version: String;
  Key: String;
begin
  Key := 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Result := (RegQueryStringValue(HKLM32, 'SOFTWARE\' + Key, 'pv', Version) or RegQueryStringValue(HKCU, 'Software\' + Key, 'pv', Version))
    and (Version <> '') and (Version <> '0.0.0.0');
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not HasWebView2 then
    SuppressibleMsgBox('Máy này thiếu Microsoft Edge WebView2 Runtime nên app chưa mở được trang.' + #13#10#13#10 +
      'Bạn vẫn cài được app, sau đó tải WebView2 Runtime từ trang của Microsoft.', mbInformation, MB_OK, IDOK);
end;

procedure InitializeWizard;
begin
  PasswordPage := CreateInputQueryPage(wpSelectDir, 'Mật khẩu quản trị', 'Dùng để mở app quản trị trên máy này.',
    'Đặt mật khẩu từ 8 ký tự. Để trống nếu muốn dùng mật khẩu gốc được giao kèm; mật khẩu gốc cũng dùng để đặt lại khi quên.');
  PasswordPage.Add('Mật khẩu:', True);
  PasswordPage.Add('Nhập lại mật khẩu:', True);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = PasswordPage.ID) and HasPassword;
end;

{ The first trial copy had hundreds of loose files; the full edition looks the same without HccQuanTri. }
function LooseCopy: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\HccLongPhu.dll'));
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Problem := '';
  if (CurPageID = wpSelectDir) and LooseCopy and not FileExists(ExpandConstant('{app}\HeThong\HccQuanTri.dll')) then
    Problem := 'Thư mục này đang chứa bản app khác. Hãy chọn thư mục khác.';
  if CurPageID = PasswordPage.ID then
  begin
    if PasswordPage.Values[0] <> PasswordPage.Values[1] then
      Problem := 'Hai lần nhập mật khẩu không giống nhau.'
    else if (PasswordPage.Values[0] <> '') and ((Length(PasswordPage.Values[0]) < 8) or (Length(PasswordPage.Values[0]) > 128)) then
      Problem := 'Mật khẩu phải có từ 8 đến 128 ký tự.';
  end;
  Result := Problem = '';
  if not Result then SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

procedure RemoveLooseCopy;
var
  Folders: TArrayOfString;
  I: Integer;
begin
  { Only names that copy brought along. DuLieu stays. }
  if not DeleteFile(ExpandConstant('{app}\appsettings.json')) and FileExists(ExpandConstant('{app}\appsettings.json')) then
    RaiseException('Không thay được bản cũ. Hãy đóng app rồi cài lại.');
  DeleteFile(ExpandConstant('{app}\HccLongPhu.deps.json'));
  DeleteFile(ExpandConstant('{app}\HccLongPhu.runtimeconfig.json'));
  DeleteFile(ExpandConstant('{app}\createdump.exe'));
  DeleteFile(ExpandConstant('{app}\HUONG-DAN.txt'));
  DelTree(ExpandConstant('{app}\*.dll'), False, True, False);
  Folders := ['Web', 'HeThong', 'runtimes', 'cs', 'de', 'es', 'fr', 'it', 'ja', 'ko', 'pl', 'pt-BR', 'ru', 'tr', 'zh-Hans', 'zh-Hant'];
  for I := 0 to GetArrayLength(Folders) - 1 do
    DelTree(ExpandConstant('{app}\') + Folders[I], True, True, True);
end;

procedure SavePassword;
var
  FileName: String;
  Lines: TArrayOfString;
  Code: Integer;
begin
  FileName := ExpandConstant('{tmp}\mk.txt');
  Lines := [PasswordPage.Values[0]];
  if not SaveStringsToUTF8FileWithoutBOM(FileName, Lines, False) or
    not Exec(ExpandConstant('{app}\HeThong\HccQuanTri.exe'), '--dat-mat-khau "' + FileName + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    SuppressibleMsgBox('Chưa lưu được mật khẩu mới. Hãy mở app quản trị bằng mật khẩu gốc rồi bấm Đổi mật khẩu.', mbError, MB_OK, IDOK);
  DeleteFile(FileName);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssInstall) and LooseCopy then RemoveLooseCopy;
  if (CurStep = ssPostInstall) and (PasswordPage.Values[0] <> '') and not HasPassword then SavePassword;
end;

function InitializeUninstall: Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('HccLongPhu.DangChay,HccQuanTri') do
    Result := SuppressibleMsgBox('App đang mở. Hãy đóng app cho người dân và app quản trị rồi bấm OK.', mbInformation, MB_OKCANCEL, IDCANCEL) = IDOK;
end;
