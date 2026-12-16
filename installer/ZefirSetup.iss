; Script oficial do instalador do Zefir (Inno Setup 6+)
; Compilado automaticamente pelo GitHub Actions em windows-latest:
;   ISCC.exe /DMyAppVersion=3.3.1 installer\ZefirSetup.iss

#ifndef MyAppVersion
  #define MyAppVersion "3.3.1"
#endif

[Setup]
AppId=ZefirOptimizer
AppName=Zefir
AppVersion={#MyAppVersion}
AppVerName=Zefir {#MyAppVersion}
AppPublisher=Eduardo Clemes
AppPublisherURL=https://github.com/eduardoclemes1-tech/zefir
AppSupportURL=https://github.com/eduardoclemes1-tech/zefir/releases
AppUpdatesURL=https://github.com/eduardoclemes1-tech/zefir/releases
DefaultDirName={localappdata}\Programs\Zefir
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=Zefir-Setup
SetupIconFile=..\ZefirWpf\Assets\Zefir.ico
UninstallDisplayIcon={app}\Zefir.exe
UninstallDisplayName=Zefir
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=Zefir.exe
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na Área de Trabalho"; GroupDescription: "Atalhos adicionais:"
Name: "autostart"; Description: "Iniciar o Zefir automaticamente com o Windows (na bandeja)"; GroupDescription: "Inicialização:"; Flags: unchecked

[Files]
Source: "..\dist\Zefir.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Zefir"; Filename: "{app}\Zefir.exe"; Comment: "Zefir — Otimizador Windows, Modo Game, Auto-Stretch e Mira"
Name: "{autodesktop}\Zefir"; Filename: "{app}\Zefir.exe"; Comment: "Zefir — Otimizador Windows, Modo Game, Auto-Stretch e Mira"; Tasks: desktopicon

[Registry]
; Remove eventual chave de instalação nativa portátil antiga para evitar duplicata no Painel de Controle
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\ZefirOptimizer"; Flags: deletekey
; Autostart opcional (mesma chave usada dentro dos Ajustes do Zefir — removida automaticamente ao desinstalar)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ZefirOptimizerApp"; ValueData: """{app}\Zefir.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "ZefirOptimizerApp"; Flags: uninsdeletevalue; Tasks: not autostart

[Run]
Filename: "{app}\Zefir.exe"; Description: "Iniciar o Zefir agora"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataDir: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    UserDataDir := ExpandConstant('{userappdata}\Zefir');
    if DirExists(UserDataDir) then
    begin
      if not UninstallSilent then
      begin
        if MsgBox('Deseja apagar também suas configurações, perfis de jogos e logs salvos do Zefir?' + #13#10 + '(' + UserDataDir + ')',
                  mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        begin
          DelTree(UserDataDir, True, True, True);
        end;
      end;
    end;
  end;
end;
