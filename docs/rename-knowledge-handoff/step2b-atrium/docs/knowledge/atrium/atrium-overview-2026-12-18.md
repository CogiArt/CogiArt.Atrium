# Atrium: shared silent base of Auditus, Dictor, Ratio and Ianus (overview, 2026-12-18)

Status 2026-12-18: design only, spec FINAL and owner-approved (written on PC 2, nothing built yet); **superseded by "Stand 2026-12-19"
below: building has started.** Source of truth: public repo
`CogiArt/CogiArt.Atrium`, `docs/specs/2026-12-18-atrium-design.md`; this overview follows commit `0976ad9` (the spec after the
builder check; F1-F4 are now designed in it, section 13 "Open points" says "None"). Owner decisions of 2026-12-18 are binding and all
approved.

## Stand 2026-12-19 (build started, decisions of the day)

Checked on GitHub (`CogiArt/CogiArt.Atrium`, plan `docs/plans/2026-12-18-atrium-implementation.md`, PC 2 builds):

- **Build state:** `main` is at `7da723e` (CI green, incl. `windows-elevated` on win-x64 and win-arm64, Linux and Windows
  build-tests). **P1 is done** (registry, provisioning lock, safe paths and ACL helpers, `ensure`, `status`, Windows service). Hardening
  after the security review: resume of an interrupted first install, replacing the program files with rollback, `NetworkService` gets
  access to the data folder only once the cluster marker exists (and no delete while it can write), reparse-safe tree deletes.
  **P2 has started:** Task 2.1 (role and database per app; passwords set through a client-computed SCRAM verifier, never plaintext SQL)
  and Task 2.2 (app key escrow and per-app backup folders) are done; 2.3 secrets out, 2.4 `register-app`, 2.5 `unregister-app`/`remove`
  and 2.6 `dev-provision` are still open. P3 to P10 are not started.
- **Klacks.Stt floor is now 1.3.0** (tag `v1.3.0` = `ac5a352`, plan decision PC2-22): the admin key comes from a file
  (`Stt__ApiKeyFile`, so it never sits in a child process environment) and `GET /version` exists. This removes the former blocker of
  Task 3.2. The "floor 1.2.0" remark in "Architecture" is the 2026-12-18 value.
- **Owner confirmed 2026-12-19: ONE PostgreSQL server per machine, and a SEPARATE database plus restricted role per app** (not one shared
  database for all apps).
- **Owner decision 2026-12-19: Dictor's server mode runs on the Auditus server** (no own VM). Order: the Auditus server moves to Atrium
  first (owner-gated, native move guide above), then Dictor joins. New plan Task 5.5, test `Two_apps_with_key_rings_on_one_server`:
  `auditus` and `dictor` registered with their own OS user, key-ring folder and certificate; each reaches only its own DB (peer
  authentication), cannot read the other's secrets file, key ring or certificate; a backup holds only its own key-ring section;
  unregistering one leaves the other running.
- **Agreements between the two sessions (PC 1 = Auditus/Dictor side, PC 2 = Atrium):**
  - Apps tolerate the extra secret file `Atrium__BackupKey` next to the connection string and speech key.
  - The app installer creates the key-ring certificate and `Security__KeyRingCertificatePassword` (password only from a file) and passes
    `--keyring-dir`, `--keyring-cert` and `--keyring-cert-password-file` to `register-app`.
  - Speech: the app reads `Speech__LocalSttUrl` (AtriumSpeech, port 5575 from the registry) and `Speech__ApiKey`.
  - Linux: the app service gets an `EnvironmentFile` and connects with peer authentication.
  - Migration test under the restricted role (`App_role_runs_an_ef_style_migration`: `__EFMigrationsHistory`, identity column, `ALTER
    TABLE`, index, `UPDATE`); Dictor's migrations use no extension, so `register-app` creates none (an app that needs one makes
    `register-app` create it, because a NOSUPERUSER owner can only create trusted extensions).
- **Coordination (owner 2026-12-19):** the PC 1 session leads, PC 2 builds Atrium.

## Purpose

Today every app brings its own PostgreSQL and its own Klacks.Stt (Auditus: `CogiArtAuditusPostgres`, `CogiArtAuditusStt`; Dictor and
Ratio would add two more of each). That costs RAM (one loaded speech model about 1.45 GiB), triples upgrade and backup work and makes
every installer re-solve ports, ACLs and credentials. Atrium solves this once per machine or server.

