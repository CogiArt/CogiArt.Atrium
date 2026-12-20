# Release readiness for the first tag v0.1.0

Status 2026-12-20, written by the Atrium session on PC 2. No tag is set; tags are the owner's decision (via PC 1).

## Works and is proven in CI

| Area | Windows | Linux (Debian/Ubuntu, PGDG 19) |
|---|---|---|
| ensure, status, register-app, unregister-app, remove | yes (`windows-elevated`) | yes (`linux-elevated`, `linux-install`) |
| Speech service, client key per app, models | yes | yes (no real model download in CI) |
| backup, restore, recovery key, backup-target | yes | yes |
| Payload build | `Save-AtriumPayload.ps1` | `scripts/save-atrium-payload-linux.sh` (arm64 only built, not run) |
| Installed CLI end to end | `windows-elevated` | `linux-install` |

## Missing before a first tag

Blocking for a release that apps can consume:

1. **Task 2.7 versioning**: done in code. `register-app --atrium-min-version` (exit 13); `payload.json` carries `channel` (`dev` default, `release` for tag runs of the release workflow); a release payload refuses an intact installed copy of the same version with other files ("two different builds") and repairs a damaged one. Not done: CI tag-order check is in `release.yml`, but nothing tests the Windows `ensure` path of this end to end (unit tests only).
2. **Release workflow** `release.yml` exists: tag `vX.Y.Z` (refused unless newer than every earlier tag) builds the four payloads (win-x64, win-arm64, linux-x64, linux-arm64) and opens a DRAFT pre-release; `workflow_dispatch` with a version is a dry run (run 50578992402 green on all four payloads). The draft-release job itself has never run (needs a tag).
3. **P10.1/P10.2**: `installer/windows/Atrium.iss.inc` is proven by CI job `inno-silent` (windows-latest, elevated): a sample setup built from the real win-x64 payload installs with /VERYSILENT, registers the app, creates no recovery key, and its silent uninstaller unregisters it and keeps the data (retained entry). Found and fixed by it: the include ran before the payload was unpacked (now ssPostInstall), looked for the tool at an invented path (now read from the ARP entry), and register-app needs the parent of the secrets folder (created). Not proven: the interactive recovery-key prompt, the delete-data Yes path, models download, arm64 Windows.
4. **Linux arm64 run proof**: the linux-arm64 payload builds on a real arm64 runner, but `linux-install` runs x64 only. Windows arm64 has its elevated CI leg.
5. **Owner-gated** (see plan P5): key helper window glance and Uninstall click on PC 1 (elevated); NuGet publish go; second backup copy on PC 2; Hostinger manual Linux run through PC 1.
6. **Signing** is outside this repo (shared signing package with Distill). Unsigned Windows payloads must not be called a release.

Not blocking for v0.1.0 but promised in the spec:

- **P6 Docker**: slice 6.1a only. `docker/Dockerfile` (tool + PostgreSQL 19 client tools) builds and the tool answers in it; `docker/compose.atrium.yaml` (atrium-postgres, atrium-speech, secrets, no published ports) parses (CI job `docker`). The services were never started in CI, and the tool has no Docker mode yet: the provision, backup and restore one-shot jobs need a Docker platform composition (TCP admin connection with the password file, flock on the registry volume) that does not exist.
- **P8 PostgreSQL major upgrade**, **P9 Distill move guide**: not started. Until P8 exists, a future PG major cannot be rolled out by Atrium.
- **P7 Klacks.Common client**: owner decides on the push; nothing in Atrium depends on it, but no app can consume Atrium without it.

## Known gaps in what exists

- Linux `models add` installs through the speech service API; it is only tested with a fake, never with a real download.
- Linux `status` reports the speech service by its health endpoint only; there is no check of the model files' hashes.
- The registry file is 0644 on purpose (apps read it; it holds no secret, only hashes and ports).
- Restore on Linux runs as the unprivileged peer role `atrium_restore`; restoring a backup from the app's own `app-made` folder needs `--confirm-app-made`.
- CI runs on `ubuntu-latest` and `windows-latest` only; no Debian, no older Ubuntu.

## Proposed order

Task 2.7 rest → P10.1/P10.2 (payload zips already come from the release workflow) → arm64 runner proof → owner-gated items → tag (owner).
