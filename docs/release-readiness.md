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

1. **Task 2.7 versioning** (tag becomes `-p:Version`, `channel` dev/release in `payload.json`, `--atrium-min-version`, exit 11 `AtriumTooOld`). Not started.
2. **Release workflow** (builds both payloads for every RID, attaches them to the release, refuses a tag that is not newer than the last). Only `ci.yml` exists.
3. **P10.2** release artifacts `atrium-payload-<rid>.zip` and `Atrium.iss.inc`, and **P10.1** the Inno include with the recovery-key page. Not started.
4. **Linux arm64 and Windows arm64 run proof**: the arm64 payload builds but nothing runs on an arm64 runner.
5. **Owner-gated** (see plan P5): key helper window glance and Uninstall click on PC 1 (elevated); NuGet publish go; second backup copy on PC 2; Hostinger manual Linux run through PC 1.
6. **Signing** is outside this repo (shared signing package with Distill). Unsigned Windows payloads must not be called a release.

Not blocking for v0.1.0 but promised in the spec:

- **P6 Docker** (image, compose fragment, provision/backup/restore jobs): not started.
- **P8 PostgreSQL major upgrade**, **P9 Distill move guide**: not started. Until P8 exists, a future PG major cannot be rolled out by Atrium.
- **P7 Klacks.Common client**: owner decides on the push; nothing in Atrium depends on it, but no app can consume Atrium without it.

## Known gaps in what exists

- Linux `models add` installs through the speech service API; it is only tested with a fake, never with a real download.
- Linux `status` reports the speech service by its health endpoint only; there is no check of the model files' hashes.
- The registry file is 0644 on purpose (apps read it; it holds no secret, only hashes and ports).
- Restore on Linux runs as the unprivileged peer role `atrium_restore`; restoring a backup from the app's own `app-made` folder needs `--confirm-app-made`.
- CI runs on `ubuntu-latest` and `windows-latest` only; no Debian, no older Ubuntu.

## Proposed order

Task 2.7 → release workflow → P10.1/P10.2 → arm64 runner proof → owner-gated items → tag (owner).
