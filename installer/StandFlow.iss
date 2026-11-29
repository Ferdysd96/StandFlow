; Instalador per-user de StandFlow. Se compila con build.ps1 (ISCC.exe), que define:
;   AppVersion, PublishDir (salida de dotnet publish) y OutputDir.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
; Doble llave inicial: en Inno "{{" es una llave literal.
AppId={{6F3B8E52-4C1D-4A7B-9E0A-5D2C7B1F8A34}
AppName=StandFlow
AppVersion={#AppVersion}
AppPublisher=StandFlow
DefaultDirName={localappdata}\Programs\StandFlow
DefaultGroupName=StandFlow
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; El mutex de instancia unica es Local\StandFlow.SingleInstance. Un nombre sin prefijo
; se crea en el espacio de nombres de la sesion, que es el mismo que "Local\".
AppMutex=StandFlow.SingleInstance
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\StandFlow.exe
OutputDir={#OutputDir}
OutputBaseFilename=StandFlow-{#AppVersion}-setup
SetupIconFile=..\src\StandFlow.Desktop\Resources\Assets\standflow.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"
Name: "autostart"; Description: "Iniciar StandFlow con Windows"; GroupDescription: "Opciones adicionales:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; El icono (logo) viene incrustado en StandFlow.exe (ApplicationIcon).
Name: "{userprograms}\StandFlow"; Filename: "{app}\StandFlow.exe"; AppUserModelID: "StandFlow.App"
Name: "{userdesktop}\StandFlow"; Filename: "{app}\StandFlow.exe"; AppUserModelID: "StandFlow.App"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "StandFlow"; ValueData: """{app}\StandFlow.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\StandFlow.exe"; Description: "Iniciar StandFlow"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\StandFlow.exe"; Parameters: "--cleanup"; Flags: runhidden waituntilterminated; RunOnceId: "StandFlowCleanup"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    if MsgBox('¿Eliminar también tus datos e historial?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{localappdata}\StandFlow'), True, True, True);
  end;
end;
