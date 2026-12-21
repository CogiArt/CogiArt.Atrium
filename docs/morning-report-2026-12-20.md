# Atrium morning report, 2026-12-20

Written by the Atrium session on PC 2 (OLDHOERBI). Main is `9446051` or later; CI was green on every code slice listed here.

## Done since 2026-12-19

- **P4 backups and recovery (Windows):** encrypted `.atrbak` per app, nightly task, retention, restore with row-count check and rename swap, recovery key (shown once, rotate), second backup target, key helper `atrium-keyhelper.exe` with URL scheme.
- **P5 Linux (Debian/Ubuntu, PGDG 19), all commands:** ensure, status, register-app (key ring, env file, per-app speech key), unregister-app, backup, restore, models, rotate-recovery-key, backup-target, remove. Own cluster `19/atrium`, peer auth, speech service `atrium-speech.service`, Linux payload script and `install.sh` with checksum check.
- **Exit codes:** 0-12 as before; new **13 `AtriumTooOld`** (`register-app --atrium-min-version`). Plan said 11, but 11 is "models not installed"; spec, README and tests follow 13.
- **Release workflow `release.yml`:** tag `vX.Y.Z` (must be newer than all earlier tags) builds four payloads and opens a draft pre-release only. Dry run via dispatch built all four payloads (run 50578992402).
- **Bugs found by the new tests and fixed:** ensure after a keep-data removal made a new install id and refused its own cluster; Linux status never asked the speech service; delete-data failed after a restore (the `_prerestore_` copy depended on the role; Windows too).
- **P10.1/10.2 first slice:** `installer/windows/Atrium.iss.inc` (ensure, register-app, exit-code messages, optional recovery key through the tool's console, delete-data prompt default No) plus a sample setup that ISCC compiles in CI (job `inno-include`, green). The draft release attaches the include. Now proven in CI job `inno-silent` (CI 50598494406): silent install registers the app, silent uninstall keeps the data. That run found three real bugs in the include (hook step, tool path, missing parent folder), all fixed. Not proven: interactive recovery-key prompt, delete-data Yes, model download, arm64. The recovery key is the tool's console window, not a wizard page.
- **P7 prep (7.1-7.3 reader side), PUSHED to CogiArt.Common main on the owner's go ("Bibliothek hochladen", 2026-12-20; commits e2a5c29, 8fc9381, c77c6cb):** separate clone `C:\Repos\CogiArt.Common-atrium` (push URL disabled), 2 local commits on its `main` (`e2a5c29`, `8fc9381`), additive only: `CogiArt.Common.Api/Atrium/` reader, notices (no recovery key, nightly older than 26 h, postponed PG major), speech-settings mapping, pinned schema copy + `ATRIUM_PIN` hash guard, golden vectors = Atrium's registry samples, README row, DevKnowledge draft `docs/knowledge/atrium-registry-client-2026-12-20.md` (not uploaded). 23 Common tests incl. architecture guards pass locally. Not done: wiring into the speech area, UI notices, 7.4 app-side restore. The Common suite has one failing test, `An_expired_key_still_opens_it_and_no_new_key_is_made`, that also fails on the untouched origin/main (checked in a clean worktree); everything else (2922 tests) is green. DevKnowledge: `common/atrium-registry-client-2026-12-20.md`, `atrium/release-readiness-2026-12-20.md`, `atrium/auditus-move-to-atrium-design-2026-12-20.md` uploaded.
- **Key helper hardening (review item 6):** the shown key is wiped after 3 minutes without input (`KeyDisplayClock`, 4 unit tests) and the window is excluded from screen capture (`SetWindowDisplayAffinity`). The window code itself is not unit-tested; owner steps added to `docs/owner-manual-tests.md`.
- **P9 design (plan only):** `docs/guides/auditus-move-to-atrium-design.md`: steps, rollback, risks, throwaway-VM dry run, and the gaps found in the tool: Linux `register-app` ignored `--database` (fixed), Linux `ensure` ignored the legacy-Auditus guard (fixed); still open: no plain-dump load / model copy path, no disk check. Nothing of Auditus was read or touched; every Auditus fact in it is the spec's description and is marked to be checked.
- Docs: `docs/release-readiness.md`, README Linux section, DevKnowledge `atrium/atrium-linux-native-2026-12-20.md`.

## Verified where

| Claim | On real hardware | Only in CI |
|---|---|---|
| Windows ensure/register/backup/restore/remove | no (PC 2 is not elevated) | yes, `windows-elevated` x64 and arm64 |
| Linux all commands, speech service, installed CLI end to end | no | yes, `linux-elevated`, `linux-install` on ubuntu-latest (x64) |
| Key helper window | no | only unit and CI tests, nobody has looked at the window |
| Payload builds, four RIDs | no | yes (dispatch dry run) |
| Linux arm64 payload | no | built on an arm64 runner, never run |
| Real speech model download, real Stt transcription | no | no (fake in unit tests; CI starts the real Stt without a model) |

Manual steps the owner needs for the unproven paths: `docs/owner-manual-tests.md`.

## Owner-gated (not mine to do)

1. Hostinger manual Linux run (via PC 1): `sudo sh install.sh` from a built Linux payload on a real server.
2. Key helper window glance and the Uninstall click (PC 1, elevated).
3. NuGet publish go (`Atrium.Backup.Format`).
4. P7 push go (CogiArt.Common main stays untouched until then).
5. v0.1.0 tag go (the workflow only makes a draft).
6. Signing of the Windows payloads (outside this repo).
7. Second backup copy on PC 2.

## Known and unfixed

- Task 2.7: channel and same-version rule are in and unit-tested (3 tests with a fake installer), not run through a real elevated `ensure`.
- P10.1/P10.2: silent paths proven in CI; interactive and delete-data paths not. P6 Docker: 6.1a image + compose fragment, 6.1b services start in CI and 6.1c `ensure` as provisioning job (run 50769882179) (PostgreSQL 19 healthy, speech container up; run 50609499704) are built; the tool has no Docker mode (6.1c-6.3 designed, not built; see readiness doc). P8 PG major upgrade, P9 Auditus move guide not started.
- `release.yml` draft-release job has never run (needs a tag).
- Linux: `models add` untested with a real download; no Debian or older-Ubuntu runner; restore does not yet put a missing key ring folder back with the right owner (restored folders end up root-owned).
- Duplicated composition setup between Windows and Linux; `RestoreMode`/`PgConnectionStyle` are flags, not strategies.
- Registry is 0644 on purpose (no secrets in it).
