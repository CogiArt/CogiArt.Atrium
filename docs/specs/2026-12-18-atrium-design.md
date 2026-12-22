# Atrium: shared base for Auditus, Dictor, Ratio and Ianus (design)

Date: 2026-12-18. Written on PC 2. **Status: FINAL (owner-approved 2026-12-18).** Design only: nothing was built, run or changed. Owner decisions of 2026-12-18 are
binding (O1-O9 and F1-F4 answered, §7, §13); corrected after a builder check; everything marked "PC 2 call" is a builder-level choice made here and may be changed by the builder with written reasons.

- Bases read: CogiArt.Auditus `origin/main` = `3cec6cd1` (read-only checkout), CogiArt.Common `origin/main` = `b116e92`, this repo
  `40feb31`. DevKnowledge searched ("shared PostgreSQL Stt for Auditus Dictor Ratio", "Auditus backup recovery key live server"):
  no Atrium entry exists; the Auditus and Dictor overviews were the only hits.
- Tags: **[read]** = seen in code at the bases above; **[given]** = fact from the owner/coordinator brief, not re-checked here;
  **[not verified]** = inference. Paths: `D:` = Auditus `deploy/windows/`, `DL:` = Auditus `deploy/`, `CS:` = Auditus
  `company-server/`, `L:` = CogiArt.Common `CogiArt.Common.Api/`, `GAPS` = CogiArt.Common
  `docs/proposals/2026-12-18-dictor-windows-installer-gaps.md`.
- Sizes: S ≤ 1 day, M 2-4 days, L ≥ 1 week (one agent, incl. tests and CI runs).

## 0. Owner summary (plain, for 1:1 translation)

1. Atrium is not an app, more like a DLL: it does nothing on its own, it lives only through Auditus, Dictor, Ratio and Ianus.
   It brings one database server and one speech service per computer, plus a nightly backup task. No start icon; its only window is the recovery-key helper.
   Outwardly Atrium is one product with one name and one uninstall entry. Inside it runs two separate services, "Atrium Datenbank"
   and "Atrium Sprache" (names shown in the setup language). There is no supervising program.
2. Klacks is not part of Atrium. Klacks keeps its own database and its own speech service. Atrium never touches them.
3. Each app gets its own database and its own limited account. No app can read the data of another app.
4. The administrator password of the database stays in a locked Atrium folder. The apps never see it.
5. The app's setup sets up Atrium the first time. Every later app only registers itself.
6. Atrium shows up as its own entry in "Installed apps". You cannot remove it while an app still uses it.
   Each app can restore its own backup with a button, without an administrator password.
7. When the last app is removed, Atrium goes too. Your data stays on disk unless you choose to delete it.
8. Atrium backs up each app separately every night, keeps 14 days, and also backs up before every upgrade.
9. Backups are encrypted. At the first interactive setup Atrium shows a recovery key once. Print it and keep it safe.
   A silent setup creates no key; the app then shows a notice and a button that opens a small Atrium window to create and show it.
   The recovery key is as sensitive as a master password: it also opens the app's key ring certificate.
10. With the recovery key you can restore a backup on a new computer. Without it, a backup from a lost computer cannot be opened.
11. A new database version is switched only when every app is ready for it; otherwise Atrium waits.
12. Your existing Auditus installations are not moved automatically. There will be a written guide with a test copy and a way back.
13. A shared sign-in for all apps comes later. Atrium only keeps a place free for it now.

## 1. Intent: why Atrium

Today every app brings its own PostgreSQL and its own Klacks.Stt. Auditus on Windows installs `CogiArtAuditusPostgres` (port search
from 5470, 100 ports, `D:AuditusInstallCommon.ps1:23-24` [read]) and `CogiArtAuditusStt` (5095) [given]; Dictor planned its own
`CogiArtDictorPostgres` and `CogiArtDictorStt` (GAPS §3); Ratio will need the same. Three clusters and three speech services on one
PC cost RAM (one loaded speech model ~1.45 GiB, GAPS §3), triple the upgrade and backup work, and make every installer re-solve
ports, ACLs and superuser handling. Atrium solves these once, in one place, on Windows, Linux and Docker alike (D1).

**Atrium is not an app, more like a DLL: it does nothing on its own, it lives only through Auditus, Dictor, Ratio and Ianus** (owner,
binding). Atrium therefore consists of exactly: the PostgreSQL service, the Stt service (model idle-unload), a nightly backup run as
an OS scheduled task (Windows Task Scheduler as SYSTEM, systemd timer or cron, compose job), the provisioning tool run by installers,
and the registry file. **No additional always-running Atrium service, no broker, no UI, no start-menu entry** (only the uninstall
entry in "Installed apps").

## 2. Goals

- G1 One PostgreSQL and one Klacks.Stt per machine or server, shared by Auditus, Dictor, Ratio and Ianus.
- G2 Strict isolation per app: own database, own restricted role, own Stt client key (D2, D4).
- G3 The administrator credential is used only by elevated provisioning, never by an app at runtime (D3).
- G4 Same concept on Windows (x64, arm64), Linux native and Docker; installers stay thin (D1).
- G5 Reference-counted lifecycle: first app installs Atrium, last app removes it, data kept by default (D4).
- G6 Nightly encrypted per-app backups, restorable per app, restorable on a new machine with the recovery key (Q5).
- G7 One central PostgreSQL major upgrade for all app databases with backup and fallback (Q2).

## 3. Non-goals

- Klacks (the planning product) using Atrium. Klacks keeps `KlacksPostgres` (port from 5439) and `KlacksStt` (5091, Stt 1.1.1)
  [given; Klacks scan width not verified].
- Automatic migration of existing Auditus installations (Q4).
- A user interface or start icon for Atrium (Q3).
- The design of the shared sign-in service (only its slot is reserved, §8.13).
- Off-site backup copies (NAS, disk, cloud): the customer's job; Atrium only writes to a configurable folder (Q5).
- Per-app PostgreSQL version ranges or runtime version checks (Q2).
- Linux other than Debian/Ubuntu with `postgresql-common` (PC2-14); RHEL-like systems are out for now.
- More than one instance of the same app per host, i.e. the company server (owner 2026-12-18, F4); the registry schema reserves an
  optional `instance` field now.

## 4. Anti-goals (things Atrium must never do)

- Never stop, change, reuse or delete a Klacks service, folder, port or cluster, even if it looks idle.
- Never hand the admin credential, the machine backup key or another app's credential to an app.
- Never let apps share tables, schemas or roles; never grant `CONNECT` to `PUBLIC`.
- Never downgrade PostgreSQL or Stt, never delete a cluster or data folder during an upgrade before the owner approves.
- Never send data anywhere (no telemetry, no cloud backup).
- Never store the recovery key (private half) in plain form on the machine.
- Never log secrets (passwords, keys, connection strings with passwords).

## 5. Constraints

- C1 PostgreSQL 19 today, payload pins as Auditus (`D:postgres.json` [read]: EDB `postgresql-19.0-1-windows-x64-binaries.zip`, arm64
  engine from CogiArt.Atrium release `postgres-engine-19.0-pgvector0.8.7-r2`). Linux: PGDG `postgresql-19` (DL:`server-setup.sh`) [read].
- C2 None of the apps needs a superuser extension [given]. If an app ever needs `vector` (the arm64 engine carries pgvector),
  the provisioning tool would create it at `register-app`, never the app (owner O5: no app needs one today).
- C3 Klacks.Stt: `Stt__ApiKey` = admin (model install), `Stt__ClientKeyFile` = clients (models list, transcribe, speech), since 1.1.1;
  per-request model choice (form field `model`) only from 1.2.0; no version endpoint [given]. Client key file format: lines
  `name sha256`, mode 0400, rendered atomically, as Auditus' company server does (`CS:templates/compose.base.yaml:62` sets
  `Stt__ClientKeyFile` [read]; line format [given]).