Family principle: **Auditus reads, Dictor writes, Ratio conducts, Atrium is the house.** Each app stays standalone, never one
program. Atrium is not an app, more like a DLL: it does nothing on its own and lives only through the apps. **Klacks itself is NOT part
of Atrium**: it keeps its own database (`KlacksPostgres`) and speech service (`KlacksStt`); Atrium never touches them.

## Decisions (owner, 2026-12-18)

- One PostgreSQL and one Klacks.Stt per machine or server, as two separate services, no broker, no supervisor process, no UI, no start icon.
- Each app gets its own database and its own restricted role (`NOSUPERUSER NOCREATEDB NOCREATEROLE`, `REVOKE CONNECT FROM PUBLIC`).
  The installer creates them through the Atrium provisioning tool; the app never sees the admin credential (kept in a locked admin folder).
- Bundled in each app setup; the first app installs Atrium, later apps only register. Own uninstall entry "Atrium" in Installed apps,
  removal refused while apps are registered, Atrium removed with the last app, data kept by default.
- Atrium owns the PostgreSQL major (19 today). A new major ships only after all apps are tested together; central dump/restore
  upgrade with backup and a kept fallback cluster. Never downgrade.
- Nightly encrypted backup per app, 14 days retention, plus before PG upgrades and DB-changing app updates; owner recovery key shown once.
- Existing Auditus installations are not moved automatically: one written manual guide with a test copy and a way back. The owner's live
  Auditus server is native (`server-setup.sh`).
- Runtime part (find Atrium, own connection, own backups list and restore) lives in CogiArt.Common; the rule itself is implemented in
  CogiArt.Atrium and consumed through CogiArt.Common.
- F1 (owner, later 2026-12-18; now in spec 8.11): a PG major switch is never automatic and never an error. Each Atrium release that
  ships a new major carries a fixed list `pins/major-<n>-min-apps.json` ("PG N needs Auditus >= x, Dictor >= y, Ratio >= z, Ianus >= w"). The
  tool records each app's version at `register-app` and at app updates (`--app-version`). `upgrade-postgres` (run by an app setup's
  `ensure` when its payload brings a new major) runs only when every registered app meets its minimum; otherwise it is postponed: the
  old major keeps running, the registry gets `postgres.pendingMajor` with the apps still below, the apps show a notice, and the next
  app update that satisfies the list retries. Retained databases are carried along, not checked. There is still no runtime version
  check in the apps themselves; the app CI runs against the current and the next major for one release.
- F2 (spec 8.10): recovery key for silent or Store installs: while the registry says `recoveryKey.state = "missing"`, the app shows "no
  recovery key yet" with a button that starts the tiny elevated helper `atrium-keyhelper.exe` (manifest `requireAdministrator`, so UAC
  asks). It creates the key pair, re-wraps existing backups, shows the private half once (print / write down, typing back the last
  group) and does nothing else. It is the only visible Atrium window; still no start-menu entry. Starting it: Dictor's Tauri shell
  starts the exe directly; browser UIs (Auditus) use the URL scheme `atrium-keyhelper:` (see "Key helper URL scheme"); Linux or
  server: the app shows the documented command `sudo atrium rotate-recovery-key`; Docker: `docker compose run --rm atrium-provision
  rotate-recovery-key`.
