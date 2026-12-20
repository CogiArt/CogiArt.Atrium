; Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only
;
; Inno Setup include for apps that run on Atrium (shared PostgreSQL + speech service). Include it AFTER [Setup] and [Languages] and
; define before the include:
;   AtriumPayloadDir      folder of the unpacked atrium-payload-<rid> (payload.json, tool\, pgsql\, stt\)
;   AtriumAppId           app id (lowercase letter, then letters or digits)
;   AtriumServiceAccount  Windows account that runs the app service, e.g. NT SERVICE\MyApp
;   AtriumServiceName     name of the app service
;   AtriumSecretsOut      folder for the app's credentials (an Inno expression, e.g. {commonappdata}\MyApp\secrets)
; optional:
;   AtriumModels          speech models, comma separated (default none)
;   AtriumMinVersion      oldest Atrium the app accepts (X.Y.Z)
;   AtriumAppVersion      version of the app being installed
;
; The folder above AtriumSecretsOut is created if it is missing (the tool needs it to exist).
; The app calls AtriumInstall from CurStepChanged(ssPostInstall) and AtriumUninstall from CurUninstallStepChanged(usUninstall), and
; AtriumUninstallInit from InitializeUninstall. Everything runs elevated and waits for the tool. A silent setup never creates the
; recovery key; an interactive one offers it and the tool shows the key in its own console window (type the last group back).

[Files]
Source: "{#AtriumPayloadDir}\*"; DestDir: "{tmp}\atrium-payload"; Flags: recursesubdirs createallsubdirs deleteafterinstall

[Code]
const
  AtriumExitUsage = 2;
  AtriumExitLockTimeout = 3;
  AtriumExitAppsRegistered = 4;
  AtriumExitNewerAtrium = 5;
  AtriumExitLegacyDistill = 6;
  AtriumExitPortProblem = 7;
  AtriumExitUnhealthy = 8;
  AtriumExitModelsNotInstalled = 11;
  AtriumExitTooOld = 13;

var
  AtriumDeleteData: Boolean;
  AtriumDeleteDataAsked: Boolean;

function AtriumToolPath: String;
begin
  Result := ExpandConstant('{tmp}\atrium-payload\tool\atrium.exe');
end;

function AtriumInstalledToolPath: String;
var
  Command: String;
  Closing: Integer;
begin
  Result := '';
  if RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Atrium', 'UninstallString', Command) then
  begin
    if (Length(Command) > 2) and (Command[1] = '"') then
    begin
      Delete(Command, 1, 1);
      Closing := Pos('"', Command);
      if Closing > 0 then Result := Copy(Command, 1, Closing - 1);
    end;
  end;
end;

function AtriumLanguageTag: String;
var
  Language: String;
begin
  Language := ActiveLanguage;
  if Language = 'german' then Result := 'de'
  else if Language = 'french' then Result := 'fr'
  else if Language = 'italian' then Result := 'it'
  else Result := 'en';
end;

function AtriumExitMessage(Code: Integer): String;
begin
  case Code of
    AtriumExitUsage: Result := 'The installer passed arguments that Atrium does not accept.';
    AtriumExitLockTimeout: Result := 'Another installation of Atrium is running. Wait until it has finished and try again.';
    AtriumExitAppsRegistered: Result := 'Atrium is still used by other apps and cannot be removed.';
    AtriumExitNewerAtrium: Result := 'A newer Atrium is installed and was kept.';
    AtriumExitLegacyDistill: Result := 'An old Distill installation was found. Move it to Atrium first (see the move guide).';
    AtriumExitPortProblem: Result := 'A network port that Atrium needs is in use by another program.';
    AtriumExitUnhealthy: Result := 'PostgreSQL or the speech service of Atrium does not answer.';
    AtriumExitModelsNotInstalled: Result := 'The app is registered, but a speech model could not be downloaded. Run "atrium models add" later.';
    AtriumExitTooOld: Result := 'The installed Atrium is older than this app needs.';
  else
    Result := 'Atrium reported an error (exit code ' + IntToStr(Code) + '). See the Atrium log folder for details.';
  end;