- C4 CogiArt.Common Speech has `LocalSttUrl` (default `http://127.0.0.1:5095/`), `ApiKey` (client) and `InstallKey` (admin)
  (`L:Speech/KcSpeechOptions.cs:24,75,143` [read]); the library installs models itself when `InstallKey` is set
  (`L:Speech/Install/SpeechModelInstaller.cs:75` [read]). Under Atrium apps get no `InstallKey` (§8.9).
- C5 Auditus' installer is not finished (unsigned, CI gate only; signing, updater, stores open) (GAPS §5). Atrium's Windows pieces
  inherit that state; signing is a shared later package.
- C6 Auditus' Linux backup already encrypts to a **public** key with the private key only at the owner (`DL:backup.sh:6-8`, age)
  [read]. Atrium keeps that principle for the recovery wrap.

## 6. Approaches

- **A (chosen, owner): installer-driven provisioning.** The app's elevated installer runs the Atrium tool once; the tool creates the
  database, role, Stt client key and registry entry and writes only the app's own credentials into the app's config. Reasons: the
  admin credential is used only in an elevated, short-lived process; no permanent privileged network endpoint; matches what Auditus'
  installers already do; works identically under Inno, a Linux script and a compose one-shot job.
- **B (rejected): a broker service** that apps call at runtime to get databases or keys. Reasons: a long-running privileged endpoint
  reachable by every local process is a new attack surface; the broker needs its own authentication of apps (the hard problem moves,
  it does not go away); one more always-on dependency; and it contradicts the owner rule "Atrium does nothing on its own". Atrium
  has no always-running code of its own besides PostgreSQL and Stt; restore from an app needs no Atrium process (§8.8).
- **C (rejected): a one-time admin file** the owner edits or an app reads to provision itself. Reasons: the app would see the admin
  credential at least once; manual steps for laypersons; no reference counting; no clean uninstall.

## 7. Decisions

Owner decisions (binding, 2026-12-18):

| # | Decision | Marked |
|---|---|---|
| D1 | One rule implemented once; apps only consume it; same concept on Windows, Linux native, Docker; thin platform installers | owner |
| D2 | One PostgreSQL per machine; per app own DB + own role `NOSUPERUSER NOCREATEDB NOCREATEROLE`, owner only of its DB, `REVOKE CONNECT ... FROM PUBLIC` | owner |
| D3 | Approach A; admin credential only in Atrium's admin folder (Windows `ProgramData\Atrium\admin` SYSTEM+Administrators; Linux root only: `/etc/atrium/admin` 0700, files 0600, while `/etc/atrium` itself is 0755 so `atrium.json` (0644) stays readable; Docker secret only in the one-shot provisioning job); separate dev command | owner |
| D4 | Registration with reference counting; uninstall removes only the app's DB/role/client key (data kept by default, asked); Atrium removed with the last app; same for Stt | owner |
| Q2 | Atrium owns the single PG major (19); a new major ships after all apps are tested; no per-app ranges; central upgrade with backup, fallback cluster kept; apps run on current and next major for one release (tests only) | owner |
| Q3 | Atrium bundled in each app setup; newer bundled updates, older never downgrades; visible "Atrium" entry, no UI; removal refused while apps registered; Linux bundled package/script; Docker own compose service | owner |
| Q4 | No automatic migration of existing Auditus; one written manual move; new Auditus setup detects old structure and stops with a hint | owner |
| Q5 | Nightly per-app backup, compressed + encrypted, 14 days, also before PG upgrade and DB-changing app updates; restore per app; target folder configurable; data key wrapped by machine key ring AND owner recovery key shown once | owner |
| DLL | Atrium is not an app, more like a DLL: PG service + Stt service + nightly backup as OS scheduled task + provisioning tool + registry file; no other always-running service, no broker, no UI, no start-menu entry | owner |
| F1 | PG major switch never automatic; fixed list of minimum app versions per new major; switch only when every registered app meets it, else postponed (old major keeps running, notice via registry), never an error | owner 2026-12-18 |
| F2 | No recovery key yet (silent/Store installs): app notice + button that starts a tiny elevated Atrium helper showing the key once; the only visible Atrium window, no start-menu entry | owner 2026-12-18 |
| F3 | The app's key ring certificate + password go into a separate backup section sealed only by machine key + recovery key (not the app key); setup and helper say the recovery key is as sensitive as a master password | owner 2026-12-18 |
| F4 | Several instances of one app per host (company server) = non-goal for the first cut; optional `instance` field reserved | owner 2026-12-18 |
| SSO | Reserve a slot "Atrium sign-in" (own small service, multi-user, own DB); order Atrium → Dictor on lib Auth → Auditus on lib Auth → sign-in | owner |

Builder calls made here (each repeated where it is designed):

