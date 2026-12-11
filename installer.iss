[Setup]
AppId=VirtualPegasus.ACARS
AppName=PegasusFDR
AppVersion=0.2.14
AppPublisher=Virtual Pegasus Airlines
DefaultDirName={localappdata}\Programs\PegasusFDR
DefaultGroupName=PegasusFDR
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=installer-output
OutputBaseFilename=PegasusFDR-0.2.14-Setup
SetupIconFile=Client\Assets\pegasus.ico
UninstallDisplayIcon={app}\PegasusFDR.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
WizardImageFile=Installer\welcome.bmp
WizardSmallImageFile=Installer\header.bmp
WizardImageStretch=yes
WizardImageBackColor=clWhite
CloseApplications=yes
AppMutex=Local\VirtualPegasus.PegasusFDR
[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Icons]
Name: "{group}\PegasusFDR"; Filename: "{app}\PegasusFDR.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\PegasusFDR"; Filename: "{app}\PegasusFDR.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\PegasusFDR.exe"; Description: "Launch PegasusFDR"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Messages]
WelcomeLabel1=Welcome to PegasusFDR Installer
WelcomeLabel2=This wizard will install PegasusFDR 0.2.14 on your computer.%n%nClick Next to continue.

[UninstallDelete]
Type: files; Name: "{localappdata}\PegasusFDR\remember-login.bin"
