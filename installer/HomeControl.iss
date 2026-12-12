; Inno Setup script for the Windows installer. installer\package.ps1 builds it:
;   iscc /DAppVersion=2.9.0 /DSourceDir=<published app> /DOutputDir=<folder> installer\HomeControl.iss
;
; It installs for the current user by default, into %LOCALAPPDATA%\Programs, with no admin rights.
;
; The wizard is kept short: install mode, one welcome page that holds the few choices (folder, desktop
; shortcut, start with Windows, licence) and the Install button, then progress and Finish. It's the same
; design as Open Download Manager's installer. The pictures in installer\art are made from the app icon
; by installer\art\render.ps1. Needs Inno Setup 6.6 or later.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\out\app"
#endif
#ifndef OutputDir
  #define OutputDir "..\out"
#endif
; Another name and ID make a copy that installs beside the real one, for testing the installer itself.
#ifndef AppName
  #define AppName "Home Control"
#endif
#ifndef AppGuid
  #define AppGuid "E0AE59E5-301E-4E51-BD12-372AC81446B9"
#endif

#define AppExe "HomeControl.exe"
; What the app is started with; a test copy uses --demo, to keep away from the real settings.
#ifndef AppArgs
  #define AppArgs ""
#endif
#define Repo "https://github.com/Shadiul/home-control"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
; Versions up to 2.8 were installed by a script, which made this entry in Settings > Apps.
#define ScriptKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Shadiul Huda
AppPublisherURL={#Repo}
AppSupportURL={#Repo}/issues
AppUpdatesURL={#Repo}/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; The folder is shown, and can be changed, on the welcome page.
DisableDirPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=..\native\Assets\icon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir={#OutputDir}
OutputBaseFilename=HomeControl-{#AppVersion}-setup-x64
Compression=lzma2/max
SolidCompression=yes
; Light or dark, following Windows.
WizardStyle=modern dynamic
WizardImageFile=art\wizard-*.png
WizardImageFileDynamicDark=art\wizard-dark-*.png
WizardSmallImageFile=art\small-*.png
WizardSmallImageFileDynamicDark=art\small-*.png
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel1=Install [name]
WelcomeLabel2=Your lights and air conditioners, controlled from Windows over your home network.
FinishedHeadingLabel=[name] is installed
FinishedLabelNoIcons=It's in the Start menu, and next to the clock while it runs.
FinishedLabel=It's in the Start menu, and next to the clock while it runs.
ClickFinish=
ClickNext=

[CustomMessages]
InstallTo=Install to
UpdateIn=Updates the copy in
UpdateTitle=Update %1
UpdateButton=&Update
Change=&Change...
DesktopShortcut=Create a &desktop shortcut
StartWithWindows=&Start with Windows, quietly next to the clock
LicenceNote=Free and open source, under the MIT licence.
LicenceLink=Read the licence
LicenceTitle=Licence

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Shown from the welcome page's licence link.
Source: "..\LICENSE"; DestName: "home-control-licence.txt"; Flags: dontcopy

[Icons]
; Straight in the Start menu's app list, not in a folder of its own.
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Control your lights and air conditioners"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Check: WantsDesktopIcon

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "{#AppArgs}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; The app updating itself runs this silently with /relaunch=window or /relaunch=tray, to come back the way it was.
Filename: "{app}\{#AppExe}"; Parameters: "{code:RelaunchParameters}"; Flags: nowait skipifnotsilent runasoriginaluser; Check: WantsRelaunch

[UninstallDelete]
; A download the app was still holding, if any. Settings and device keys in %APPDATA% stay.
Type: filesandordirs; Name: "{localappdata}\{#AppName}\Updates"
Type: dirifempty; Name: "{localappdata}\{#AppName}"

[Code]
var
  FolderLabel, FolderPath, LicenceNote, LicenceLink: TNewStaticText;
  ChangeButton: TNewButton;
  DesktopIcon, Startup: TNewCheckBox;
  BarTrack, BarFill: TBitmapImage;

// Windows' accent colour, as the app uses it: a shade darker on light pages, lighter on dark ones.
function AccentColor: TColor;
var
  Abgr: Cardinal;
  R, G, B: Integer;
begin
  if not RegQueryDWordValue(HKCU, 'Software\Microsoft\Windows\DWM', 'AccentColor', Abgr) then Abgr := $D47800;
  R := Abgr and $FF; G := (Abgr shr 8) and $FF; B := (Abgr shr 16) and $FF;
  if IsDarkInstallMode then
  begin
    R := R + (255 - R) * 45 div 100; G := G + (255 - G) * 45 div 100; B := B + (255 - B) * 45 div 100;
  end else
  begin
    R := R * 82 div 100; G := G * 82 div 100; B := B * 82 div 100;
  end;
  Result := R or (G shl 8) or (B shl 16);
end;

// One left edge for the header and the page under it, the header's text centred in its band,
// and the small picture fully inside it with the same margin on the right as the page.
procedure LayoutHeader;
var
  Panel: TPanel;
  Edge, Margin, Size, TextTop, TextWidth: Integer;
begin
  Panel := WizardForm.MainPanel;
  Edge := WizardForm.InnerNotebook.Left;
  Margin := Panel.ClientWidth - (WizardForm.InnerNotebook.Left + WizardForm.InnerNotebook.Width);
  Size := ScaleY(40);
  WizardForm.WizardSmallBitmapImage.Stretch := True;
  WizardForm.WizardSmallBitmapImage.SetBounds(Panel.ClientWidth - Margin - Size, (Panel.ClientHeight - Size) div 2, Size, Size);
  TextWidth := WizardForm.WizardSmallBitmapImage.Left - Edge - ScaleX(16);
  WizardForm.PageNameLabel.SetBounds(Edge, 0, TextWidth, WizardForm.PageNameLabel.Height);
  WizardForm.PageDescriptionLabel.AutoSize := False;
  WizardForm.PageDescriptionLabel.SetBounds(Edge, 0, TextWidth, ScaleY(16));
  TextTop := (Panel.ClientHeight - (WizardForm.PageNameLabel.Height + ScaleY(4) + WizardForm.PageDescriptionLabel.Height)) div 2;
  WizardForm.PageNameLabel.Top := TextTop;
  WizardForm.PageDescriptionLabel.Top := TextTop + WizardForm.PageNameLabel.Height + ScaleY(4);
end;

// A solid block of colour that every wizard style paints as it is.
procedure Fill(Image: TBitmapImage; Color: TColor);
begin
  Image.BackColor := Color;
  Image.Stretch := True;
  Image.Bitmap.Width := 1;
  Image.Bitmap.Height := 1;
  Image.Bitmap.Canvas.Pixels[0, 0] := Color;
end;

// The Installing page: what is happening, a thin bar in the accent colour, then the file.
procedure LayoutInstalling;
var
  Page: TNewNotebookPage;
  Top: Integer;
begin
  Page := WizardForm.InstallingPage;
  WizardForm.StatusLabel.Top := ScaleY(8);
  Top := WizardForm.StatusLabel.Top + WizardForm.StatusLabel.Height + ScaleY(12);
  WizardForm.ProgressGauge.Visible := False;
  // Bitmap images, not panels: the dark style repaints panels in its own colour.
  BarTrack := TBitmapImage.Create(WizardForm);
  BarTrack.Parent := Page;
  if IsDarkInstallMode then Fill(BarTrack, $3A3A3A) else Fill(BarTrack, $E0E0E0);
  BarTrack.SetBounds(WizardForm.ProgressGauge.Left, Top, WizardForm.ProgressGauge.Width, ScaleY(6));
  BarFill := TBitmapImage.Create(WizardForm);
  BarFill.Parent := Page;
  Fill(BarFill, AccentColor);
  BarFill.SetBounds(BarTrack.Left, BarTrack.Top, 0, BarTrack.Height);
  WizardForm.FilenameLabel.Top := BarTrack.Top + BarTrack.Height + ScaleY(10);
  WizardForm.FilenameLabel.Font.Color := clGrayText;
end;

procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
begin
  if MaxProgress > 0 then BarFill.Width := MulDiv(BarTrack.Width, CurProgress, MaxProgress);
end;

function WantsRelaunch: Boolean;
begin
  Result := ExpandConstant('{param:relaunch}') <> '';
end;

function RelaunchParameters(Param: String): String;
begin
  Result := '{#AppArgs}';
  if CompareText(ExpandConstant('{param:relaunch}'), 'tray') = 0 then Result := Trim(Result + ' --minimized');
end;

// The folder a version up to 2.8 was put in by its script, or '' when there's none.
function ScriptInstallDir: String;
begin
  if not RegQueryStringValue(HKCU, '{#ScriptKey}', 'InstallLocation', Result) then Result := '';
  if (Result <> '') and not FileExists(AddBackslash(Result) + '{#AppExe}') then Result := '';
end;

function IsUpgrade: Boolean;
begin
  Result := (WizardForm.PrevAppDir <> '') or (not IsAdminInstallMode and (ScriptInstallDir <> ''));
end;

function DesktopShortcut: String;
begin
  Result := ExpandConstant('{autodesktop}\{#AppName}.lnk');
end;

function WantsDesktopIcon: Boolean;
begin
  Result := DesktopIcon.Checked;
end;

procedure ShowFolder;
begin
  FolderPath.Caption := MinimizePathName(WizardForm.DirEdit.Text, FolderPath.Font, FolderPath.Width);
  FolderPath.Hint := WizardForm.DirEdit.Text;
end;

procedure ChangeClick(Sender: TObject);
var
  Dir: String;
begin
  Dir := WizardForm.DirEdit.Text;
  if BrowseForFolder(SetupMessage(msgBrowseDialogLabel), Dir, True) then
  begin
    // Like the folder page: a chosen parent folder gets the app's own folder inside it.
    if CompareText(ExtractFileName(RemoveBackslashUnlessRoot(Dir)), '{#AppName}') <> 0 then
      Dir := AddBackslash(Dir) + '{#AppName}';
    WizardForm.DirEdit.Text := Dir;
    ShowFolder;
  end;
end;

procedure LicenceClick(Sender: TObject);
var
  Form: TSetupForm;
  Memo: TNewMemo;
  Close: TNewButton;
  Text: AnsiString;
  Body: String;
begin
  ExtractTemporaryFile('home-control-licence.txt');
  LoadStringFromFile(ExpandConstant('{tmp}\home-control-licence.txt'), Text);
  Body := String(Text);
  StringChangeEx(Body, #13#10, #10, True);
  StringChangeEx(Body, #10, #13#10, True);
  // The text is laid out for a fixed-width font, 80 columns.
  Form := CreateCustomForm(ScaleX(600), ScaleY(380), False, True);
  try
    Form.Caption := CustomMessage('LicenceTitle');
    Memo := TNewMemo.Create(Form);
    Memo.Parent := Form;
    Memo.SetBounds(ScaleX(12), ScaleY(12), Form.ClientWidth - ScaleX(24), Form.ClientHeight - ScaleY(60));
    Memo.Anchors := [akLeft, akTop, akRight, akBottom];
    Memo.ReadOnly := True;
    Memo.ScrollBars := ssVertical;
    Memo.Font.Name := 'Consolas';
    Memo.WordWrap := False;
    Memo.Text := Body;
    Close := TNewButton.Create(Form);
    Close.Parent := Form;
    Close.Caption := SetupMessage(msgButtonOK);
    Close.SetBounds(Form.ClientWidth - ScaleX(87), Form.ClientHeight - ScaleY(37), ScaleX(75), ScaleY(23));
    Close.Anchors := [akRight, akBottom];
    Close.ModalResult := mrOk;
    Close.Default := True;
    Close.Cancel := True;
    Form.ActiveControl := Close;
    Form.ShowModal;
  finally
    Form.Free;
  end;
end;

function NewText(Parent: TWinControl; Caption: String; Top: Integer): TNewStaticText;
begin
  Result := TNewStaticText.Create(WizardForm);
  Result.Parent := Parent;
  Result.Caption := Caption;
  Result.Left := WizardForm.WelcomeLabel2.Left;
  Result.Top := Top;
end;

function NewCheck(Parent: TWinControl; Caption: String; Top, Width: Integer; Checked: Boolean): TNewCheckBox;
begin
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := Parent;
  Result.Caption := Caption;
  Result.SetBounds(WizardForm.WelcomeLabel2.Left, Top, Width, ScaleY(17));
  Result.Checked := Checked;
end;

procedure InitializeWizard;
var
  Page: TWinControl;
  Left, Width, Top: Integer;
begin
  Page := WizardForm.WelcomePage;
  Left := WizardForm.WelcomeLabel2.Left;
  Width := WizardForm.WelcomeLabel2.Width;
  // The description is one sentence: let the choices sit close under it.
  WizardForm.WelcomeLabel2.AutoSize := True;
  Top := WizardForm.WelcomeLabel2.Top + WizardForm.WelcomeLabel2.Height + ScaleY(28);

  WizardForm.Caption := FmtMessage(SetupMessage(msgSetupWindowTitle), ['{#AppName} {#AppVersion}']);
  if IsUpgrade then WizardForm.WelcomeLabel1.Caption := FmtMessage(CustomMessage('UpdateTitle'), ['{#AppName}']);
  // The script always used the same folder, but follow it anyway.
  if (WizardForm.PrevAppDir = '') and IsUpgrade then WizardForm.DirEdit.Text := ScriptInstallDir;

  if IsUpgrade then FolderLabel := NewText(Page, CustomMessage('UpdateIn'), Top)
  else FolderLabel := NewText(Page, CustomMessage('InstallTo'), Top);
  FolderLabel.Font.Style := [fsBold];

  FolderPath := NewText(Page, '', FolderLabel.Top + FolderLabel.Height + ScaleY(4));
  FolderPath.AutoSize := False;
  FolderPath.ShowHint := True;
  FolderPath.Width := Width - ScaleX(92);
  FolderPath.Height := ScaleY(16);

  ChangeButton := TNewButton.Create(WizardForm);
  ChangeButton.Parent := Page;
  ChangeButton.Caption := CustomMessage('Change');
  ChangeButton.SetBounds(Left + Width - ScaleX(80), FolderPath.Top - ScaleY(5), ScaleX(80), ScaleY(23));
  ChangeButton.OnClick := @ChangeClick;
  // An update goes where the app already is.
  ChangeButton.Visible := not IsUpgrade;

  // Both keep what's set now.
  DesktopIcon := NewCheck(Page, CustomMessage('DesktopShortcut'), FolderPath.Top + ScaleY(36), Width, FileExists(DesktopShortcut));
  Startup := NewCheck(Page, CustomMessage('StartWithWindows'), DesktopIcon.Top + ScaleY(25), Width,
    RegValueExists(HKCU, '{#RunKey}', '{#AppName}'));
  // Installed for everyone, each person turns it on for themselves in the app.
  Startup.Visible := not IsAdminInstallMode;

  LicenceNote := NewText(Page, CustomMessage('LicenceNote'), 0);
  LicenceNote.Top := WizardForm.WelcomePage.ClientHeight - ScaleY(40);
  LicenceNote.Font.Color := clGrayText;
  LicenceLink := NewText(Page, CustomMessage('LicenceLink'), LicenceNote.Top + LicenceNote.Height + ScaleY(2));
  LicenceLink.Font.Color := clHotLight;
  LicenceLink.Font.Style := [fsUnderline];
  LicenceLink.Cursor := crHand;
  LicenceLink.OnClick := @LicenceClick;

  LayoutHeader;
  LayoutInstalling;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpWelcome then
  begin
    ShowFolder;
    // Every page between here and installing is skipped, so this button starts it.
    if IsUpgrade then WizardForm.NextButton.Caption := CustomMessage('UpdateButton')
    else WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
    WizardForm.ActiveControl := WizardForm.NextButton; // so Enter installs, not the Change button
  end;
end;

// Ends copies running from this exact file, and no others (a portable copy, or the demo from another folder).
procedure EndProcesses(Exe: String);
var
  Locator, Wmi, Found, Process: Variant;
  I: Integer;
begin
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Wmi := Locator.ConnectServer('.', 'root\cimv2');
    StringChangeEx(Exe, '\', '\\', True);
    StringChangeEx(Exe, '''', '\''', True);
    Found := Wmi.ExecQuery('SELECT * FROM Win32_Process WHERE ExecutablePath=''' + Exe + '''');
    for I := 0 to Found.Count - 1 do
    begin
      Process := Found.ItemIndex(I);
      Process.Terminate(0);
    end;
    if Found.Count > 0 then Sleep(800);
  except
    Log('Could not end running copies: ' + GetExceptionMessage);
  end;
end;

// Closes the running copy before its files are replaced or removed. From 2.9 "--quit" asks it to stop music
// sync, put the light back and exit, and waits for that. Older versions don't know it, and would open instead.
procedure StopApp(Exe: String);
var
  Major, Minor, Revision, Build: Word;
  Code: Integer;
begin
  if not FileExists(Exe) then Exit;
  if GetVersionComponents(Exe, Major, Minor, Revision, Build) and ((Major > 2) or ((Major = 2) and (Minor >= 9))) then
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  EndProcesses(Exe);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  App: String;
begin
  Result := '';
  App := ExpandConstant('{app}');
  StopApp(App + '\{#AppExe}');
  // What the script installed isn't in an uninstall log: start from an empty folder, as it did. Settings are elsewhere.
  if (WizardForm.PrevAppDir = '') and (CompareText(RemoveBackslashUnlessRoot(ScriptInstallDir), App) = 0) then
    DelTree(App, True, True, True);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ScriptDir: String;
begin
  if CurStep <> ssPostInstall then Exit;
  if not IsAdminInstallMode then
  begin
    if Startup.Checked then
      RegWriteStringValue(HKCU, '{#RunKey}', '{#AppName}', ExpandConstant('"{app}\{#AppExe}" --minimized'))
    else
      RegDeleteValue(HKCU, '{#RunKey}', '{#AppName}');
    // The script's entry in Settings > Apps: this installer has its own now.
    if RegQueryStringValue(HKCU, '{#ScriptKey}', 'InstallLocation', ScriptDir)
      and (CompareText(RemoveBackslashUnlessRoot(ScriptDir), ExpandConstant('{app}')) = 0) then
      RegDeleteKeyIncludingSubkeys(HKCU, '{#ScriptKey}');
  end;
  if not DesktopIcon.Checked then DeleteFile(DesktopShortcut);
end;

// Settings and device keys in %APPDATA%\Home Control stay, for installing it again.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then StopApp(ExpandConstant('{app}\{#AppExe}'));
  // Only when it starts this copy, not a portable one.
  if (CurUninstallStep = usPostUninstall) and RegQueryStringValue(HKCU, '{#RunKey}', '{#AppName}', Command)
    and (Pos(Lowercase(ExpandConstant('{app}\{#AppExe}')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKCU, '{#RunKey}', '{#AppName}');
end;
