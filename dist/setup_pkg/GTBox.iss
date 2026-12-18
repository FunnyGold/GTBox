; GTBox 安装包（Inno Setup 7）—— 每用户安装，不需要管理员
#define AppName "GTBox 游戏翻译工作台"
#define AppShortName "GTBox"
#define AppVersion "1.85.33"
#define AppPublisher "GTBox"
#define AppExe "GTBox.exe"

[Setup]
AppId={{8F3A21C4-5B7E-4D19-9C2A-7E6D0B41F5A3}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\{#AppShortName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
OutputDir=..
OutputBaseFilename=GTBox-{#AppVersion}-Setup
SetupIconFile=gtbox.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=yes
AllowNoIcons=yes

[Languages]
Name: "cn"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务:"; Flags: checkedonce

[Files]
Source: "payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.log"
Source: "安装说明.txt"; DestDir: "{app}"; Flags: ignoreversion

[Dirs]
Name: "{app}\data"; Permissions: users-full; Flags: uninsneveruninstall

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "立即运行 {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c taskkill /im {#AppExe} /f >nul 2>&1"; Flags: runhidden; RunOnceId: "KillApp"

[UninstallDelete]
; 只清运行产生的临时产物，data 不动
Type: filesandordirs; Name: "{app}\selftest-work"
Type: files; Name: "{app}\selftest.log"
Type: files; Name: "{app}\uidump.log"

[Code]
var
  DataPage: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  DataPage := CreateInputOptionPage(wpSelectDir,
    '数据目录', '数据都放在安装目录下的 data',
    '翻译项目、术语表、封面、备份都在 <安装目录>\data 里，卸载时不会删除。' + #13#10 +
    '如果你之前用过绿色版（zip 解压的文件夹），把它的 data 目录内容复制到新安装目录即可无缝接上。',
    False, False);
  DataPage.Add('我知道了');
  DataPage.Values[0] := True;
end;
