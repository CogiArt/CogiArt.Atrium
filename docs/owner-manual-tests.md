# Owner manual tests (what CI cannot prove)

Short checklist, 2026-12-20. Everything else in `docs/release-readiness.md` is proven in CI. Do these on a Windows machine you may
change (a VM is best); an elevated PowerShell is needed for the tool steps.

## 1. Recovery key through the installer (interactive path of `Atrium.iss.inc`)

1. Build the sample setup from a real payload (`scripts/Save-AtriumPayload.ps1 -Rid win-x64 -Out <dir>`, then ISCC on
   `installer/windows/sample/Sample.iss` with `/DAtriumPayloadDir=<dir> /DNoModels`).
2. Run `SampleSetup.exe` normally (not silent). When asked "Create the Atrium recovery key now?" answer **Yes**.
3. A console window must show the key once. Type the last group back. Expected: the setup continues and finishes.
4. `atrium status` (elevated) must show no warning and exit 0; the registry says `recoveryKey.state = confirmed`.
5. Repeat on a clean machine and answer **No**: `atrium status` exits 12 until `atrium rotate-recovery-key` is run.

## 2. Delete data on uninstall

1. With the sample app installed and a table in its database, run its uninstaller normally and answer **No**: the database must stay
   (`atrium status` lists the retained entry); installing the sample app again re-attaches it.
2. Uninstall again and answer **Yes**: a `pre-delete` backup appears in `backups\sampleapp\`, then the database and role are gone.

## 3. Key helper window

Run `atrium-keyhelper.exe` (or open `atrium-keyhelper:`) on a machine whose key state is `missing`. Check: UAC asks, the key is shown once,
nothing is copyable by the program, typing the last group confirms, a second start only names the fingerprint. New (2026-12-20): wait 3 minutes without touching the window while the key is shown: the key must disappear and the message "removed from the screen because the window was idle" appear; start a screen capture or snipping tool while the key is shown: the window area must come out black or empty (capture exclusion).

## 4. Real speech models

`atrium models add --app <id> --model parakeet-tdt-0.6b-v3-int8` downloads several hundred MB; afterwards `atrium status` must list the
model and the speech service must answer a transcription request from the app. Not done in CI on purpose.

## 5. Linux

On a real Debian/Ubuntu server: build the payload with `scripts/save-atrium-payload-linux.sh linux-x64 <version> <dir>`, run
`sudo sh <dir>/install.sh`, then `atrium status`, one `register-app`, `atrium backup --app <id>`, `atrium restore`, `atrium remove`.
Repeat on arm64 hardware once (CI only builds that payload).

## Known limits of the include (do not be surprised)

- If `ensure` or `register-app` fails during setup, the setup stops with an error; the app's own files are already copied and are
  not rolled back by the include. The app setup decides what to clean up.
- If the app uninstaller cannot run `unregister-app` (for example Atrium was removed by hand), it shows a message and continues.
- Silent setups never create the recovery key; the app must show the "No recovery key yet" notice.