| # | PC 2 call | Section |
|---|---|---|
| PC2-1 | Code split: tool, scheduled backup, packaging, pins, CI and backup format in CogiArt.Atrium; app-side runtime client in CogiArt.Common | 8.1 |
| PC2-2 | Concrete ports and search windows | 8.3 |
| PC2-3 | Registration store = registry file `atrium.json`, not an admin database | 8.5 |
| PC2-4 | Nightly backup = OS scheduled task running `atrium backup --all` (no agent service) | 8.8 |
| PC2-5 | Restore from the app button = the app restores its OWN DB with its OWN role, from its own backups, opened with a per-app backup key only it can read (option 1) | 8.8 |
| PC2-6 | Recovery wrap is asymmetric (public half on disk, printed private half); unattended setups defer the key | 8.10 |
| PC2-7 | Major upgrade by per-database dump/restore, not `pg_upgrade` | 8.11 |
| PC2-8 | Linux: own Debian cluster `19/atrium`, apps by peer authentication (no password) | 8.6 |
| PC2-9 | Atrium Stt floor = 1.2.0; version source = registry, `/version` in Stt as a separate change (revised 2026-12-19: floor **1.3.0**, which brings `/version` and `Stt:ApiKeyFile`; plan PC2-22) | 8.9 |
| PC2-10 | Backups run as a non-superuser role `atrium_backup` (member of `pg_read_all_data`) | 8.10 |
| PC2-11 | "Installed apps" entry written by the tool, not a nested setup | 8.12 |
| PC2-12 | Kept data after app uninstall: DB renamed and role disabled, not counted for the reference count | 8.7 |
| PC2-14 | Linux scope = Debian/Ubuntu with `postgresql-common` (the owner's live server is Ubuntu 26.04, `DL:server-setup.sh:4` [read]) | 8.6 |
| PC2-15 | Docker restore runs in a one-shot `atrium-restore` job with the app's own credentials, triggered by a host path unit | 8.8 |
| PC2-13 | Technical names `AtriumPostgres`/`AtriumSpeech`; localised display names set once in the setup language | 8.2a |
| PC2-16 | (2026-12-18) No BouncyCastle and no other dependency in `Atrium.Backup.Format`: the recovery key pair is **ECDH P-256**, wrap 2 = ephemeral ECDH P-256 (`System.Security.Cryptography.ECDiffieHellman`) + HKDF-SHA256 + AES-256-GCM, all from the .NET BCL. Replaces the earlier X25519 plan (the BCL has no X25519 type); the package keeps "no other dependencies" | 8.10 |
| PC2-18 | (2026-12-18, decided) `atrium-keyhelper.exe` started while a recovery key exists (`recoveryKey.state = "confirmed"`) creates nothing, shows that a key exists (fingerprint) and names the admin command `atrium rotate-recovery-key`; a URL never rotates a key | 8.10 |
| PC2-21 | (2026-12-18) Speech model ids are `parakeet-tdt-0.6b-v3-int8` and `ribbon-1-int8` (as CogiArt.Common `Speech/Settings/SpeechModelIds.cs`); the §8.5 sample uses them | 8.5, 8.9 |

## 8. Design

### 8.1 Code placement (PC2-1)

| Lives in | What | Why |
|---|---|---|
| **CogiArt.Atrium** (this repo) | `atrium` CLI tool (provisioning, `backup` run by the scheduled task), backup file format and crypto (writer), Windows pieces (payload build, ARP entry, Inno include file `Atrium.iss.inc` that app setups `#include`), Linux package/script, Docker image + compose fragment, pins (`pins/postgres.json`, `pins/stt-version`, `pins/stt-commit`), JSON schemas (`schema/atrium.registry.v1.json`, `schema/atrium.backup-index.v1.json`, backup header format) with golden sample files, CI matrix | Elevated code with its own release cadence and a small dependency surface; one place for the rule (D1); public repo so customers can audit what runs as SYSTEM/root |
| **CogiArt.Common** `CogiArt.Common.Api/Atrium/` | Runtime client for apps: registry reader (discovery, ports, Stt address, health), own-backups list (the app's backup index), **own-DB restore** (via `Atrium.Backup.Format`, app wrap, maintenance mode, `pg_restore` into its own DB with its own role, §8.8), app-made safety backup, status DTOs; a pinned copy of the two schemas + golden files and a guard test that fails when the copy differs from the pinned Atrium commit | Apps consume one library already; apps must never link provisioning code (it would tempt runtime use of admin paths) |

- The tool does **not** reference CogiArt.Common (no app library in elevated code). The backup format and crypto are implemented once,
  in a small package `Atrium.Backup.Format` (reader + writer, no other dependencies) published from CogiArt.Atrium; the tool uses it
  and CogiArt.Common consumes it as a pinned package. Golden backup vectors (fixed keys, files) live in CogiArt.Atrium and run in the
  CI of both repos. Besides that package the contract is the schema files.
- Reading of D1 ("implemented once in CogiArt.Common"): with the separate repo the rule is implemented once in CogiArt.Atrium and
  consumed through CogiArt.Common. Flagged for the owner (O1).
- Tool: .NET self-contained single file per RID (win-x64, win-arm64, linux-x64, linux-arm64), so it runs before any .NET runtime is
  installed and on Linux servers without one [not verified: size, expected 60-80 MB].

### 8.2 Naming

| Thing | Windows | Linux native | Docker |
|---|---|---|---|
| PostgreSQL | service `AtriumPostgres`, display "Atrium Datenbank" / "Atrium Database" / ... (§8.2a), NetworkService | cluster `19/atrium` (`pg_createcluster --start-conf manual`), own unit `atrium-postgres.service` | service `atrium-postgres` |
| Speech | service `AtriumSpeech`, display "Atrium Sprache" / "Atrium Speech" / ... (§8.2a), virtual account `NT SERVICE\AtriumSpeech` | `atrium-speech.service`, user `atrium-speech` | service `atrium-speech` |
| Nightly backup | scheduled task `\Atrium\Nightly backup` (SYSTEM) | `atrium-backup.timer` + `.service` (root); cron line if no systemd | one-shot service `atrium-backup` (profile `backup`), started by a host timer/cron |
| Provisioning | `atrium.exe` | `/usr/lib/atrium/atrium` (link `/usr/local/sbin/atrium`) | one-shot service `atrium-provision` (profile `provision`) |
| Program files | `C:\Program Files\Atrium\versions\<v>\{tool,pgsql,stt}` | `/usr/lib/atrium` (+ PGDG binaries) | image `atrium` |
| Data | `C:\ProgramData\Atrium\{pgdata\19,stt-models,backups\<app>,logs}` | `/var/lib/postgresql/19/atrium`, `/var/lib/atrium/{stt-models,backups/<app>,logs}` | volumes `atrium-pgdata`, `atrium-stt-models`, `atrium-backups` |
| Registry | `C:\ProgramData\Atrium\atrium.json` | `/etc/atrium/atrium.json` (0644) | volume `atrium-registry` (read-only in apps) |
| Admin folder | `C:\ProgramData\Atrium\admin` (SYSTEM + Administrators only) | `/etc/atrium/admin` (root, 0700, files 0600) | secret `atrium-admin` (provision job only, §8.4) |
| Event log / journal | source `Atrium` | identifiers `atrium-*` | container logs |
| Installed apps | entry "Atrium" (publisher as the apps) | package `atrium` | – |

No name contains "Klacks"; no name collides with `KlacksPostgres`, `KlacksStt`, `CogiArtAuditus*` or `CogiArtDictor*`.

### 8.2a One product, two services, localised display names (owner; PC2-13)

- Owner: one product outwardly (one name "Atrium", one uninstall entry), inside two separate services (database, speech), no
  supervisor process. Technical names stay neutral and never change: `AtriumPostgres`, `AtriumSpeech` (Windows), `atrium-postgres`,
  `atrium-speech` (Linux units, compose services). "Stt" stays only in Klacks.Stt's own settings (`Stt__*`).
- Display names: de "Atrium Datenbank" / "Atrium Sprache", en "Atrium Database" / "Atrium Speech", fr "Atrium Base de données" /
  "Atrium Parole", it "Atrium Banca dati" / "Atrium Voce"; a table `display-names.json` in CogiArt.Atrium, extendable per language.
- Windows: `ensure --language <lcid|tag>` sets `DisplayName` and `Description` in the language of the app setup that **first**
  installed Atrium (Inno passes its active language); fallback en. A later app setup in another language does not rename the
  services (one product, stable names); `ensure --language` on a repair can change it. MUI indirect strings (`@atrium-res.dll,-101`,
  shown in each user's UI language) would need a resource DLL with satellites per language: possible later, not worth it now.
- Linux: `Description=` in the unit in the install language (`LANG` of the installing shell, fallback en). Docker: no display names.
- The uninstall entry is "Atrium" in every language (product name).

### 8.3 Ports (PC2-2)

Taken or planned elsewhere: 5080 (Auditus), 5090 (Dictor API), 5091 (KlacksStt), 5095 (CogiArtAuditusStt, also CogiArt.Common's
default `LocalSttUrl`), 5096 (proposed `CogiArtDictorStt`, GAPS), 5180 [given], 5432 (default PG), 5434 (Klacks dev PG), 5439+
(Klacks PG, width not verified), 5470-5569 (Auditus PG, verified). Chosen:

- `AtriumPostgres`: first port **5580**, search 50 (5580-5629), bound to 127.0.0.1 on Windows; Linux socket plus 127.0.0.1.
- `AtriumSpeech`: first port **5575**, search 5 (5575-5579), 127.0.0.1 only.
- Search like Auditus: a port is usable when nobody listens and it can be bound (Hyper-V/WSL excluded ranges, `D:AuditusInstallCommon.ps1`
  `Test-AuditusPortFree` [read]). The chosen port is written to the registry once and kept on re-install and upgrade; it is never
  re-searched while Atrium exists. If the recorded port is taken by a foreign listener at `ensure`, exit 7 (same code as Auditus) with
  the listener's name, no change made.
- Docker: ports are internal to the compose network; nothing is published to the host.
- Apps never assume a port: they read the registry (§8.5). This also removes the hard-coded 5095 default for Atrium apps.

### 8.4 Admin credential: where it lives, who may read it

| Platform | PG admin | Stt admin key | Machine backup key ring | Readers |
|---|---|---|---|---|
| Windows | superuser `atrium_admin` password, file `admin\pg-superuser` | `admin\stt-admin-key` | `admin\backup-keyring\` (keys DPAPI LocalMachine protected on top of the ACL) | SYSTEM, Administrators (the elevated tool, the nightly task) |
| Linux | none: OS user `postgres` via peer on the socket; root reaches it with `runuser -u postgres` | `/etc/atrium/admin/stt-admin-key` 0600 | `/etc/atrium/admin/backup-keyring/` 0600 | root |
| Docker | secret `atrium-admin` (superuser password, Stt admin key) mounted only into `atrium-provision`; `atrium-postgres` gets only the password file it needs to initialise (`POSTGRES_PASSWORD_FILE`, as `CS:templates/compose.base.yaml:37,41` [read]) and `atrium-speech` the plaintext Stt admin key (§8.9) | as left | secret `atrium-backup` (backup key ring + `atrium_backup` password) mounted into `atrium-backup` and `atrium-provision` | the provision job; the backup job holds the backup key ring but no PG superuser |

- Initial password generation as Auditus: 32 random bytes, `initdb --pwfile` from an ACL'd temporary folder deleted afterwards
  [given: Auditus pattern]. Windows `pg_hba.conf`: `host <db> <role> 127.0.0.1/32 scram-sha-256` per app plus one line for
  `atrium_admin` and `atrium_backup`; no `all` lines.
- Folders are created with explicit ACLs before any secret is written; a reparse point (junction, symlink) anywhere in an Atrium path
  is refused (exit 1), as Auditus refuses links (`D:AuditusInstallCommon.ps1` [given]).

### 8.5 Discovery and registration store (PC2-3)

`atrium.json` is the single registration store **and** the discovery file. Reason for a file over an `atrium` admin database:
`status`, `unregister-app`, `remove` and the major upgrade must work while PostgreSQL is stopped, broken or between clusters; the
file contains no secrets, so app service accounts may read it.

```json
{ "schemaVersion": 1, "atriumVersion": "1.0.0", "installId": "<uuid>",
  "postgres": { "major": 19, "version": "19.0", "port": 5580, "dataDir": "...", "fallbackClusters": [] },
  "stt": { "version": "1.3.0", "port": 5575, "url": "http://127.0.0.1:5575/" },
  "apps": [ { "id": "dictor", "instance": null, "appVersion": "1.4.0", "database": "dictor", "role": "dictor", "serviceName": "CogiArtDictor",
              "serviceAccount": "NT SERVICE\\CogiArtDictor", "sttClient": "dictor", "models": ["parakeet-tdt-0.6b-v3-int8", "ribbon-1-int8"],
              "registeredAt": "...", "atriumMinVersion": "1.0.0" } ],
  "retained": [ { "app": "auditus", "database": "auditus_retained_20261218", "role": "auditus", "since": "..." } ],
  "backup": { "targetDir": "...", "retentionDays": 14, "recoveryKey": { "state": "confirmed", "id": "<fingerprint>",
              "publicKey": "<base64 ECDH P-256 public half>" } } }
```

- Readers: Windows `Users` read (ACL), Linux 0644, Docker read-only volume. Writer: only the tool, under the lock.
- Lock: Windows named mutex `Global\Atrium.Provisioning` **and** lock file `C:\ProgramData\Atrium\atrium.lock` (opened with
  `FileShare.None`); Linux `flock` on `/run/atrium.lock` (mode 0600, in a folder only root can write; the backup and models locks sit beside it); Docker: `flock` on a file in the admin volume (apps mount `atrium-registry` read-only and could hold a lock there). Wait up to 10 minutes,
  then exit 3. Two app installers started at the same time therefore run one after the other.
- Atomic write: `atrium.json.partial` → flush → rename over `atrium.json`; the previous version kept as `atrium.json.bak`. Unknown
  `schemaVersion` higher than the tool knows → refuse to write (exit 5, "newer Atrium installed").
- Apps get their own credentials only at install (§8.6); the registry tells them address, ports, Stt URL, health and backup state.

### 8.6 Provisioning tool

Commands (all idempotent, all non-interactive unless stated, all elevated except `status --public` and `dev-provision`):

| Command | Does |
|---|---|
| `ensure --payload <dir>` | Install or update Atrium from a bundled payload: PG binaries, cluster init (first time), Stt, nightly task, ARP entry. Newer payload updates; equal = repair; older = no change, exit 0 with note "kept newer Atrium <v>" (never downgrade) |
| `register-app --app <id> --service-account <sid/user> --service-name <n> --secrets-out <dir/file> [--models a,b]` | Create role + DB (D2), `REVOKE CONNECT ON DATABASE <db> FROM PUBLIC`, `GRANT CONNECT` to the role, hba line, Stt client key line, model needs, registry entry; write only the app's own credentials to `--secrets-out` |
| `unregister-app --app <id> [--delete-data]` | Remove client key line, model needs, registry entry; DB and role per §8.7; removes Atrium when no app is left (D4) |
| `backup --app <id>|--all [--reason nightly|pre-upgrade|pre-app-update]` | One encrypted dump per app (§8.10) |
| `restore --app <id> --backup <file> [--recovery-key-prompt]` | Restore into that app only (§8.10); interactive prompt for the recovery key on a new machine |
| `drop-fallback --major <n>` | Delete an old cluster kept after a major upgrade, only after owner approval (§8.11) |
| `rotate-recovery-key` | Interactive: new recovery key, re-wrap existing backups (§8.10) |
| `models add|remove --app <id> --model <m>` | Elevated; change an app's model needs, install or delete models (§8.9) |
| `status [--public]` | Health of PG/Stt, last nightly run, apps, backups; `--public` = without admin data, any user |
| `upgrade-postgres --payload <dir>` | Central major upgrade (§8.11) |
| `remove` | Refused (exit 4, lists apps) while apps are registered; else removes Atrium, keeps data unless `--delete-data` |
| `dev-provision --app <id>` | Developer machines only (§8.14) |

Further options: `register-app --database <name>` (default = app id; used for the Auditus copy, §8.15), `--keyring-dir <dir>`
(the app's key ring folder, included in its backups), `--keyring-cert <file>` and `--keyring-cert-password-file <file>` (F3; the
password is always read from a file, never passed as a value, agreed with PC 1 2026-12-19), `--app-version <v>`; `ensure --allow-legacy-auditus` (below).

- Exit codes: 0 ok, 1 error, 2 usage, 3 lock timeout, 4 apps still registered, 5 newer registry/Atrium present, 6 old Auditus
  structure detected, 7 port problem, 8 PostgreSQL or Stt unhealthy, 9 recovery key mismatch, 10 restore verification failed, 11 registered but models not installed (the app stays registered; repeat `register-app` or run `models add`), 12 `status` only: everything healthy but no recovery key yet (the registry says `missing`; run `rotate-recovery-key`).
- Secrets out: Windows key-per-file folder (e.g. `ConnectionStrings__Default`, `Speech__ApiKey`, `Speech__LocalSttUrl`), ACL: SYSTEM,
  Administrators, the app's service SID read; values UTF-8 without BOM or trailing newline; `ConnectionStrings__Default` is written
  only when a new password was set, the speech values only from P3 on, files Atrium did not write are kept; an existing folder is
  refused unless only SYSTEM and Administrators can write it (inherited entries included: a folder created under `C:\ProgramData`
  inherits `Users` create rights, so the app installer lets `register-app` create the folder or creates it with a protected ACL); the
  target is recorded as `credentialsDir` in the registry and may not overlap another app's; Linux: env file 0640 `root:<app group>`, with a password-less connection string over
  the socket (PC2-8: peer authentication mapped by `pg_ident.conf` from the app's OS user to its role, as Auditus'
  `DL:server-setup.sh:12` [read]); Docker: files written into the app's secrets volume by the provision job.
- Logs: `ProgramData\Atrium\logs\atrium-<date>.log` / journal; values matching a secret are never written; connection strings are
  logged with the password removed.
- Cluster ownership marker: `<dataDir>\atrium-cluster.json` with `installId`. The tool refuses to touch any cluster without its
  marker, which protects Klacks' and old Auditus' clusters.

### 8.7 Uninstall and the reference count (PC2-12)

- The reference count is the number of entries in `apps`. `retained` entries do not count.
- App uninstall asks (Inno page / Linux prompt / compose flag) "delete data?" default **No**:
  - No → DB renamed to `<db>_retained_<yyyymmdd>`, role set `NOLOGIN`, Stt client key line removed, entry moved to `retained`.
    Its nightly backup stops; the last backups stay until the retention ends. Re-installing the app offers to re-attach the newest
    retained DB (rename back, `LOGIN`, new password).
  - Yes → final backup (`--reason pre-delete`), then `DROP DATABASE` and `DROP ROLE`.
- Last app gone → Atrium removes services, program files, the ARP entry and the nightly task; **keeps** `pgdata`, `backups`,
  `stt-models`, the admin folder and `atrium.json` (marked `removed`) unless the user chose to delete data. A later `ensure` finds the
  marker and re-uses the cluster.
- Direct removal from "Installed apps" while apps are registered: refused with the list of apps (exit 4, message box on Windows).
- Order and scope (as built, Task 2.5): keep data ends access (NOLOGIN, pg_hba line, sessions) and records the `retained` entry before
  the rename, so a crash leaves a re-attachable state; the retained date is UTC. `unregister-app --delete-data` deletes only that
  app's DBs (live and retained) and role; the app key and backups stay until the retention ends. Deleting all data of the machine is
  only `remove --delete-data`, refused while any retained DB remains or when the cluster marker names another installation.
- App uninstallers call `atrium.exe unregister-app --app <id> [--delete-data]` from the installed version folder (the ARP entry's
  `InstallLocation`\tool\atrium.exe), elevated; Atrium removes itself when the last app is gone.

### 8.8 Nightly task and restore from the app (PC2-4, PC2-5)

- Nightly backup (PC2-4): an OS scheduled task runs `atrium backup --all` and exits: Windows Task Scheduler task `\Atrium\Nightly
  backup` as SYSTEM ("run whether user is logged on", "run as soon as possible after a missed start"); Linux `atrium-backup.timer`
  (`Persistent=true`) or a cron line; Docker a one-shot service `atrium-backup` started by a host systemd timer or cron that the
  bundled Linux script installs. `status` and the app warn when the last successful run is older than 26 hours. No Atrium process
  runs between two nights.
- Restore from the app button, options weighed:
  1. **The app restores its own DB with its own role** (chosen). The app owns its DB and every object in it, so it needs no superuser.
  2. Elevated tool launched from the app (UAC / sudo). Not the common path: the API runs as a service, which cannot raise a UAC
     prompt itself. Dictor's Tauri shell runs in the user session and could start an elevated helper, but Auditus (browser UI), any
     server and any container cannot, and one path for all apps is worth more. Option 2 stays for tool-only cases (below).
  3. Request file processed by the next scheduled run as SYSTEM. Rejected: up to 24 hours delay, or a frequent SYSTEM task that reads
     app-written input, which is the broker of approach B in disguise.
- Option 1 in detail (library code in CogiArt.Common `Atrium/`, Atrium only prepares the keys and ACLs):
  - At `register-app` the tool creates a random 256-bit **per-app backup key** and writes it only to the app's secrets
    (`Atrium__BackupKey`, standard Base64 of the 32 bytes, readable only by the app's service account). Every backup of that app carries a third wrap of its data key
    under this app key (§8.10). The tool also keeps the app key in `admin\app-keys\<app>.key` (DPAPI LocalMachine on Windows, 0600
    on Linux, inside the `atrium-admin` secret volume on Docker), because the app's secrets go with an uninstall: a re-attach of a
    retained DB (§8.7) writes the same key back, so old backups open again.
  - Folder ACLs: `backups\<app>\` SYSTEM/Administrators full, the app's service account read; `backups\<app>\app-made\` the app's
    service account modify. Linux the same with owner root, group `<app>` 0750/0770. Docker: the app container mounts only its own
    subfolder of `atrium-backups`. Another app's backups are unreadable twice: by ACL and by key.
  - Flow: maintenance mode (API refuses requests, connection pool cleared) → app-made safety backup with `pg_dump` as its own role,
    wrapped with the app key and the recovery public key (no machine wrap: the app has no access to the machine key ring) → decrypt
    the chosen backup with the app key, check the plaintext SHA-256 → `pg_restore -f -` to SQL, prefixed with `DROP OWNED BY <role>`,
    run by `psql --single-transaction` as its own role; the script ends with a check block that compares the row counts with the
    counts in the backup header and raises an error on a mismatch, so the whole transaction rolls back (all or nothing; a failure
    leaves the DB as before) → run the app's migrations if the backup is older → leave maintenance mode.
  - The client tools `pg_dump`, `pg_restore`, `psql` come from Atrium's program folder (path in the registry, read and execute for
    Users), always of the server's major, because `upgrade-postgres` replaces them with the cluster. Docker (PC2-15): copying PG binaries
    into foreign app images breaks (libc, libpq, ICU differ). Instead the app writes `restore-request.json` into its own request
    volume; a host systemd path unit (`atrium-restore@<app>.path`, installed with the compose bundle; passive, no running process)
    starts `docker compose run --rm atrium-restore --app <app>`. That job uses the Atrium image (tools of the server's major), mounts
    only that app's secrets (own role credential, app key), its backup subfolder and request volume, and runs the same flow; no admin
    credential. On a host without systemd the app shows the command for the operator.
  - Recovery wrap of app-made safety backups: the app reads the recovery **public** key from the registry
    (`backup.recoveryKey.publicKey`); when it is missing the safety backup carries the app wrap only (and is marked so). The nightly
    task prunes `app-made\` with the same 14-day retention.
  - Why this is least privilege: the app key opens only backups of data the app already owns; it adds history, not reach.
- Restore of a removed or retained app, and restore on a new machine with the recovery key, stay with the elevated tool
  (`atrium restore`), option 2 by hand.

### 8.9 Speech (AtriumSpeech) (PC2-9)

- One `AtriumSpeech`; admin key in the admin folder. Klacks.Stt compares `Stt__ApiKey` as **plaintext** (`SttOptions.cs:9,25`,
  Klacks.Stt `main`, read with `gh api` [read]); Stt needs the plain key, a hash is not possible without a Stt change. Windows: the
  key is never put into the service's registry environment (readable beyond admins [not verified]); if Klacks.Stt cannot read it
  from a file, a small Stt package adds `Stt__ApiKeyFile` (S; done in v1.3.0). Docker: secret `atrium-speech-admin` readable only by `atrium-speech`
  and `atrium-provision`. Clients: one client key line `"<app> <sha256>"` per app in the client key file (0400,
  atomic render); the plain client key goes only to the app's secrets.
- Floor **1.3.0** (per-request model choice from 1.2.0; `Stt__ApiKeyFile` and `GET /version` from 1.3.0, tag `v1.3.0` = `ac5a352`, 2026-12-19); Klacks keeps 1.1.1 in its own `KlacksStt`. Never downgrade.
- Models directory shared (`stt-models`); only the elevated tool installs models (admin key), at `register-app --models` or
  `atrium models add`. Model needs per app in the registry;
  a model is removed only when no app needs it. Apps get **no** `InstallKey`; in Atrium mode the CogiArt.Common Speech area offers
  only installed models (library change, W11). Owner (O9): every setup installs **both** models, Parakeet and Ribbon. Model size: the brief says ~488 MB for the Parakeet archive,
  GAPS says 466 MB; not measured here. Stt 1.2.0 re-downloads the older Parakeet archive [given]: the tool must check the archive
  version before deleting anything.
- Version: the registry records the installed Stt version (the tool writes it after install). A `GET /version` in Klacks.Stt is a
  separate Stt change (S) for verification; Docker uses the pinned image tag.
- `Stt__IdleUnloadSeconds=300` as Auditus (`D:Install-Auditus.ps1:61` [read]).

### 8.10 Backups and encryption (PC2-6, PC2-10)

- Identity: role `atrium_backup` `NOSUPERUSER NOCREATEDB NOCREATEROLE BYPASSRLS`, member of `pg_read_all_data`, `CONNECT` granted
  per app DB. `pg_read_all_data` "does not bypass row-level security"; `pg_dump` sets `row_security=off` and fails on an RLS table
  without `BYPASSRLS`. "Only superuser roles or roles with BYPASSRLS can specify BYPASSRLS" (PostgreSQL docs, current, CREATE ROLE
  and Predefined Roles [read]): the tool sets it once at `ensure` as superuser. Large objects: the current docs list them under
  `pg_read_all_data`; the CI checks this on PG 19 with an app DB holding a large object, and the backup compares the number of large
  objects in the dump with `pg_largeobject_metadata` and fails loudly on a difference. So no backup ever needs the superuser, and the Docker backup job runs without it. Its password (Windows, Docker) lives in
  the admin folder / the `atrium-backup` secret; Linux maps root to `atrium_backup` by peer authentication.
- File: `backups\<app>\<app>-<yyyyMMdd-HHmmss>-<reason>.atrbak` = header + `pg_dump -Fc` stream encrypted with a random 256-bit
  data key (AES-256-GCM in 1 MiB chunks, chunk counter in the nonce, final-chunk flag). Header (4-byte length + JSON, any size) holds:
  format version, app, PG version, dump tool version, SHA-256 of the plaintext, **wrap 1** = data key under the machine key ring
  (key id), **wrap 2** = data key encrypted to the recovery **public** key (ECDH P-256 + HKDF-SHA256 + AES-256-GCM from the .NET BCL, key fingerprint; PC2-16), **wrap 3**
  = data key under the per-app backup key (§8.8). Row counts per table go into a separate encrypted section (same data key), so
  their number never limits the header. Same snapshot: the job opens a `REPEATABLE READ` transaction, calls `pg_export_snapshot()`,
  counts rows in that transaction, runs `pg_dump --snapshot=<id>` while it stays open; counts and dump therefore match even under
  concurrent writes. The app's
  key ring folder (if the app registers one, `--keyring-dir`) is added as a second encrypted section, because a DB without its key
  ring is useless (Auditus rule, `DL:backup.sh:9-11` [read]).
- F3 (owner 2026-12-18): the app's key ring **certificate and its password** (files named at `register-app --keyring-cert <file>
  --keyring-cert-password-file <file>`, read by the elevated nightly task) go into a further **separate** section with its own data key,
  sealed **only** by wrap 1 (machine key) and wrap 2 (recovery key), never by the app key: an app (or a thief of its secrets) can
  open its DB history but not the certificate. A restore on a new machine with the recovery key brings DB, key ring folder and
  certificate back; the app-side restore (§8.8) never needs that section (the certificate is still in place). The setup page and the
  helper (F2) say: "The recovery key is as sensitive as a master password." Docker: the backup job mounts the certificate files of
  each app read-only.
- Written as `.partial`, renamed when complete; an index `backups\<app>\index.json` lists files, sizes, reasons, verify state
  (readable by the app). Retention 14 days for `nightly`; `pre-*` backups are kept 14 days after the next successful nightly.
- Schedule: nightly at 02:30 local time ± 20 min random; also before PG upgrade, before `--delete-data`, before a restore, and when
  an app installer passes `--reason pre-app-update` (apps whose update changes the DB call `atrium backup --app <id>` first).
- Target: `backup.targetDir` (default `ProgramData\Atrium\backups` / `/var/lib/atrium/backups`); customers copy it elsewhere.
- **Recovery key**: an ECDH P-256 key pair (PC2-16); the private half is shown once as 24 groups of base32 (with a checksum group), never stored.
  On disk only the public half and its fingerprint. Interactive setups (Inno wizard page, Linux interactive) show it and require
  typing the last group back. **Unattended setups (silent Inno, store flavour, non-interactive Linux, compose) do not create it**:
  backups are then wrapped by the machine key ring only, the registry says `recoveryKey.state = "missing"`, apps show a warning, and
  `atrium rotate-recovery-key` (interactive) creates it and re-wraps.
- F2 (owner 2026-12-18): while the state is `missing`, each app shows "No recovery key yet" with a button. Windows: the button starts
  `atrium-keyhelper.exe` (manifest `requireAdministrator`, so UAC asks). Dictor's Tauri shell starts it directly; browser UIs
  (Auditus) use the URL scheme `atrium-keyhelper:` that `ensure` registers (no arguments accepted; the browser asks before opening
  it, then UAC asks). The helper creates the key pair, re-wraps existing backups, shows the private half once (print / write down,
  typing back the last group) and does nothing else; no start-menu entry; the only visible Atrium window. Linux/server: the app shows
  the documented root command `sudo atrium rotate-recovery-key`. Docker: the app shows `docker compose run --rm atrium-provision
  rotate-recovery-key`.
- Conditions for the `atrium-keyhelper:` URL scheme (owner, accepted 2026-12-18), binding for `atrium-keyhelper.exe` however it
  is started:
  1. The URL carries **no parameter that changes behaviour**: no key, no path, no command. Everything after the scheme name
     (path, query, fragment, extra command-line arguments) is ignored; a launch with any URL behaves exactly like the bare
     `atrium-keyhelper:`.
  2. The helper only ever **shows or creates** the recovery key, and only **after UAC** (elevated process; without elevation it
     shows and creates nothing and exits).
  3. The helper **never writes the key by itself** to the clipboard, a file or a log.
  4. A **second instance** while one is open does nothing except bring the first window to the front, so a web page that
     triggers the URL repeatedly cannot create a second key.
  - PC 2 calls on top of the four owner conditions (builder level, not owner decisions): single instance via named mutex
    `Global\Atrium.KeyHelper`; a non-elevated start exits without showing anything; a print dialog that the user opens
    themselves counts as the user's own action, not as the helper writing the key; logs record only "recovery key created" with
    the fingerprint; started while the key state is `confirmed`, the helper creates nothing and names the admin command
    `atrium rotate-recovery-key` (PC2-18, decided 2026-12-18).
- Rotation / re-issue: new pair; for each backup whose wrap 1 the machine key ring can open, write wrap 2 for the new public key
  (rewrite of the file via `.partial` + rename; the encrypted body is unchanged). Limits: (a) copies already on a NAS or disk keep the
  old wrap and still need the **old** key; (b) backups whose machine key is gone (restored from another machine, machine key ring
  lost) cannot be re-wrapped; (c) a lost recovery key plus a lost machine = data lost. The tool lists all three cases after rotation. (d) wrap 1 is bound to
  the Windows installation (DPAPI LocalMachine) or the admin folder: a Windows reinstall or a lost `/etc/atrium/admin` loses it, and
  the app keys with it; then the recovery key is the only way to open the backups.
- Tool restore (elevated: new machine, retained or removed app; the app button uses §8.8): same machine → wrap 1; new machine → `atrium restore --recovery-key-prompt` with wrap 2. Into the app's DB: a fresh DB
  `<db>_restore` (admin), `pg_restore --no-owner --role=<approle>`, verify (checksum of the dump, table row counts reported, the app's
  migration history table present), then swap by rename, old DB kept as `<db>_prerestore_<ts>` until the next nightly succeeds.

### 8.11 Atrium updates and the PostgreSQL major upgrade (PC2-7)

- Minor updates (PG 19.x, Stt, tool, nightly task): `ensure` with a newer payload; services restarted one after another; no downgrade.
- A new major ships only after all apps pass their tests on it (Q2). Each app's CI runs against the current and the next major
  for one release; there is no runtime check.
- `upgrade-postgres`: (1) backup of every app DB (`pre-upgrade`); (2) roles exported with `pg_dumpall --roles-only` (keeps the SCRAM
  verifiers, so app credentials stay valid); (3) new cluster `pgdata\20` on a temporary port; (4) per app: dump → restore; (5) verify
  per app (row counts equal per table, migration table equal); (6) stop old, move new to the recorded port, start, health; (7) old
  cluster stopped, service disabled, recorded in `fallbackClusters`, deleted only by `atrium drop-fallback` after owner approval.
  Any failure before (6) → new cluster deleted, old untouched.
- F1 (owner 2026-12-18): the switch is **never automatic** and never an error. Each Atrium release that ships a new major carries a
  fixed list `pins/major-<n>-min-apps.json` (minimum app version per app id). The tool records every app's version at
  `register-app` and app update (`--app-version`). `upgrade-postgres` (run by an app setup's `ensure` when the payload brings a new
  major) runs only when every registered app meets its minimum; otherwise it is **postponed**: the old major keeps running, the
  registry gets `postgres.pendingMajor` with the apps still below, the apps show a notice, and the next app update that satisfies
  the list re-tries. Retained DBs (§8.7) are carried along, not checked.
- Why dump/restore over `pg_upgrade`: same code path as the nightly backup (tested every night), works across the EDB x64 and the
  own-built arm64 engine and across distributions, no need for both binary sets with identical extension builds, isolation per app.
  Cost: downtime ~ dump + restore time; acceptable for single-user DB sizes [not verified: sizes]. `pg_upgrade --link` remains an
  option later for large DBs.

### 8.11a Release versions and the app pin (2026-12-19, plan Task 2.7)

- The Atrium version comes from a tag `vX.Y.Z` on CogiArt.Atrium, set by CI; tags only go up. Untagged builds are `channel: dev`.
- `ensure`: newer payload updates; older payload keeps the newer Atrium (exit 0, never a downgrade); same version repairs. A
  `release` payload replaces an installed copy of the same version only when that copy fails its own `payload.json` (damaged); an
  intact copy with different files is refused (exit 1), so two builds never share a version on a customer machine. `dev` payloads
  replace it, which keeps CI and trial installs working.
- Apps pin a minimum Atrium version: their installer bundles a payload at least that new and passes
  `register-app --atrium-min-version X.Y.Z` (stored as `atriumMinVersion`); an older installed Atrium → exit 13 (11 is taken by "models not installed"), nothing changed.

### 8.12 Per-platform thin installers (PC2-11)

- **Windows (Inno, x64 + arm64):** the app setup bundles `atrium-payload-<rid>` and runs `atrium ensure`, then `register-app`; on
  uninstall `unregister-app`. The Atrium ARP entry (`HKLM\...\Uninstall\Atrium`, `NoModify`, `NoRepair`, uninstall string
  `atrium.exe remove`) is written by the tool, not by a nested setup: one installer technology, no second wizard, the tool already
  owns versioning. No start menu entry, no icon; the recovery-key helper (F2) is the only window Atrium ever shows.
- **Linux:** the app's package or script calls the bundled `atrium-<version>-<arch>.tar.gz` installer script (`install.sh` →
  `atrium ensure`). A `.deb` is a later option (O6).
- **Docker:** CogiArt.Atrium publishes a compose fragment (`atrium-postgres`, `atrium-speech`, one-shot `atrium-backup`, one-shot
  `atrium-provision`);
  app composes `include:` it. The app's compose has an init job that runs `atrium-provision register-app` once before the app starts
  (`depends_on: condition: service_completed_successfully`). Auditus' company-server compose (one PG + one Stt for several instances,
  role per instance) is the proven blueprint (`CS:templates/` [read]).

### 8.13 Coexistence, old Auditus and the sign-in slot

- Klacks: different names, ports, folders; the tool never acts on a cluster without its marker (§8.6).
- Old Auditus (`CogiArtAuditusPostgres`, `CogiArtAuditusStt`, `ProgramData\CogiArtAuditus`; Linux `/etc/auditus`): only the **new
  Auditus** setup checks for it (services or folder present) and stops with exit 6 and a link to the move guide; `atrium ensure
  --app-hint auditus` runs the same detector and returns 6, so the check is implemented once in the tool. Dictor/Ratio setups install side by side
  (ports do not overlap). The move guide installs Atrium **beside** the old Auditus with
  `atrium ensure --payload <dir> --allow-legacy-auditus`: the flag suppresses the exit 6 of the detector for this run (Dictor and
  Ratio setups never pass `--app-hint auditus`, so they never need it).
- Sign-in slot: registry key `signIn` reserved (absent today), database name `atrium_signin` and role `atrium_signin` reserved, port
  5574 reserved. No design. Risk noted in §11 R9.

### 8.14 Dev command

`atrium dev-provision --app <id> --target "Host=localhost;Port=5434"` with the admin password from env `ATRIUM_DEV_PG_ADMIN` (never
an argument). Creates DB + role like `register-app`, writes the app's development user secrets, never touches `atrium.json`, the
admin folder or a cluster with an Atrium marker (refuses, exit 1). Never shipped in production payloads' default path.

### 8.15 Manual move of existing Auditus (outline of the guide)

The owner's live server is **native** (owner 2026-12-18): Ubuntu, `server-setup.sh`, PGDG cluster `19/main` with DB and role
`auditus` by peer authentication and no TCP port, units `auditus-api`, `auditus-stt`, `auditus-backup.timer`, Caddy in front over
the unix socket `/run/auditus/api.sock`, speech key in `/etc/auditus/stt.env`, age backups to the public key in
`/etc/auditus/backup-recipient.txt`, private identity once written to `/root/auditus-backup-identity.txt` (`DL:server-setup.sh`,
`DL:Caddyfile`, `DL:systemd/` [read]). Steps:

1. Inventory: Auditus version, DB size, key ring `/var/lib/auditus/keyring` and its certificate (password manager), models in
   `/var/lib/auditus-stt`, free disk (≥ 3× DB size). Confirm the age identity is in the password manager **before** anything else.
2. Rehearsal: `auditus-backup pre-deploy` (age dump + key ring), copied off the server; test-decrypt it with the age identity.
3. Install Atrium beside it: `atrium ensure --allow-legacy-auditus` creates cluster `19/atrium` (port 5580, own socket dir) and
   `atrium-speech`; `19/main` and `auditus-stt` keep running. `register-app --app auditus --database auditus_copy` (peer map for a
   temporary OS user, no public route).
4. Restore the rehearsal dump into `auditus_copy`; verify: row count per table old vs. copy, migration history equal; start a second
   API instance on its own socket against the copy (health, login, one note read). Caddy is not touched.
5. Switchover window: stop `auditus-api`; final `auditus-backup pre-deploy`; `register-app --app auditus` (real DB), restore, verify
   as in 4; change only `/etc/auditus/auditus.env` (connection string to the Atrium socket/port, `Speech__LocalSttUrl`,
   `Speech__ApiKey` = new client key; a copy of the old file kept as `auditus.env.pre-atrium`); start `auditus-api`; smoke test.
   Caddy, the socket path, the key ring and its certificate stay as they are.
6. `postgresql@19-main`, `auditus-stt`, `auditus-backup.timer` **stopped and disabled, not deleted**. The old age backups and the
   age identity stay valid for restoring the pre-Atrium state; Atrium's own backups start that night.
7. Rollback: stop `auditus-api`, put back `auditus.env.pre-atrium`, enable and start `postgresql@19-main`, `auditus-stt`,
   `auditus-backup.timer`, start `auditus-api`. Data written after the switchover is lost unless exported (said before step 5).
8. Only after owner approval (earliest after 14 days of green Atrium backups): drop `auditus_copy`, remove cluster `19/main`,
   `auditus-stt` and the old timer. The age identity is kept as long as old age backups exist anywhere.

Windows test machines follow the same steps with `CogiArtAuditusPostgres`/`CogiArtAuditusStt` and `ProgramData\CogiArtAuditus`. The
company-server compose variant is not covered (no live installation of it).

### 8.16 Security model

| Threat | Mitigation |
|---|---|
| App reads another app's DB | own role, `REVOKE CONNECT FROM PUBLIC`, hba per DB+role, no shared schema; CI test proves refusal |
| Local user reads admin folder | ACL SYSTEM/Administrators (root 0700); DPAPI LocalMachine on the backup keys; reparse points refused |
| App reads another app's backups | per-app folder ACL and per-app backup key (wrap 3); the app key opens only its own backups |
| Backup theft (disk, NAS) | AES-256-GCM per backup; data key only under the machine key ring, the recovery public key or the app key (wrap 3). Thief with the backup folder **and** that app's secrets opens that app's history: same reach as stealing the app's DB credential, protected by the same ACL |
| Recovery key loss | machine wrap still works on the same machine; rotate to a new key at once; losing both = loss (stated in setup) |
| Stolen client key (Stt) | loopback only; client key cannot install models; remove the line via `unregister-app` / re-register |
| Squatter on Atrium ports | recorded port + owner check by service PID (Auditus pattern); exit 7 on mismatch |
| A web page triggers `atrium-keyhelper:` (repeatedly, with crafted parameters) | URL parameters ignored, browser prompt + UAC before anything, no key in clipboard/file/log, single instance (§8.10, owner 2026-12-18) |
| Stolen session with the later sign-in | out of scope now; R9 |

### 8.17 RAM and disk

PG idle ~30-50 MB plus per-connection memory [not verified]; Stt ~1.45 GiB with a loaded model, unloaded after 5 min idle (GAPS);
no further resident process (the nightly task runs for minutes per night). Disk: PG binaries ~250 MB [not verified], one Parakeet archive 466-488 MB (see §8.9), backups
14 × compressed DB size per app.

## 9. Left to the builder

Chunk size and AEAD library; the exact base32 alphabet of the recovery key; the Inno wizard page design; the Linux package format;
retry of the nightly task; log retention; the exact verification queries; how `status --public` and the backup list are shown in
each app; the maintenance-mode UI during a restore.

## 10. Tests (CI in CogiArt.Atrium)

- Matrix: Windows x64, Windows arm64 (`windows-11-arm`), Linux x64 (Ubuntu), Docker (compose).
- Cases: install app A, then app B → one cluster, two roles, A cannot connect to B's DB nor read B's backups (ACL and key);
  app-side restore of A from the button path, incl. a corrupt dump (DB unchanged afterwards); uninstall A (keep data) → retained,
  refcount 1; uninstall B → Atrium removed, data kept, ARP entry gone; reinstall A → re-attach retained DB; `remove` with apps → exit 4.
- Concurrency: two `register-app` started together → both succeed, registry valid.
- Downgrade: older payload → no change, exit 0 with note.
- Backup/restore: nightly run, restore same machine; **new machine**: fresh runner, copy only the `.atrbak`, restore with the recovery
  key; rotation then restore with the new key; old key still opens an un-rotated copy.
- Major upgrade rehearsal: 19 → next major (or 19 → 19 test cluster until a next major exists), fault injection in step 5 → old
  cluster unchanged and serving.
- Backup correctness: an app DB with an RLS table and a large object; backup under concurrent writes → restore verify passes.
- Re-attach: uninstall with data kept, reinstall, restore an old backup through the app (app key from the admin folder).
- Docker restore job via the path unit, without the admin secret mounted.
- Klacks coexistence leg: a fake `KlacksPostgres`/`KlacksStt` on 5439/5091 untouched afterwards.
- Old Auditus leg: services named `CogiArtAuditus*` present → Atrium installs beside; an Auditus-like test setup exits 6.
- Keyhelper URL scheme (owner conditions 2026-12-18): a launch with `atrium-keyhelper:?key=x&path=C:\x&cmd=rotate` (and with extra
  command-line arguments) behaves exactly like the bare URL; a non-elevated start shows and creates nothing; after creating a key the
  clipboard is unchanged, no new file outside the registry/backups exists and the log holds no key material (only the fingerprint);
  a second launch while the first window is open creates no second key and only focuses the first window.

## 11. Risks

- R1 Shared PG = shared failure: a broken cluster stops all apps. Mitigation: health in `status`, backups per app.
- R2 Uninstall/upgrade of one app can affect the others (the fragile part named in GAPS §3). Mitigation: refcount tests, no downgrade.
- R3 Recovery key never created on unattended installs (O3).
- R4 Dump/restore downtime for large DBs.
- R5 arm64 PG engine comes from a Klacks.Api release; Atrium depends on it until it builds its own (O7).
- R6 Signing of `atrium.exe`: unsigned elevated binaries trigger SmartScreen; shared signing package open (C5).
- R7 Stt 1.2.0 floor and the archive re-download (§8.9).
- R8 App-side restore (`DROP OWNED` + restore as the app role) is destructive library code; needs tests with a broken dump and a
  security review. A compromised app can destroy its own DB (it can today, too) and read its own backup history.
- R9 Later sign-in: one stolen session opens all apps.

## 12. Ordered work packages

| # | Package | Repo | Depends | Size |
|---|---|---|---|---|
| W1 | Schemas + golden files, registry library inside the tool (lock, atomic write, reparse refusal) | Atrium | – | M |
| W2 | `ensure` on Windows: payload, cluster, marker, ports, ARP entry, never downgrade | Atrium | W1 | L |
| W3 | `register-app`/`unregister-app`/`remove`, retained DBs, secrets out, app key escrow in `admin\app-keys` + write-back on re-attach | Atrium | W2 | M |
| W4 | AtriumSpeech: keys, model registry, version record | Atrium | W2 | M |
| W5 | Backup format + crypto (3 wraps, length-prefixed header, counts section) + `atrium_backup` (BYPASSRLS) + snapshot-consistent counts + nightly task per OS | Atrium | W3 | L |
| W6 | Restore (same machine, new machine), rotation | Atrium | W5 | M |
| W7 | App-side restore in CogiArt.Common (app key, maintenance, `DROP OWNED` + restore, safety backup) + security review | Common | W5, W11 | M |
| W8 | Linux native (cluster `19/atrium`, peer auth, units) | Atrium | W3-W7 | M |
| W9 | Docker image + compose fragment + provision job + `atrium-restore` job and host path unit | Atrium | W3-W7 | M |
| W10 | CI matrix (§10) | Atrium | W2-W9 | M |
| W11 | CogiArt.Common `Atrium/` runtime client + Speech in Atrium mode (no `InstallKey`, model-need) + schema guard | Common | W1 | M |
| W12 | `upgrade-postgres` + rehearsal | Atrium | W5 | L |
| W13 | Auditus move guide + old-structure check in Auditus' setup | Atrium docs, Auditus | W3, W6 | M |
| W14 | App adoption: Dictor, then Auditus, then Ratio (installer calls, secrets, backups button) | apps | W10, W11 | M each |
| W15 | Signing of Atrium binaries (with the apps' signing package) | Atrium | Auditus P6 | M |
| – | Sign-in service: not before W14 for Dictor and Auditus on lib Auth | – | – | – |

GAPS supersession: GAPS §3 (own `CogiArtDictorPostgres`, own `CogiArtDictorStt`, later `KlacksSpeech`), §4 (Auditus changes for a
shared Stt), §6 Q2 and the Stt part of W6, and W12 are replaced by Atrium. GAPS §1 ("no shared module now") stays valid for app
scripts, but Postgres/Stt/backup no longer belong to the app scripts. The brief's reference "(7)/(8)" matches no numbering in GAPS.

## 13. Open points

None. Answered by the owner on 2026-12-18 (binding):

- O1 confirmed: the rule lives in CogiArt.Atrium, apps consume it through CogiArt.Common.
- O2 accepted: an app may read its own backup history. O3 accepted, plus the app notice and helper of F2.
- O4 the live Auditus server is native (§8.15). O5 no app needs an extension; `register-app` creates none.
- O6 Linux: script first, `.deb` later. O7 keep using the arm64 PG engine from the Klacks.Api release.
- O8 ports as proposed (§8.3); the Klacks scan width is still unverified, the port search covers a collision.
- O9 every setup installs both speech models, Parakeet and Ribbon.
- F1-F4 designed in §3, §7, §8.10, §8.11 (marked "owner 2026-12-18").
