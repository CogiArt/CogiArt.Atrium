; Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only
; Sample app setup that includes Atrium.iss.inc; CI compiles it with ISCC to keep the include valid.
#ifndef AtriumPayloadDir
#define AtriumPayloadDir "..\..\..\build\sample-payload"
#endif
#define AtriumAppId "sampleapp"
#define AtriumServiceAccount "NT SERVICE\SampleApp"
#define AtriumServiceName "SampleApp"
#define AtriumSecretsOut "{commonappdata}\SampleApp\secrets"
#ifndef NoModels
#define AtriumModels "parakeet-tdt-0.6b-v3-int8"
#endif
#define AtriumMinVersion "0.1.0"
#define AtriumAppVersion "1.0.0"

[Setup]
AppName=Sample App
AppVersion=1.0.0
DefaultDirName={commonpf64}\SampleApp
PrivilegesRequired=admin
OutputDir=..\..\..\build\sample-out
OutputBaseFilename=SampleSetup
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

#include "..\Atrium.iss.inc"

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then AtriumInstall;
end;

function InitializeUninstall: Boolean;
begin
  Result := AtriumUninstallInit;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then AtriumUninstall;
end;