- F3 (spec 8.10): backups carry, in a further separate section with its own data key sealed only by wrap 1 (machine key) and wrap 2
  (recovery key), never by the app key, the app's own key-ring certificate and its password (files named at `register-app
  --keyring-cert <file> --keyring-cert-password <file>`, read by the elevated nightly task). An app, or a thief of its secrets, can open
  its DB history but not the certificate. A restore on a new PC with the recovery key brings DB, key-ring folder and certificate back;
  the app-side restore never needs that section. The recovery key is as sensitive as a master password (setup page and helper say
  so). Docker: the backup job mounts each app's certificate files read-only.
- F4 (spec 3, 7, 8.5): several instances of one app per server (company server) are a non-goal of the first cut; the registry schema
  reserves an optional `instance` field now (it is in the `apps` entry example, value `null`).
- Later: a shared sign-in service in Atrium (own small service, own DB, multi-user-ready). Auditus and Ratio get multi-user later.
  Only a slot is reserved now (registry key `signIn`, DB/role `atrium_signin`, port 5574).

## Architecture

- Atrium consists of exactly: PostgreSQL service, Stt service (model idle-unload 300 s), nightly backup as OS scheduled task (Task
  Scheduler as SYSTEM, systemd timer or cron, compose one-shot job), the provisioning tool `atrium` and the registry file `atrium.json`.
- Approach A (chosen): installer-driven provisioning. Rejected: B a broker service (privileged endpoint, new attack surface), C a
  one-time admin file (app would see the admin credential).
- Tool commands (idempotent): `ensure`, `register-app`, `unregister-app`, `backup`, `restore`, `upgrade-postgres`, `models`, `status`,
  `rotate-recovery-key`, `drop-fallback`, `remove`, `dev-provision`.
- `atrium.json` is registration store and discovery file (no secrets, readable by apps; apps never assume a port). Writes are locked and
  atomic. The tool refuses to touch any cluster without its `atrium-cluster.json` marker (protects Klacks and old Auditus).
- Reference count = number of registered apps. Uninstall with "keep data": DB renamed `<db>_retained_<date>`, role NOLOGIN, listed
  under `retained`, not counted.
- Speech: one client key per app, Stt floor 1.2.0 (per-request model choice); only the elevated tool installs models, apps get no `InstallKey`.
- Platforms: Windows x64/arm64 (Inno includes the bundled payload), Linux native (own cluster `19/atrium`, peer authentication), Docker
  (compose fragment with provision and backup one-shots). Tool is a self-contained single file per RID.

## Ports and names

- Services: `AtriumPostgres` (display "Atrium Datenbank" / "Atrium Database") and `AtriumSpeech` ("Atrium Sprache" / "Atrium Speech"),
  Linux `atrium-postgres`, `atrium-speech`. Display names follow the language of the setup that first installed Atrium; technical names never change.
- Ports: `AtriumPostgres` from 5580 (search 5580-5629), `AtriumSpeech` from 5575 (5575-5579), loopback only; chosen once, recorded in
  the registry, never re-searched. Docker: internal only.
- Paths: Windows `C:\Program Files\Atrium`, `C:\ProgramData\Atrium\{pgdata\19,stt-models,backups\<app>,logs,admin}`; Linux `/etc/atrium`, `/var/lib/atrium`.
- No name contains "Klacks"; no collision with `KlacksPostgres` (5439+), `KlacksStt` (5091), `CogiArtAuditus*`, `CogiArtDictor*`.

## Backups

- Per app: `backups\<app>\<app>-<timestamp>-<reason>.atrbak`, `pg_dump -Fc`, AES-256-GCM, nightly about 02:30, 14 days. Backups run as
  non-superuser role `atrium_backup` (`pg_read_all_data`, plus `BYPASSRLS`: see "Builder-check fixes").
- The data key has three wraps: machine key ring, owner recovery public key (X25519), per-app backup key. Another app's backups are
  unreadable twice (folder ACL and key).
- Recovery key: private half shown once at the first interactive setup (base32 groups), never stored. Silent and Store setups create
  none: the registry says `missing`, the app shows "no recovery key yet" with a button that starts the tiny elevated Atrium helper
  (UAC, F2) showing the key once; `atrium rotate-recovery-key` does the same on the command line. Without the key a backup from a lost
  machine cannot be opened. The key is as sensitive as a master password.
- Key-ring sections: the app's key-ring folder (if registered with `--keyring-dir`) is a second encrypted section, because a DB
  without its key ring is useless. Key-ring certificate section (F3): see the F3 decision above; sealed only by machine key and
  recovery key, so a new-PC restore brings everything back.
- Restore from the app button: the app restores its OWN DB with its OWN role (maintenance mode, app-made safety backup, single-transaction
  restore with row-count check, all or nothing). New machine, removed or retained app: elevated `atrium restore --recovery-key-prompt`.
- Off-site copies are the customer's job; Atrium only writes to a configurable folder.

## Migration

- Existing Auditus installs are moved by hand (guide: inventory, rehearsal backup, Atrium beside the old install with
  `--allow-legacy-auditus`, restore into a copy, verify, switchover window, old services stopped and disabled not deleted, rollback).
- A new Auditus setup detects the old structure (`CogiArtAuditusPostgres`, `CogiArtAuditusStt`) and stops with exit 6 and a hint.
  `atrium ensure --app-hint auditus` runs the same detector (checked once, in the tool); the flag `--allow-legacy-auditus` suppresses
  exit 6 for that one run (the move guide uses it; Dictor and Ratio setups never pass the hint).
- **Native move instruction for the owner's live Auditus server (owner: the live server is native; spec 8.15).** Ubuntu,
  `server-setup.sh`, PGDG cluster `19/main` with DB and role `auditus` by peer authentication and no TCP port, units `auditus-api`,
  `auditus-stt`, `auditus-backup.timer`, Caddy in front over the unix socket `/run/auditus/api.sock`, speech key in
  `/etc/auditus/stt.env`, age backups to the public key in `/etc/auditus/backup-recipient.txt` (private identity once written to
  `/root/auditus-backup-identity.txt`). Steps:
  1. Inventory: Auditus version, DB size, key ring `/var/lib/auditus/keyring` and its certificate (password manager), models in
     `/var/lib/auditus-stt`, free disk at least 3x DB size. Confirm the age identity is in the password manager before anything else.
  2. Rehearsal: `auditus-backup pre-deploy` (age dump + key ring), copy it off the server, test-decrypt it with the age identity.
  3. Install Atrium beside it: `atrium ensure --allow-legacy-auditus` creates cluster `19/atrium` (port 5580, own socket dir) and
     `atrium-speech`; `19/main` and `auditus-stt` keep running. `register-app --app auditus --database auditus_copy` (peer map for a
     temporary OS user, no public route).
  4. Restore the rehearsal dump into `auditus_copy`; verify row count per table old vs. copy and migration history equal; start a
     second API instance on its own socket against the copy (health, login, one note read). Caddy is not touched.
  5. Switchover window (data-loss limit said beforehand): stop `auditus-api`; final `auditus-backup pre-deploy`; `register-app --app
     auditus` (real DB), restore, verify as in 4; change only `/etc/auditus/auditus.env` (connection string to the Atrium socket or
     port, `Speech__LocalSttUrl`, `Speech__ApiKey` = new client key; the old file kept as `auditus.env.pre-atrium`); start
     `auditus-api`; smoke test. Caddy, the socket path, the key ring and its certificate stay as they are.
  6. `postgresql@19-main`, `auditus-stt`, `auditus-backup.timer` are stopped and disabled, not deleted. Old age backups and the age
     identity stay valid for restoring the pre-Atrium state; Atrium's own backups start that night.
  7. Rollback: stop `auditus-api`, put back `auditus.env.pre-atrium`, enable and start `postgresql@19-main`, `auditus-stt`,
     `auditus-backup.timer`, start `auditus-api`. Data written after the switchover is lost unless exported.
  8. Only after owner approval (earliest after 14 days of green Atrium backups): drop `auditus_copy`, remove cluster `19/main`,
     `auditus-stt` and the old timer. Keep the age identity as long as old age backups exist anywhere.
  Windows test machines follow the same steps with `CogiArtAuditusPostgres`/`CogiArtAuditusStt` and `ProgramData\CogiArtAuditus`. The
  company-server compose variant is not covered (no live installation of it).
- Dictor and Ratio install side by side. Adoption order: Dictor, Auditus, Ratio.

## Builder-check fixes (spec corrected after the builder check, commit 0976ad9)

- **`atrium_backup` role with BYPASSRLS:** `pg_read_all_data` does not bypass row-level security and `pg_dump` sets `row_security=off`,
  so it fails on an RLS table without `BYPASSRLS`. The role is `NOSUPERUSER NOCREATEDB NOCREATEROLE BYPASSRLS`, member of
  `pg_read_all_data`, `CONNECT` granted per app DB; the tool sets `BYPASSRLS` once at `ensure` as superuser (only superusers may). Large
  objects: the docs list them under `pg_read_all_data`; CI checks it on PG 19 with a large object, and the backup compares the large-object
  count in the dump with `pg_largeobject_metadata` and fails loudly on a difference. No backup ever needs the superuser; the Docker
  backup job runs without it (Linux maps root to `atrium_backup` by peer authentication).
- **Counts in the same snapshot:** the job opens a `REPEATABLE READ` transaction, calls `pg_export_snapshot()`, counts the rows in that
  transaction and runs `pg_dump --snapshot=<id>` while it stays open, so counts and dump match under concurrent writes. The row
  counts live in a separate encrypted section (same data key), so their number never limits the header (4-byte length + JSON).
- **App-key copy for re-attach:** each app has a random 256-bit per-app backup key (wrap 3, written only to the app's secrets as
  `Atrium__BackupKey`). The tool also keeps a copy in `admin\app-keys\<app>.key` (DPAPI LocalMachine on Windows, 0600 on Linux, inside
  the `atrium-admin` secret volume on Docker), because the app's secrets go with an uninstall: re-attaching a retained DB writes
  the same key back, so old backups open again.
- **Docker restore one-shot job (PC2-15):** copying PG binaries into foreign app images breaks (libc, libpq, ICU differ). The app writes
  `restore-request.json` into its own request volume; a host systemd path unit `atrium-restore@<app>.path` (installed with the compose
  bundle, passive, no running process) starts `docker compose run --rm atrium-restore --app <app>`. The job uses the Atrium image
  (tools of the server's major), mounts only that app's secrets (own role credential, app key), its backup subfolder and request
  volume, and runs the same flow; no admin credential. On a host without systemd the app shows the command for the operator.
- **Stt admin key as Docker secret:** Klacks.Stt compares `Stt__ApiKey` as plaintext (`SttOptions.cs`), so a hash is not possible
  without a Stt change. Docker: secret `atrium-speech-admin`, readable only by `atrium-speech` and `atrium-provision`. Windows: the key
  is never put into the service's registry environment; if Stt cannot read it from a file, a small Stt package adds
  `Stt__ApiKeyFile`. Client keys: one `"<app> <sha256>"` line per app in the client key file (0400, atomic render); the plain client
  key goes only to the app's secrets.
- Also corrected: ports (Docker internal only), the exit-code list (0-10, 6 = old Auditus structure, 7 = port problem, 9 = recovery
  key mismatch, 10 = restore verification failed), `atrium.json` lock (named mutex + lock file, wait 10 min, exit 3) and atomic write
  with `.bak`.

## Key helper URL scheme `atrium-keyhelper:` (review verdict: accepted with conditions)

- Purpose: a browser UI (Auditus) cannot start an exe; `ensure` registers the URL scheme `atrium-keyhelper:` (spec 8.10: no
  arguments accepted; the browser asks before opening it, then UAC asks).
- Conditions: (1) the URL carries no behaviour-changing parameters (the same helper behaviour whatever follows the scheme);
  (2) the helper shows or creates the key only after UAC (`requireAdministrator`), never before; (3) it never writes the key to the
  clipboard, a file or a log (shown once on screen, last group typed back); (4) single instance (a second start while one runs does
  nothing new).
- Reason for the conditions: any web page can try to open a registered URL scheme, so the scheme must be a harmless trigger.

## Open points

The spec's section 13 says "None": all of O1-O9 and F1-F4 were answered by the owner on 2026-12-18 and are binding.

- O1 confirmed: the rule lives in CogiArt.Atrium, apps consume it through CogiArt.Common. O2 accepted: an app may read its own backup
  history (its app key opens only its own backups).
- O3 closed (resolved by F2, now specified in spec 8.10): unattended and Store installs get the key later through the in-app button and
  the elevated helper; `rotate-recovery-key` stays as the command line way. Until then backups are wrapped by the machine key only
  (`recoveryKey.state = "missing"`, apps show a warning).
- O4 the live Auditus server is native (guide above). O5 no app needs the `vector` extension, `register-app` creates none.
- O6 Linux: script first, `.deb` later. O7 keep using the arm64 PG engine from the Klacks.Api release. O8 ports as proposed (the Klacks
  scan width is still unverified, the port search covers a collision). O9 every setup installs both speech models, Parakeet and Ribbon.
- O10 closed (F1 specified in spec 8.11): the list is `pins/major-<n>-min-apps.json` in CogiArt.Atrium, apps report their version at
  `register-app` / `--app-version`, the registry carries `postgres.pendingMajor`; still no runtime check in the apps.
- O11 closed (F4): the `instance` field is in the registry schema (`apps` entry); multi-instance company-server use stays deferred.
- Risks: shared PG is a shared failure (R1); one app's uninstall/upgrade can affect the others (R2); recovery key never created on
  unattended installs (R3); dump/restore downtime for large DBs (R4); arm64 PG engine from a Klacks.Api release (R5); unsigned elevated
  binaries trigger SmartScreen (R6); Stt 1.2.0 floor and archive re-download, the tool must check the archive version before deleting
  anything (R7); app-side restore (`DROP OWNED` + restore as the app role) is destructive library code and needs tests with a broken
  dump and a security review (R8); later sign-in means one stolen session opens all apps (R9).
- Work packages W1-W15 are in the spec section 12 (schemas and registry, `ensure`, register, speech, backup format, restore, app-side
  restore, Linux, Docker, CI, CogiArt.Common client, major upgrade, Auditus move guide, app adoption, signing).

## Links

- Spec: `https://github.com/CogiArt/CogiArt.Atrium/blob/main/docs/specs/2026-12-18-atrium-design.md`
- Repos: `CogiArt/CogiArt.Atrium` (tool, backup format, packaging), `CogiArt.Common` (`CogiArt.Common.Api/Atrium/` runtime client)
- Related: CogiArt.Auditus (company-server compose is the proven blueprint), CogiArt.Dictor, Ratio (third app), Klacks.Stt