end;

function AtriumRun(const Tool, Parameters: String; ShowWindow: Integer; var Code: Integer): Boolean;
begin
  Result := Exec(Tool, Parameters, '', ShowWindow, ewWaitUntilTerminated, Code);
end;

function AtriumEnsureParameters(WithRecoveryKey: Boolean): String;
var
  Key: String;
begin
  Key := 'defer';
  if WithRecoveryKey then Key := 'interactive';
  Result := 'ensure --payload "' + ExpandConstant('{tmp}\atrium-payload') + '" --language ' + AtriumLanguageTag +
    ' --app-hint {#AtriumAppId} --recovery-key ' + Key;
end;

function AtriumRegisterParameters: String;
begin
  Result := 'register-app --app {#AtriumAppId} --service-account "{#AtriumServiceAccount}" --service-name "{#AtriumServiceName}"' +
    ' --secrets-out "' + ExpandConstant('{#AtriumSecretsOut}') + '"';
#ifdef AtriumModels
  Result := Result + ' --models {#AtriumModels}';
#endif
#ifdef AtriumMinVersion
  Result := Result + ' --atrium-min-version {#AtriumMinVersion}';
#endif
#ifdef AtriumAppVersion
  Result := Result + ' --app-version {#AtriumAppVersion}';
#endif
end;

function AtriumFailed(Code: Integer): Boolean;
begin
  Result := (Code <> 0) and (Code <> AtriumExitNewerAtrium) and (Code <> AtriumExitModelsNotInstalled);
end;

procedure AtriumInstall;
var
  Code: Integer;
  Interactive: Boolean;
begin
  Interactive := (not WizardSilent) and
    (MsgBox('Create the Atrium recovery key now?' + #13#10 + #13#10 +
      'It is the only way to restore your backups on another computer. It is shown once in a console window; write it down and keep it like a master password. ' +
      'You can also create it later.', mbConfirmation, MB_YESNO) = IDYES);
  if (not AtriumRun(AtriumToolPath, AtriumEnsureParameters(Interactive), SW_SHOWNORMAL, Code)) or AtriumFailed(Code) then
  begin
    if SuppressibleMsgBox(AtriumExitMessage(Code), mbCriticalError, MB_OK, IDOK) = IDOK then;
    RaiseException(AtriumExitMessage(Code));
  end;
  ForceDirectories(ExtractFileDir(ExpandConstant('{#AtriumSecretsOut}')));
  if (not AtriumRun(AtriumInstalledToolPath, AtriumRegisterParameters, SW_HIDE, Code)) or AtriumFailed(Code) then
  begin
    if SuppressibleMsgBox(AtriumExitMessage(Code), mbCriticalError, MB_OK, IDOK) = IDOK then;
    RaiseException(AtriumExitMessage(Code));
  end;
  if Code = AtriumExitModelsNotInstalled then
    SuppressibleMsgBox(AtriumExitMessage(Code), mbInformation, MB_OK, IDOK);
end;

function AtriumUninstallInit: Boolean;
begin
  Result := True;
  if not AtriumDeleteDataAsked then
  begin
    AtriumDeleteDataAsked := True;
    AtriumDeleteData := (not UninstallSilent) and
      (MsgBox('Also delete the data of this app (its database)?' + #13#10 + #13#10 +
        'No keeps the data, so a later installation finds it again. Yes deletes it for good after a last backup.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES);
  end;
end;

procedure AtriumUninstall;
var
  Code: Integer;
  Parameters: String;
begin
  Parameters := 'unregister-app --app {#AtriumAppId}';
  if AtriumDeleteData then Parameters := Parameters + ' --delete-data';
  if (not AtriumRun(AtriumInstalledToolPath, Parameters, SW_HIDE, Code)) or (Code <> 0) then
    SuppressibleMsgBox(AtriumExitMessage(Code), mbError, MB_OK, IDOK);
end;
