# Atrium Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build Atrium, the shared PostgreSQL + Klacks.Stt + nightly-backup base for Auditus, Dictor, Ratio and Ianus, as the `atrium`
provisioning tool, the `Atrium.Backup.Format` package and thin per-platform installers, exactly as the FINAL spec describes.

**Architecture:** One .NET 10 solution in CogiArt.Atrium: a self-contained single-file CLI `atrium` (elevated provisioning, backup,
restore, upgrade), a dependency-light library `Atrium.Backup.Format` (backup file reader/writer + crypto, consumed by the tool and
by CogiArt.Common), a tiny elevated Windows helper `atrium-keyhelper.exe`, platform scripts (Inno include, Linux `install.sh`,
compose fragment) and pinned payloads. Apps never link the tool; they consume the registry file and the format package through
CogiArt.Common (`CogiArt.Common.Api/Atrium/`).

**Tech Stack:** .NET 10 (SDK 10.0.404 on PC 2), C# latest, `System.CommandLine` 2.x, NUnit 4 + Shouldly + NSubstitute (same as
CogiArt.Common), `Npgsql` (tool only), crypto only from the .NET BCL (ECDH P-256, HKDF, AES-GCM; PC2-16), PostgreSQL 19 (EDB win-x64 zip,
Klacks.Api arm64 engine release, PGDG on Linux), Klacks.Stt ≥ 1.2.0, Inno Setup 6 (apps' setups), systemd, Docker compose.

**Spec:** `docs/specs/2026-12-18-atrium-design.md` (FINAL, owner-approved 2026-12-18; base `0976ad9` + keyhelper URL conditions
added in the same commit as this plan). Executors read both. Section references below (§x.y) point into the spec.

**Depth of this plan (deliberate):** P0-P2 carry exact files, signatures and test assertions. P3-P10 carry files, test names,
done-criteria and decisions, but no signatures beyond those the earlier phases fix; each of those phases starts with a short
"refine" step in which the implementer writes the missing signatures into this file (commit `docs(plan): refine Px`) before the
first red test. Writing all of it now would make the plan longer than the code and would freeze guesses about PG/Stt behaviour that
P1-P2 will measure.

## Global Constraints

Every task implicitly includes these. Values are copied from the spec.

- Every `.cs` file starts with `// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only`, a blank line, then an
  English `/// <summary>` (what the file does) + `<param>` for key parameters. No UTF-8 BOM. Exempt from the summary: enum files,
  signature-only interfaces, test files, property-only records.
- One top-level type per file, file name = type name (`Name{T}.cs` for generics). No code comments. No magic strings or numbers
  (constants in `src/Atrium.Tool/Constants/`, `src/Atrium.Backup.Format/Constants/`); 0, 1, -1 allowed.
- All texts, messages, logs, docs in English except localised service display names (§8.2a).
- Names never contain "Klacks". Technical names never change: `AtriumPostgres`, `AtriumSpeech`, `atrium-postgres`, `atrium-speech`,
  task `\Atrium\Nightly backup`, units `atrium-backup.timer`/`.service`, `atrium-restore@<app>.path`.
- Ports: `AtriumPostgres` first **5580**, search **50** (5580-5629), 127.0.0.1 only on Windows; `AtriumSpeech` first **5575**,
  search **5** (5575-5579), 127.0.0.1 only; reserved sign-in port **5574**; port recorded once, never re-searched.
- Exit codes: 0 ok, 1 error, 2 usage, 3 lock timeout, 4 apps still registered, 5 newer registry/Atrium present, 6 old Auditus
  structure detected, 7 port problem, 8 PostgreSQL or Stt unhealthy, 9 recovery key mismatch, 10 restore verification failed.
- Lock: mutex `Global\Atrium.Provisioning` + `C:\ProgramData\Atrium\atrium.lock` (`FileShare.None`); Linux `flock`
  `/run/atrium.lock`; wait **10 minutes**, then exit 3.
- Registry: `atrium.json`, `schemaVersion` **1**, atomic write via `atrium.json.partial` → rename, previous kept as `atrium.json.bak`;
  higher `schemaVersion` → exit 5, no write. No secrets in it.
- Roles: app role `NOSUPERUSER NOCREATEDB NOCREATEROLE`, owner only of its DB, `REVOKE CONNECT ON DATABASE <db> FROM PUBLIC`;
  `pg_hba.conf` only `host <db> <role> 127.0.0.1/32 scram-sha-256` lines (+ `atrium_admin`, `atrium_backup`), never `all`.
  Backup role `atrium_backup` `NOSUPERUSER NOCREATEDB NOCREATEROLE BYPASSRLS`, member of `pg_read_all_data`.
- Reserved names: DB/role `atrium_signin`, `atrium_admin`, `atrium_backup`; registry key `signIn` (absent).
- Backups: AES-256-GCM, **1 MiB** chunks, chunk counter in nonce, final-chunk flag; header = 4-byte length + JSON; three wraps
  (machine / recovery public key ECDH P-256+HKDF-SHA256+AES-256-GCM / per-app key); retention **14 days**; nightly **02:30 ± 20 min** local;
  stale warning after **26 hours**; file `<app>-<yyyyMMdd-HHmmss>-<reason>.atrbak`.
- Recovery key: ECDH P-256 pair (PC2-16), private half shown once as 24 base32 groups incl. a checksum group, never stored; typing back the last
  group required. Keyhelper URL conditions (§8.10, owner 2026-12-18): no behaviour-changing parameters, show/create only after UAC,
  never writes the key to clipboard/file/log, second instance only focuses the first.
- Stt: floor **1.3.0** (PC2-22), `Stt__IdleUnloadSeconds=300`, both models installed by every setup: `parakeet-tdt-0.6b-v3-int8` and
  `ribbon-1-int8` (ids as in CogiArt.Common `Speech/Settings/SpeechModelIds.cs`; spec §8.5 sample fixed 2026-12-18, PC2-21).
- PG: major **19**, pins copied from Auditus `deploy/windows/postgres.json` (EDB `postgresql-19.0-1-windows-x64-binaries.zip`
  sha256 `bc397f1e…01ff`; arm64 `cogiart-postgres-19.0-win-arm64.zip` from CogiArt.Atrium release `postgres-engine-19.0-pgvector0.8.7-r2`
  sha256 `ea24e397…d4de`). Never downgrade PG, Stt or Atrium.
- Never touch a cluster without `atrium-cluster.json` marker; never touch `KlacksPostgres`, `KlacksStt`, `CogiArtAuditus*`,
  `CogiArtDictor*`. Never log secrets; connection strings logged without password.
- Git: work on `main` in CogiArt.Atrium (no branches, no tags without owner go), small commits per task.

## Builder calls added by this plan

| # | Call | Reason |
|---|---|---|
| PC2-16 | **Revised 2026-12-18: no BouncyCastle.** Recovery key = ECDH P-256 pair; wrap 2 = ephemeral ECDH P-256 (`System.Security.Cryptography.ECDiffieHellman`) + HKDF-SHA256 + AES-256-GCM, all from the BCL; `Atrium.Backup.Format` has no package reference | The .NET 10 BCL has no X25519 type; P-256 is portable in the BCL on Windows, Linux and arm64, so the spec's "no other dependencies" holds. Recorded in the spec's PC 2 table. |
| PC2-17 | CogiArt.Common consumes `Atrium.Backup.Format` as a `.nupkg` committed to a local feed folder in CogiArt.Common (`packages/`, `nuget.config` source), exact version + SHA-512 pinned in `packages.lock.json`; the `.nupkg` comes from a green Atrium CI run on a named commit | Spec says "pinned package". GitHub Packages NuGet feeds require a token even for public packages [not verified, check before changing this call], which would burden Common's CI and outside builders; nuget.org publishing is an owner decision. A local feed needs no tag and no token. |
| PC2-18 | Keyhelper started while `recoveryKey.state = "confirmed"`: shows "A recovery key already exists (fingerprint …)" and the admin command `atrium rotate-recovery-key`, creates nothing | A web link must never rotate a key. **Decided 2026-12-18** (recorded in the spec's PC 2 table). |
| PC2-21 | Model ids `parakeet-tdt-0.6b-v3-int8` and `ribbon-1-int8`; spec §8.5 sample fixed | 2026-12-18, recorded in the spec. |
| PC2-19 | Test stack NUnit 4 + Shouldly + NSubstitute; solution file `Atrium.slnx`; central package versions | Same as CogiArt.Common, so guards and habits carry over. |
| PC2-20 | Elevated integration tests are opt-in (`[Category("Elevated")]`, env `ATRIUM_IT=1`); default `dotnet test` runs only unit tests | PC 2 has little RAM; CI runs the elevated set on fresh runners. |
| PC2-22 | Stt floor raised from 1.2.0 to **1.3.0** (tag `v1.3.0` = commit `ac5a352`); pin `1.3.0` in Task 3.1; Task 3.2 uses `Stt__ApiKeyFile`, no interim with the key in a child process environment | 2026-12-19: v1.3.0 brings `Stt:ApiKeyFile` and `GET /version` (checked in `SttOptions.cs` and `SttEndpoints.cs` at that commit), which removes the 3.2 blocker. |

## Task conventions (apply to every task unless the task says otherwise)

- **Red:** write the named tests, run `dotnet test Atrium.slnx --filter "FullyQualifiedName~<TestClass>"` → the new tests FAIL
  (compile error or assertion), nothing else turns red.
- **Green:** implement, same command → PASS; then full unit run `dotnet test Atrium.slnx --filter "TestCategory!=Elevated"` → PASS
  (guards included).
- **Elevated (tier E):** admin PowerShell 7 on PC 2: `$env:ATRIUM_IT='1'; dotnet test Atrium.slnx --filter "TestCategory=Elevated&FullyQualifiedName~<TestClass>"`,
  afterwards `scripts/dev/Reset-AtriumTestMachine.ps1`. Other tiers: push and `gh run watch` on the matching CI job.
- **Done:** named tests green in every listed tier, 0 build warnings, guards green, review marker satisfied (findings fixed or
  answered in writing), commit pushed to `main` with the task's message, CI green on that commit.
- **Commit:** `git add <the task's files only>` (never `-A`), conventional message as given, trailers as the session requires.

## Test tiers (every task names one or more)

- **U** unit, runs on PC 2 (`dotnet test --filter TestCategory!=Elevated`).
- **E** elevated Windows x64 integration, runs on PC 2 in an admin shell with `ATRIUM_IT=1` (creates real services; clean up with
  `atrium remove --delete-data` + `scripts/dev/Reset-AtriumTestMachine.ps1`), and in CI `windows-latest`.
- **A** Windows arm64: CI `windows-11-arm`; manual reproduction only on PC 1 (HOERBIPC is ARM64). PC 2 cannot test it.
- **L** Linux: CI `ubuntu-latest`; manual reproduction on the Hostinger runner via PC 1. PC 2 cannot test it.
- **D** Docker: CI `ubuntu-latest` with compose; manual reproduction via PC 1 / Hostinger. PC 2 cannot test it (no Docker, low RAM).

## Review markers

- **[SEC]** = security-reviewer + clean-architecture-reviewer before the task's commit (crypto, ACL, credentials, hba, URL scheme,
  restore). **[ARCH]** = clean-architecture-reviewer only. Reviewer is never the author agent.

## Review Focus

1. `--app <id>` (and `--database`) becomes a DB name, role name, folder name and secrets file name: `"Dictor"`, `"a;drop"`,
   `"..\\x"`, `"postgres"`, `"atrium_backup"`, `"template1"`, 64 chars → exit 2, nothing created. Owner: Task 1.6 (`AppId`).
2. `atrium.json` truncated/corrupt after a power loss → read falls back to `atrium.json.bak` and logs a warning; both corrupt → exit 1,
   no write, message names both files. Owner: Task 1.2.
3. Payload with a wrong SHA-256 or a truncated zip → exit 1 **before** any service is stopped or file replaced. Owner: Task 1.8.
4. Disk full while writing a backup `.partial` → `.partial` deleted, `index.json` unchanged, older backups untouched, exit 1.
   Owner: Task 4.4.
5. `--secrets-out` pointing to a reparse point, to a folder writable by `Users`, or into another app's secrets → exit 1, nothing
   written. Owner: Task 2.3.

---

## Phase overview

| Phase | Content | Spec W | Size | First useful cut |
|---|---|---|---|---|
| P0 | Repo scaffolding, guards, constants, CI skeleton | (W10 start) | S-M (~3 d) | builds + guards green |
| P1 | Registry, locking, ports, payload, `ensure` + `status` on Windows | W1, W2 | L (~2 wk) | Atrium PG runs on a Windows PC |
| P2 | `register-app`/`unregister-app`/`remove`, retained DBs, secrets out, refcount, `dev-provision` | W3 | M (~1 wk) | **an app can get a DB → first useful cut** |
| P3 | AtriumSpeech (both models, client keys, model needs) | W4 | M (~1 wk) | apps get speech |
| P4 | Backup format package, nightly task, tool restore, recovery key, keyhelper, rotation | W5, W6 | L (~3 wk) | backups + recovery |
| P5 | Linux native (Debian/Ubuntu script, cluster `19/atrium`, peer auth, units) | W8 | M (~1 wk) | Linux parity |
| P6 | Docker image + compose fragment + provision/backup/restore jobs | W9 | M (~1 wk) | Docker parity |
| P7 | CogiArt.Common runtime client + Speech Atrium mode + app-side restore (**CogiArt.Common changes**) | W11, W7 | M+M (~2 wk) | apps consume Atrium |
| P8 | PG major upgrade + F1 release list + rehearsal | W12 | L (~1.5 wk) | future majors |
| P9 | Manual Auditus move guide + rehearsal on a copy + old-structure detector | W13 | M (~4 d) | Auditus can move |
| P10 | First consumer: Dictor (Atrium deliverables + PC 1 hand-off) | W14 | M (~1 wk, + PC 1 work) | first real app |
| – | W10 CI matrix grows per phase (no separate phase); W15 signing is **outside** this plan (shared signing package with Auditus P6) | W10, W15 | – | – |

Order: P0 → P1 → P2 → (P3 ∥ P4 start: Task 4.1-4.3 need only P0) → P4 → (P5 ∥ P6 ∥ P7) → P8, P9, P10.
P7's runtime-client tasks (W11) depend only on the schemas from Task 1.1 and can start right after P1 on another session;
P7's app-side restore (W7) needs P4. P10 needs P2, P3, P4, P7 (and P5/P6 only for Dictor's non-Windows flavours).

## External dependencies

| Dependency | Needed by | Who | State (checked 2026-12-18) |
|---|---|---|---|
| Klacks.Stt `Stt__ApiKeyFile` (admin key from a file) | Task 3.2 on Windows | Klacks.Stt change, PC 1 | **done** in `v1.3.0` (`ac5a352`, checked 2026-12-19) |
| Klacks.Stt `GET /version` | Task 3.4 verification | Klacks.Stt change, PC 1 | **done** in `v1.3.0` (`VersionRoute` in `SttEndpoints.cs`, checked 2026-12-19) |
| Klacks.Stt tag ≥ v1.3.0 | P3 | – | exists (`v1.3.0`, 2026-12-19) |
| CogiArt.Atrium release `postgres-engine-19.0-pgvector0.8.7-r2` | P1 arm64 payload | – | exists; never delete (R5/O7) |
| CogiArt.Common `Atrium/` client, Speech Atrium mode, app-side restore | P7 | CogiArt.Common, PC 2 builds lib | not started |
| Dictor installer calls Atrium (Inno `#include`), Auditus installer old-structure stop | P10, P9 | **PC 1** (app installers are PC 1's) | Dictor installer does not exist yet |
| Signing of `atrium.exe` / `atrium-keyhelper.exe` | release | shared signing package (W15) | open, outside this plan |

---

## P0 Repo scaffolding (size S-M)

### File structure (locked here)

```
Atrium.slnx
Directory.Build.props            net10.0, Nullable, ImplicitUsings, LangVersion latest, TreatWarningsAsErrors, Deterministic
Directory.Packages.props         central versions
global.json                      sdk 10.0.404, rollForward latestFeature
.gitattributes / .gitignore / .editorconfig
src/Atrium.Tool/                 exe "atrium"; folders: Cli/ Constants/ Registry/ Locking/ Paths/ Ports/ Payload/ Postgres/ Speech/ Apps/ Backup/ Platform/Windows/ Platform/Linux/ Status/ Upgrade/
src/Atrium.Backup.Format/        package; Constants/ Crypto/ Header/ Stream/ RecoveryKey/ Index/
src/Atrium.KeyHelper/            (P4) net10.0-windows WinForms exe "atrium-keyhelper"
tests/Atrium.Tool.Tests/
tests/Atrium.Backup.Format.Tests/
tests/Atrium.Architecture.Tests/ guards over src/**
schema/atrium.registry.v1.json, schema/atrium.backup-index.v1.json, schema/backup-header.v1.json, schema/samples/*.json
pins/postgres.json, pins/stt-version, pins/stt-commit, pins/major-<n>-min-apps.json (P8)
resources/display-names.json
installer/windows/Atrium.iss.inc (P10), installer/linux/install.sh (P5), docker/ (P6)
scripts/Save-AtriumPayload.ps1 (P1), scripts/dev/Reset-AtriumTestMachine.ps1 (P1)
.github/workflows/ci.yml
```

### Task 0.1: Solution, projects, build props — size S, tier U, [ARCH]

**Files:** create everything in the tree above except `src/Atrium.KeyHelper/`, `installer/`, `docker/`, `schema/`, `pins/`.
`src/Atrium.Tool/Atrium.Tool.csproj`: `OutputType Exe`, `AssemblyName atrium`, `RuntimeIdentifiers win-x64;win-arm64;linux-x64;linux-arm64`,
`PublishSingleFile true`, `SelfContained true`, `InvariantGlobalization true`, references `Atrium.Backup.Format`, `System.CommandLine`, `Npgsql`.
`src/Atrium.Backup.Format/Atrium.Backup.Format.csproj`: `IsPackable true`, `PackageId Atrium.Backup.Format`, license `AGPL-3.0-only`,
no package references (PC2-16, BCL crypto only). `src/Atrium.Tool/Program.cs` = entry that returns exit 2 with usage text.

- [ ] Step 1: `dotnet new` the projects, wire `Atrium.slnx`, central versions (NUnit 4.3.2, NUnit3TestAdapter 5.0.0,
  Microsoft.NET.Test.Sdk 17.14.0, Shouldly 4.3.0, NSubstitute 5.3.0, NUnit.Analyzers 4.7.0 — same as CogiArt.Common).
- [ ] Step 2: Test `ProgramTests.No_arguments_returns_usage_exit_code`: `Program.Main([])` returns `2`.
- [ ] Step 3: Run `dotnet test Atrium.slnx` → FAIL, implement, → PASS.
- [ ] Step 4: Commit `chore: solution scaffolding`.

**Done:** `dotnet build Atrium.slnx -c Release` 0 warnings; `dotnet test` green.

### Task 0.2: Architecture guards — size S, tier U, [ARCH]

**Files:** `tests/Atrium.Architecture.Tests/{RepositoryPaths,CopyrightHeaderGuardTests,CodeShapeRules,CodeShapeGuardTests,ProductNameGuardTests}.cs`
— modelled on CogiArt.Common `CogiArt.Common.Api.Tests/Architecture/` (same regexes for top-level types and numeric literals).

- [ ] Step 1: Tests (each scans `src/**/*.cs`, excluding `obj/`, `bin/`):
  - `Every_source_file_starts_with_the_copyright_header` — line 1 byte-equal to the header, no BOM.
  - `Every_source_file_declares_one_top_level_type_named_like_the_file`.
  - `Source_has_no_magic_numbers` — literal other than 0/1/-1 outside `const`/`static readonly`/attributes/enums fails.
  - `Source_has_no_comments_except_xml_doc_and_header` — `//` lines other than line 1 and `///` fail.
  - `No_name_contains_Klacks` — no type, namespace, service or file name in `src/` contains `Klacks` (string constants that name
    foreign Klacks services for the detector live only in `Constants/ForeignServiceNames.cs`, which is allowlisted by exact path).
  - `Missing_header_fails` (self-test with a temp file fixture, so the guard is proven to bite).
- [ ] Step 2: Run → green on the scaffold (the scaffold files already have headers); break one file locally → red → revert.
- [ ] Step 3: Commit `test: architecture guards`.

### Task 0.3: Constants, exit codes, error type — size S, tier U

**Files:** `src/Atrium.Tool/Constants/{AtriumExitCode,AtriumDefaults,AtriumNames,AtriumPaths,ForeignServiceNames,ReservedNames}.cs`,
`src/Atrium.Tool/Cli/AtriumToolException.cs`, `tests/Atrium.Tool.Tests/Constants/ExitCodeTests.cs`.

**Interfaces (produces):**
```csharp
public enum AtriumExitCode { Ok = 0, Error = 1, Usage = 2, LockTimeout = 3, AppsRegistered = 4, NewerAtrium = 5,
    LegacyAuditus = 6, PortProblem = 7, Unhealthy = 8, RecoveryKeyMismatch = 9, RestoreVerificationFailed = 10 }
public sealed class AtriumToolException(AtriumExitCode code, string message) : Exception(message) { public AtriumExitCode Code { get; } = code; }
public static class AtriumDefaults { PostgresFirstPort = 5580; PostgresPortSearchWidth = 50; SpeechFirstPort = 5575;
    SpeechPortSearchWidth = 5; SignInReservedPort = 5574; LockWaitMinutes = 10; BackupRetentionDays = 14; NightlyStaleHours = 26;
    NightlyHour = 2; NightlyMinute = 30; NightlyJitterMinutes = 20; SttIdleUnloadSeconds = 300; RegistrySchemaVersion = 1;
    PostgresMajor = 19; SttFloorVersion = "1.2.0"; LoopbackAddress = "127.0.0.1"; PasswordBytes = 32; AppKeyBytes = 32 }
public static class AtriumNames { PostgresService = "AtriumPostgres"; SpeechService = "AtriumSpeech"; ProvisioningMutex =
    "Global\\Atrium.Provisioning"; KeyHelperMutex = "Global\\Atrium.KeyHelper"; NightlyTaskPath = "\\Atrium\\"; NightlyTaskName =
    "Nightly backup"; EventSource = "Atrium"; AdminRole = "atrium_admin"; BackupRole = "atrium_backup"; ArpKey = "Atrium";
    UrlScheme = "atrium-keyhelper"; ClusterMarkerFile = "atrium-cluster.json"; RegistryFile = "atrium.json"; ... }
public static class ReservedNames { IReadOnlySet<string> Identifiers = { "atrium_signin", "atrium_admin", "atrium_backup",
    "postgres", "public", "template0", "template1" }; IdentifierPrefixes = { "pg_", "atrium" } }
```
- [ ] Step 1: Test `Exit_codes_match_spec` asserts each numeric value above (table-driven, 11 cases).
- [ ] Step 2: Red → implement → green. Commit `feat: constants and exit codes`.

### Task 0.4: CI skeleton — size S, tier CI

**Files:** `.github/workflows/ci.yml`: jobs `build-test` (matrix `windows-latest`, `ubuntu-latest`, `windows-11-arm`): checkout,
`setup-dotnet` from `global.json`, `dotnet build -c Release`, `dotnet test --filter TestCategory!=Elevated`; job `publish-tool`
(matrix 4 RIDs, `dotnet publish src/Atrium.Tool -r <rid> -c Release`, upload artifact, prints size). Elevated/Linux/Docker jobs are
added by the phases that need them.

- [ ] Step 1: Commit `ci: build and unit test matrix` and push.
- [ ] Step 2: `gh run watch` → green on all three OS. Record the single-file size per RID in the run summary (spec §8.1 guessed
  60-80 MB, not verified).

### Task 0.5: Logging with secret redaction — size S, tier U, **[SEC]**

**Files:** `src/Atrium.Tool/Logging/{AtriumLog,FileLogSink,SecretRedactor,ConnectionStringRedactor}.cs`; tests `Logging/SecretRedactorTests.cs`.

**Interfaces:** `ILogger<T>` (Microsoft.Extensions.Logging abstractions) with a file sink writing `logs\atrium-<yyyy-MM-dd>.log`
(Windows) / journal via stdout (Linux, Docker) and event source `Atrium` for errors; `SecretRedactor.Register(string secret)` — every
registered value is replaced by `***` before any sink sees the message; `ConnectionStringRedactor.Redact(string cs)` removes `Password=`.
Every component that generates or reads a secret registers it at once. Tests use an in-memory sink exposed for assertions by later tasks.

- [ ] Tests: `Registered_secret_never_reaches_sink`; `Connection_string_password_removed`; `Secret_split_over_format_args_is_redacted`;
  `Log_file_name_uses_iso_date`.
- [ ] Commit `feat(logging): file log with secret redaction`.

**Done P0:** CI green on 3 OS; guards bite; tool prints usage.

---

## P1 Registry, locking, ports, payload, `ensure`/`status` on Windows (W1, W2; size L)

### Task 1.1: Schemas + golden samples — size S, tier U, [ARCH]

**Files:** `schema/atrium.registry.v1.json` (JSON Schema 2020-12 of §8.5 incl. `instance` (nullable), `retained`, `backup.recoveryKey.state`
enum `missing|confirmed`, `postgres.pendingMajor` (optional object `{major, appsBelow[]}`), per app optional `keyringDir`, `keyringCertFile`,
`keyringCertPasswordFile` (paths only, never contents; the nightly task reads the files from there, F3), `removed` (bool), no `signIn` property defined
but `signIn` name reserved via `"not": {"required": ["signIn"]}` until designed), `schema/atrium.backup-index.v1.json`,
`schema/backup-header.v1.json`, `schema/samples/registry-full.json`, `registry-empty.json`, `backup-index.json`, `backup-header.json`.
`tests/Atrium.Tool.Tests/Schema/SchemaSampleTests.cs` (uses `JsonSchema.Net` in tests only).

- [ ] Test `Every_sample_validates_against_its_schema`; `Registry_with_unknown_top_level_key_is_rejected`;
  `Registry_sample_from_spec_section_8_5_validates` (the spec block with placeholders filled).
- [ ] Red → write schemas → green. Commit `feat(schema): registry, backup index and header v1`.

### Task 1.2: Registry model + store (atomic write, .bak fallback) — size M, tier U, [ARCH]

**Files:** `src/Atrium.Tool/Registry/{AtriumRegistry,PostgresSection,SttSection,AppEntry,RetainedEntry,BackupSection,RecoveryKeyInfo,
PendingMajor,IRegistryStore,RegistryStore,RegistryJson}.cs`; `tests/Atrium.Tool.Tests/Registry/RegistryStoreTests.cs`.

**Interfaces (produces):**
```csharp
public sealed record AtriumRegistry(int SchemaVersion, string AtriumVersion, Guid InstallId, PostgresSection Postgres,
    SttSection? Stt, IReadOnlyList<AppEntry> Apps, IReadOnlyList<RetainedEntry> Retained, BackupSection Backup, bool Removed);
public sealed record AppEntry(string Id, string? Instance, string AppVersion, string Database, string Role, string ServiceName,
    string ServiceAccount, string SttClient, IReadOnlyList<string> Models, DateTimeOffset RegisteredAt, string AtriumMinVersion,
    string? KeyringDir, string? KeyringCertFile, string? KeyringCertPasswordFile);
public interface IRegistryStore { AtriumRegistry? Read(); void Write(AtriumRegistry registry); }
public sealed class RegistryStore(string directory, ILogger<RegistryStore> logger) : IRegistryStore
```
Serialization via `System.Text.Json` source generator (`RegistryJson : JsonSerializerContext`), camelCase, as in the spec sample.

- [ ] Tests:
  - `Read_returns_null_when_no_file_exists`
  - `Write_then_read_round_trips_full_sample` (load `schema/samples/registry-full.json`, write, read, `ShouldBeEquivalentTo`)
  - `Write_keeps_previous_version_as_bak` (`atrium.json.bak` content == previous file)
  - `Write_leaves_no_partial_file`
  - `Read_falls_back_to_bak_when_main_file_is_truncated` (Review Focus 2; logger received a warning)
  - `Read_throws_error_exit_1_when_main_and_bak_are_corrupt` (`AtriumToolException.Code == AtriumExitCode.Error`, message names both paths)
  - `Write_refuses_when_file_on_disk_has_higher_schema_version` (`Code == NewerAtrium`, file unchanged)
  - `Written_json_contains_no_property_named_password_or_key_material` (scan for `password`, `secret`; `publicKey` allowed)
- [ ] Red → implement (write `.partial`, `FileStream.Flush(true)`, `File.Replace(partial, main, bak)`; first write = `File.Move`) → green.
- [ ] Commit `feat(registry): store with atomic write and bak fallback`.

### Task 1.3: Provisioning lock — size S, tier U (+E for cross-process), [ARCH]

**Files:** `src/Atrium.Tool/Locking/{IProvisioningLock,WindowsProvisioningLock,LinuxProvisioningLock}.cs`; tests `Locking/ProvisioningLockTests.cs`.

**Interfaces:** `IDisposable Acquire(TimeSpan wait)`; throws `AtriumToolException(LockTimeout)` after `wait`. Windows: named mutex
(handles `AbandonedMutexException` as acquired) **and** `FileStream(lockPath, OpenOrCreate, ReadWrite, FileShare.None)`. Linux: `flock`
via `FileStream` with `FileShare.None` on `/run/atrium.lock` (verify in P5 that .NET maps it to `flock`; else P/Invoke).

- [ ] Tests (lock name/path injected so tests use a unique name): `Second_acquire_times_out_with_exit_3` (wait 200 ms);
  `Release_lets_second_acquire_succeed`; `Abandoned_mutex_counts_as_acquired`;
  `[Category("Elevated")] Two_processes_run_one_after_the_other` (spawns `atrium dev-lock-probe` twice — hidden test command compiled
  only in `DEBUG`).
- [ ] Commit `feat(locking): provisioning lock`.

### Task 1.4: Safe paths (reparse refusal, ACL helpers) — size M, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Paths/{PathGuard,IAclWriter,WindowsAclWriter,AtriumLayout,WindowsAtriumLayout}.cs`; tests `Paths/PathGuardTests.cs`,
`Paths/WindowsAclWriterTests.cs`.

**Interfaces:**
```csharp
public static class PathGuard { public static void EnsureNoReparsePoint(string path); }   // walks every existing ancestor; exit 1
public interface IAclWriter { void SetExclusive(string path, AclSpec spec); }             // protected DACL, no inheritance
public sealed record AclSpec(IReadOnlyList<string> FullControlSids, IReadOnlyList<string> ModifySids, IReadOnlyList<string> ReadSids);
public sealed class WindowsAtriumLayout : AtriumLayout  // Root=C:\ProgramData\Atrium, ProgramRoot=C:\Program Files\Atrium\versions\<v>, Admin, PgData(major), Backups(app), Logs, SttModels, RegistryFile, LockFile
```
- [ ] Tests: `Junction_in_ancestor_is_refused` (creates junction in temp, exit 1); `Symlink_file_is_refused`; `Plain_path_passes`;
  `[Elevated] Admin_folder_acl_is_system_and_administrators_only` (reads back DACL: exactly S-1-5-18, S-1-5-32-544, protected);
  `[Elevated] Registry_file_is_readable_by_users` (S-1-5-32-545 read).
- [ ] Commit `feat(paths): reparse refusal and exclusive ACLs`.

### Task 1.5: Port allocation — size S, tier U, [ARCH]

**Files:** `src/Atrium.Tool/Ports/{IPortProbe,TcpPortProbe,PortAllocator,ListenerOwnerLookup}.cs`; tests `Ports/PortAllocatorTests.cs`.

**Interfaces:** `int PortAllocator.Allocate(int first, int width, IPortProbe probe)` → first free, else `AtriumToolException(PortProblem)`;
`int PortAllocator.Keep(int recorded, IPortProbe probe, Func<int,string?> ownerOf, string expectedService)` → recorded port, or exit 7
naming the foreign listener (spec §8.3, PID → service name check as Auditus' `Test-AuditusPortFree`). `TcpPortProbe.IsFree`: no listener
on 127.0.0.1 **and** `TcpListener` can bind (covers Hyper-V excluded ranges).

- [ ] Tests: `Allocates_first_free_port_in_window` (probe says 5580, 5581 busy → 5582); `Window_exhausted_exits_7`;
  `Recorded_port_is_kept_even_if_lower_port_is_free`; `Recorded_port_held_by_foreign_process_exits_7_with_name`;
  `Recorded_port_held_by_AtriumPostgres_is_ok`; `Never_returns_5574_or_Klacks_ports` (probe all free, window starting below → still
  only 5580-5629).
- [ ] Commit `feat(ports): allocation and recorded-port check`.

### Task 1.6: App id / identifier validation — size S, tier U, **[SEC]**

**Files:** `src/Atrium.Tool/Apps/AppId.cs`, `Apps/DatabaseName.cs`; tests `Apps/AppIdTests.cs`.

**Interfaces:** `AppId AppId.Parse(string raw)` (record struct, `Value`), rule `^[a-z][a-z0-9_]{1,29}$` (2-30 characters), not in `ReservedNames`,
no reserved prefix; else `AtriumToolException(Usage)`. `DatabaseName.Parse` same rule, max 63 bytes incl. `_retained_yyyymmdd`
and `_prerestore_<ts>` suffixes (so base max 30). All SQL built with `NpgsqlCommand` parameters where possible and
quoted identifiers (`"` doubled) where not — never string interpolation of raw input.

- [ ] Tests (Review Focus 1), `[TestCase]` each → exit 2: `"Dictor"`, `"a;drop"`, `"..\\x"`, `"a b"`, `""`, `"postgres"`,
  `"atrium_backup"`, `"atriumx"`, `"pg_x"`, `"template1"`, 31-char id. Accepted: `"dictor"`, `"auditus"`, `"auditus_copy"`, `"ratio"`.
- [ ] Commit `feat(apps): identifier validation`.

### Task 1.7: Pins + payload script — size M, tier U + manual, [ARCH]

**Files:** `pins/postgres.json` (copy of Auditus `deploy/windows/postgres.json`, `origin` text adapted, same urls/sha256/root),
`src/Atrium.Tool/Payload/{PostgresPins,PayloadManifest,PayloadVersion}.cs`, `scripts/Save-AtriumPayload.ps1 -Rid win-x64|win-arm64 -Out <dir>`
(downloads PG zip, verifies sha256, extracts `root`, publishes the tool single-file, writes `payload.json` = {atriumVersion, rid, postgres
{major, version, sha256}, stt {version} (P3), files[] with sha256}). Tests `Payload/PostgresPinsTests.cs`, `Payload/PayloadVersionTests.cs`.

- [ ] Tests: `Pins_file_parses_and_has_both_windows_rids`; `Pins_match_known_digests` (the two sha256 values above, guards against an
  accidental edit); `Payload_version_compare_newer_equal_older` (`1.0.10 > 1.0.9`, equal, older).
- [ ] Manual: `pwsh scripts/Save-AtriumPayload.ps1 -Rid win-x64 -Out C:\Repos\_atrium-payload\x64` on PC 2 → `payload.json` exists,
  PG `bin\postgres.exe` present. (arm64 payload: CI `windows-11-arm` only.)
- [ ] Commit `feat(payload): PG pins and payload builder`.

### Task 1.8: Payload verification before any change — size S, tier U, **[SEC]**

**Files:** `src/Atrium.Tool/Payload/PayloadVerifier.cs`; tests `Payload/PayloadVerifierTests.cs`.

**Interfaces:** `PayloadManifest PayloadVerifier.Verify(string payloadDir, string expectedRid)` — every file's sha256 vs `payload.json`,
RID match (PE machine type for `.exe/.dll` like Auditus' `Assert-PeMachine.ps1`), no reparse points; throws exit 1.

- [ ] Tests (Review Focus 3): `Hash_mismatch_exits_1`; `Missing_file_exits_1`; `Extra_unlisted_executable_exits_1`;
  `Wrong_rid_exits_1`; `Valid_payload_returns_manifest`.
- [ ] Commit `feat(payload): verification`.

### Task 1.9: Windows service + cluster init — size L, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Platform/Windows/{IServiceManager,WindowsServiceManager,ScmNative}.cs`,
`src/Atrium.Tool/Postgres/{ClusterInitializer,ClusterMarker,PgHbaWriter,PostgresConf,PasswordGenerator,IPostgresAdmin,NpgsqlPostgresAdmin,PostgresHealth}.cs`;
tests `Postgres/PgHbaWriterTests.cs`, `Postgres/ClusterMarkerTests.cs`, `Postgres/PasswordGeneratorTests.cs`,
`Platform/Windows/EnsureClusterIntegrationTests.cs` [Elevated].

**Interfaces:**
```csharp
public interface IServiceManager { bool Exists(string name); void CreateOrUpdate(ServiceSpec spec); void Start(string name, TimeSpan timeout);
    void Stop(string name, TimeSpan timeout); void Delete(string name); int? ProcessId(string name); }
public sealed record ServiceSpec(string Name, string DisplayName, string Description, string BinaryPathWithArgs, string Account);
public sealed class ClusterInitializer { ClusterMarker InitializeIfMissing(AtriumLayout layout, int port, Guid installId); }
public sealed record ClusterMarker(Guid InstallId, int Major, DateTimeOffset CreatedAt);  // atrium-cluster.json
public static class PgHbaWriter { string Render(IEnumerable<HbaEntry> entries); }        // only "host <db> <role> 127.0.0.1/32 scram-sha-256"
public interface IPostgresAdmin { Task ExecuteAsync(string sql, CancellationToken ct); ... }  // admin conn from admin\pg-superuser
```
Cluster init: `initdb -U atrium_admin --pwfile=<acl'd temp> -E UTF8 --locale-provider=icu --icu-locale=und -A scram-sha-256`
(temp folder ACL SYSTEM/Admins, deleted in `finally`); `postgresql.conf`: `listen_addresses = '127.0.0.1'`, `port`, `password_encryption
= scram-sha-256`; service `AtriumPostgres` as `NT AUTHORITY\NetworkService` (data dir ACL: NetworkService modify); marker written last.
Refuse (exit 1) any `pgdata\19` that exists without a marker carrying this `installId`.

- [ ] Tests U: `Hba_contains_no_all_lines`; `Hba_lines_are_loopback_scram_only`; `Marker_with_other_install_id_is_refused`;
  `Password_has_32_random_bytes_base64url`; `Admin_password_never_appears_in_log` (logger sink scan).
- [ ] Tests E: `Ensure_on_clean_machine_creates_running_cluster_on_5580` (health `SELECT 1` as `atrium_admin`);
  `Ensure_twice_is_idempotent` (same port, same installId, cluster untouched — mtime of `PG_VERSION`);
  `Fake_KlacksPostgres_service_and_folder_untouched` (Klacks coexistence leg, spec §10: dummy service `KlacksPostgres` listening on 5439,
  dummy `KlacksStt` on 5091 → both still exist and listen afterwards).
- [ ] Commit `feat(postgres): Windows cluster init and service`.

### Task 1.10: `ensure` command (versions, ARP entry, display names, legacy detector) — size L, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Cli/{CommandLineBuilder,EnsureCommand}.cs`, `src/Atrium.Tool/Ensure/{EnsureService,EnsureOptions,EnsureOutcome}.cs`,
`src/Atrium.Tool/Platform/Windows/{ArpEntryWriter,EventLogSource}.cs`, `src/Atrium.Tool/Legacy/LegacyAuditusDetector.cs`,
`src/Atrium.Tool/Localization/{DisplayNameTable,DisplayNames}.cs`, `resources/display-names.json` (de, en, fr, it as §8.2a, embedded resource).

**Interfaces:**
```csharp
public sealed record EnsureOptions(string PayloadDir, string? Language, string? AppHint, bool AllowLegacyAuditus);
public enum EnsureOutcome { Installed, Updated, Repaired, KeptNewer }
public sealed class EnsureService { Task<EnsureOutcome> RunAsync(EnsureOptions options, CancellationToken ct); }
public sealed class LegacyAuditusDetector { bool IsPresent(); }  // CogiArtAuditusPostgres/CogiArtAuditusStt service or ProgramData\CogiArtAuditus (Linux: /etc/auditus)
public sealed class DisplayNameTable { DisplayNames For(string? languageTagOrLcid); }  // fallback en; Inno passes LCID or tag
```
Flow: lock → verify payload (1.8) → read registry → compare version (newer: update; equal: repair; older: exit 0, stdout
`kept newer Atrium <v>`, **no change**) → legacy detector only when `--app-hint auditus` and not `--allow-legacy-auditus` → exit 6 →
copy program files to `versions\<v>` → cluster (1.9) → port (1.5) → `atrium_backup` role (`BYPASSRLS`, `pg_read_all_data`; P4
uses it) → ARP `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Atrium` (`DisplayName "Atrium"`, `DisplayVersion`, `Publisher`
as the apps, `NoModify=1`, `NoRepair=1`, `UninstallString "<path>\atrium.exe" remove`) → event source `Atrium` → registry write.
Display names set only at first install or when `--language` passed on a repair. Registry `removed: true` + marker present → re-use cluster.

- [ ] Tests U (with fakes for SCM, registry, ARP): `Older_payload_changes_nothing_and_exits_0_with_note`; `Equal_payload_repairs`;
  `Newer_payload_updates_and_keeps_port`; `Unknown_language_falls_back_to_en`; `Second_app_language_does_not_rename_services`;
  `Auditus_hint_with_legacy_present_exits_6`; `Allow_legacy_flag_suppresses_exit_6`; `Dictor_without_hint_never_runs_detector`;
  `Removed_registry_with_marker_reuses_cluster`; `Display_names_table_has_de_en_fr_it_for_both_services`.
- [ ] Tests E: `Ensure_writes_arp_entry_with_no_modify_no_repair`; `Ensure_sets_german_display_names_when_language_de`
  ("Atrium Datenbank"); `Legacy_auditus_leg_installs_beside` (dummy `CogiArtAuditusPostgres` service + `--allow-legacy-auditus` → both run).
- [ ] Commit `feat(ensure): Windows ensure with ARP, display names, legacy detector`.

### Task 1.11: `status` / `status --public` — size S, tier U+E, [ARCH]

**Files:** `src/Atrium.Tool/Status/{StatusService,StatusReport,StatusPrinter}.cs`, `Cli/StatusCommand.cs`.

**Interfaces:** `StatusReport` = { atriumVersion, postgres {state, port, major, pendingMajor}, stt {state, port, version} (P3),
apps[] {id, database, lastBackup, backupState}, nightly {lastSuccess, stale (> 26 h)}, recoveryKeyState }. `--public` omits admin-only
data (admin folder paths, `installId`) and needs no elevation; output JSON with `--json`, else a short table. Exit 8 when PG unhealthy.

- [ ] Tests: `Public_status_contains_no_admin_paths`; `Stale_after_26_hours`; `Unhealthy_postgres_exits_8`.
- [ ] E: run non-elevated `atrium status --public` after Task 1.10 → exit 0.
- [ ] Commit `feat(status): status and public status`.

### Task 1.12: CI elevated Windows leg + dev reset script — size S, tier CI

**Files:** `.github/workflows/ci.yml` job `windows-elevated` (`windows-latest` runners run as admin): build payload, `dotnet test
--filter TestCategory=Elevated` with `ATRIUM_IT=1`; same job on `windows-11-arm` (arm64 payload). `scripts/dev/Reset-AtriumTestMachine.ps1`
(stops/deletes `AtriumPostgres`/`AtriumSpeech`, ARP key, `\Atrium\` task, `C:\ProgramData\Atrium`, `C:\Program Files\Atrium`; refuses
unless env `ATRIUM_IT=1`; never touches `Klacks*`).

**Done P1:** on PC 2 (admin shell) `atrium ensure --payload C:\Repos\_atrium-payload\x64 --language de` creates `AtriumPostgres`
on 5580, ARP entry "Atrium", registry valid against schema; second run = repair; older payload = no change; CI x64 and arm64 elevated green.

---

## P2 Apps: register, unregister, remove, retained, dev-provision (W3; size M) — first useful cut

### Task 2.1: Role + DB provisioning — size M, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Apps/{AppProvisioner,AppSqlBuilder,AppCredentials}.cs`; tests `Apps/AppSqlBuilderTests.cs`,
`Apps/AppIsolationIntegrationTests.cs` [Elevated].

**Interfaces:** `AppCredentials AppProvisioner.CreateAsync(AppId app, DatabaseName db, CancellationToken ct)` →
`CREATE ROLE <r> LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD <generated>`, `CREATE DATABASE <db> OWNER <r>`,
`REVOKE CONNECT ON DATABASE <db> FROM PUBLIC`, `GRANT CONNECT ON DATABASE <db> TO <r>, atrium_backup`; hba line added + `pg_reload_conf()`.
Idempotent: existing role → password reset only when `--rotate-password` (else keeps; secrets must still exist, otherwise reset).
`AppSqlBuilder` returns statements with quoted identifiers.

- [ ] Tests U: `Sql_quotes_identifiers`; `Sql_contains_revoke_connect_from_public`; `Sql_never_grants_superuser_or_createdb`.
- [ ] Tests E (spec §10): `App_A_cannot_connect_to_B_database` (Npgsql as A on B → `28000`/`42501`); `Public_has_no_connect`
  (`has_database_privilege('public', 'b', 'CONNECT') = false`); `Role_flags_are_restricted` (`pg_roles`);
  `App_role_runs_an_ef_style_migration` (agreed with PC 1 2026-12-19: as the app role only, create `__EFMigrationsHistory` in
  `public`, a table with an identity column, `ALTER TABLE`, an index, and an `UPDATE`; Dictor's migrations use no extension, so none
  is created; an app that ever needs one makes `register-app` create it, since a NOSUPERUSER owner can only create trusted ones).
- [ ] Commit `feat(apps): role and database provisioning`.

### Task 2.2: App key escrow + per-app folders — size S, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Apps/{AppKeyStore,IDataProtector,DpapiMachineProtector,FileModeProtector}.cs`.
`AppKeyStore.GetOrCreate(AppId)` → 32 random bytes, stored `admin\app-keys\<app>.key` protected with DPAPI LocalMachine (Windows),
0600 (Linux). Backup folders `backups\<app>\` (SYSTEM/Admins full, service account read) and `backups\<app>\app-made\` (service account modify).

- [ ] Tests: `Same_key_returned_on_second_call`; `Key_file_is_dpapi_protected` (raw bytes ≠ key); E: ACL read-back of both folders.
- [ ] Commit `feat(apps): app key escrow and backup folders`.

### Task 2.3: Secrets out — size M, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Apps/{SecretsWriter,WindowsKeyPerFileSecretsWriter,SecretNames}.cs`.
Keys (file names, key-per-file): `ConnectionStrings__Default`, `Speech__ApiKey`, `Speech__LocalSttUrl` (P3 fills), `Atrium__BackupKey`,
`Atrium__RegistryPath`. Folder ACL: SYSTEM, Administrators full, service SID read only. Write via `.partial` + rename per file.
Done 2026-12-19 as `SecretsWriter.Validate` (changes nothing, called before any database change) and `Write`; target recorded
in the registry as `apps[].credentialsDir`; existing folder checked with `IAclWriter.EnsureOnlyTrustedWriters`; `HasConnectionString`
/ `DeleteConnectionString` for 2.4 (delete the old connection string before a rotation, so a crash leaves "missing", never a stale file).

- [ ] Tests (Review Focus 5): `Reparse_point_target_exits_1`; `Folder_writable_by_users_exits_1` (pre-existing folder with `Users:Modify`);
  `Folder_belonging_to_other_registered_app_exits_1`; `Connection_string_contains_port_from_registry`; E: `Secrets_readable_by_service_sid_only`.
- [ ] Commit `feat(apps): secrets out`.

### Task 2.4: `register-app` command — size M, tier U+E, **[SEC]**

**Files:** `src/Atrium.Tool/Cli/RegisterAppCommand.cs`, `src/Atrium.Tool/Apps/RegisterAppService.cs`, `RegisterAppOptions.cs`.
Options exactly as §8.6: `--app --service-account --service-name --secrets-out [--models] [--database] [--keyring-dir] [--keyring-cert]
[--keyring-cert-password-file] [--app-version]`. Flow under lock: validate → retained DB of this app present → re-attach (rename back,
`LOGIN`, new password, same app key) → else 2.1 → 2.2 → 2.3 → (P3 hook: client key + models) → registry entry (refcount +1).
Re-register of a registered app = repair (no second entry). Password rule (Task 2.1 review, 2026-12-19): `AppProvisioner.EnsureAsync(newPassword:)` is called with `true`
whenever the app is not registered yet, its secrets file is missing, or `--rotate-password` is given, so a role Atrium did not
create never keeps a password Atrium did not set; an existing role that is a member of any role is refused.

- [ ] Tests: `Second_register_is_repair_not_duplicate`; `Reattach_restores_retained_db_and_same_app_key`;
  `Concurrent_register_both_succeed_registry_valid` [Elevated] (two processes, spec §10).
- [ ] Commit `feat(apps): register-app`.
  Done 2026-12-19: `--rotate-password` added; `--service-account` accepts a SID, `NT SERVICE\<name>` (virtual service SID derived from
  the name as `sc showsid` does, so the app service need not exist yet) or another account name; the registry stores the given
  account text, the ACLs use the SID; models checked against the schema pattern (exit 2).

### Task 2.5: `unregister-app`, retained DBs, `remove`, last-app removal — size M, tier U+E, **[SEC]**

**Files:** `Cli/{UnregisterAppCommand,RemoveCommand}.cs`, `Apps/{UnregisterAppService,RetainService}.cs`, `Ensure/RemoveService.cs`.
Keep data (default) → rename `<db>_retained_<yyyymmdd>`, `ALTER ROLE NOLOGIN`, drop hba line, move to `retained`. `--delete-data` →
(P4 hook: final backup `pre-delete`) → `DROP DATABASE`, `DROP ROLE`. Last app → services, program files, ARP entry, nightly task gone;
`pgdata`, `backups`, `stt-models`, admin folder, `atrium.json` (`removed: true`) kept unless `--delete-data`. `remove` with apps → exit 4
listing apps (Windows: also `MessageBox` when started from ARP, i.e. no console attached).

- [ ] Tests (spec §10): `Uninstall_A_keep_data_moves_to_retained_refcount_1`; `Retained_entries_do_not_count`;
  `Uninstall_last_app_removes_services_and_arp_keeps_data`; `Remove_with_apps_exits_4_and_lists_them`;
  `Delete_data_drops_db_and_role`; E: full sequence A, B, uninstall A, uninstall B, reinstall A → re-attach.
- [ ] Commit `feat(apps): unregister, retained DBs and remove`.
  Done 2026-12-19: keep data closes access first (NOLOGIN, pg_hba without the app, sessions ended), writes the `retained` entry and
  only then renames (crash in between → register-app re-attaches the still live-named DB); retained date is the UTC date; a retained
  name of today that exists already is refused before any change. `--delete-data` drops the live and all retained DBs of the app and
  its role (also for an app with only retained entries, which clears them); app key and backups stay for the retention (P4 adds the
  `pre-delete` backup). Both delete the app's connection string only, other files in its secrets folder stay. Last app gone → remove
  with data kept; the machine-wide wipe is only `remove --delete-data`, refused while retained DBs remain and for a cluster whose
  marker is not this installation's. `remove` started on its own without elevation (ARP) restarts itself elevated (UAC); exit 4 shows
  a message box only when started on its own with no redirected stream. An in-use program file (the running atrium.exe) is renamed in
  its own folder to `ignore.<guid>.remove` and deleted at the next restart. A registry read from `.bak` refuses unregister/remove. Stt client key line (P3) and nightly task (P4) are
  removed by those phases. After Atrium was removed, kept DBs are deleted by `ensure` then `unregister-app --delete-data`.

### Task 2.6: `dev-provision` — size S, tier U, **[SEC]**

**Files:** `Cli/DevProvisionCommand.cs`, `Apps/DevProvisionService.cs`. `--app --target "Host=…;Port=…"`, password only from env
`ATRIUM_DEV_PG_ADMIN` (argument containing `Password=` → exit 2); refuses a server whose data dir has an Atrium marker (`SHOW data_directory`
+ file check when local; when remote, refuses if a database `atrium_*` role exists) → exit 1; writes `dotnet user-secrets` for the app's
project path `--project <csproj>`; never touches `atrium.json`/admin folder. Not in the default payload path (separate `tools\dev\` folder).

- [ ] Tests: `Password_in_target_argument_exits_2`; `Atrium_marked_cluster_is_refused`; `Registry_untouched`.
- [ ] Commit `feat(dev): dev-provision`.
  Done 2026-12-19: runs unelevated on Windows and Linux; the admin user defaults to `postgres` (`Username=` in the target allowed);
  the user secret `ConnectionStrings:Default` is written straight into the project's `secrets.json` (path from `<UserSecretsId>`,
  merged with existing keys) instead of calling `dotnet user-secrets`, so the password never appears in a process command line; no
  backup-role grant on a dev server; the Atrium check refuses any server with an `atrium_*` role and, for a loopback host, a data
  folder with the cluster marker. The target may only name Host (exactly one), Port and Username; a remote host gets TLS required.
  The command exists only in Debug builds (like dev-lock-probe), so release payloads do not carry it; developers build from source.

### Task 2.7: Release versioning and the app pin contract (spec §8.11a) — size S, tier U, plan only now

Decided 2026-12-19 (PC 1 asked for it before P10); implement before the first Atrium release / Dictor installer (P10), not now.
- Version source: tag `vX.Y.Z` on CogiArt.Atrium; CI passes it to `-p:Version` and `Save-AtriumPayload.ps1 -AtriumVersion`, like Stt
  and the Updater. Untagged builds keep `Directory.Build.props` (`0.1.0`) and write `"channel": "dev"` into payload.json; tag builds
  write `"channel": "release"`. A tag must be newer than every earlier tag (CI refuses otherwise).
- Payload keeps `payload.json` in `versions\<v>\` so an installed copy can be checked against its own manifest.
- Same version, different files: `dev` payload → repair path as today. `release` payload → repair only when the installed copy
  fails its own manifest (damaged); an intact copy with other hashes is refused (exit 1, "two different builds carry X.Y.Z").
- Downgrade stays "kept newer", exit 0 (unchanged, not an error): an older app installer must still work on a machine with a newer Atrium.
- App pin: `register-app --atrium-min-version X.Y.Z` (stored as the entry's `atriumMinVersion`, today it records the installed
  version); installed Atrium older → new exit 11 `AtriumTooOld`, nothing changed. App installers pass the pin and bundle a payload
  at least that new, so on Windows `ensure` has already updated; the check covers Linux/Docker and manual runs.
- Tests: `Release_payload_refuses_intact_same_version_build`; `Release_payload_repairs_damaged_same_version_copy`;
  `Dev_payload_replaces_same_version_build`; `Register_with_min_version_above_installed_exits_11`; CI tag-order check.
- Commit `feat(release): versioning from tags and the app pin`.

**Done P2 (first useful cut):** On PC 2: `atrium ensure` + `atrium register-app --app dictor …` gives a working DB connection from the
secrets folder; A/B isolation proven in CI x64 + arm64; uninstall/refcount sequence green. Hand-off note to PC 1: Dictor can start its
installer against P2 (DB only, no speech/backup yet).

---

## P3 AtriumSpeech (W4; size M)

Refine step first (signatures into this file). Tasks:

**Refine (2026-12-19, checked against Klacks.Stt v1.3.0 source via `gh api`; overrides the task text below where they differ):**
- Stt facts that shape P3: config only `Stt:*` (`ModelDirectory`, `IdleUnloadSeconds`, `ApiKeyFile`, `ClientKeyFile`, …); no port
  option (Kestrel `ASPNETCORE_URLS`); `AllowedHosts` = localhost/127.0.0.1; any `Origin` header → 403; wrong or client key on the
  install route → 401. Admin key file: strict UTF-8, one optional trailing newline, no ACE for Users/Authenticated Users/Everyone
  (inherited included), else Stt does not start. Client key file: `<name> <sha256-hex of the plain token>`, name
  `^[a-z][a-z0-9]{1,31}$`, one bad line or a duplicate empties the whole list, re-read at most once a second (no restart). Stt is
  **fully open** when neither key is configured. Models: install = server-side download behind the admin key
  (`POST /v1/models/{id}`; Parakeet ~488 MB, Ribbon ~508 MB, from GitHub / Hugging Face, SHA-256 pinned in Stt); **no delete
  endpoint, no archive version** (an incomplete folder counts as not installed and is replaced). `UseWindowsService` is built in.
- 3.1: `pins/stt.json` `{version 1.3.0, commit ac5a352…}`; `Save-AtriumPayload.ps1` clones Klacks.Stt at `v<version>`, refuses a
  tag that is not the pinned commit (as Auditus), publishes `-r <rid> --self-contained true` (Atrium cannot assume a .NET runtime on
  the PC; Auditus' `--self-contained false` relies on its own installer), keeps only `appsettings.json`, payload folder `stt\`,
  `payload.json` gets `stt {version, commit}` and every Stt file hashed. CI caches the Stt publish by commit + RID.
- 3.2: own folder `speech\` (SYSTEM/Administrators full, `NT SERVICE\AtriumSpeech` read, inheritance off) holds `admin-token`
  (admin key, 32 random bytes Base64, SecretFile format) and `clients` (client key file); not the `admin\` folder, which the speech
  account must not list. Service `AtriumSpeech`, binary `versions\<v>\stt\Klacks.Stt.exe`, account `NT SERVICE\AtriumSpeech`,
  environment only paths and the URL: `ASPNETCORE_URLS=http://127.0.0.1:<port>`, `Stt__ApiKeyFile`, `Stt__ClientKeyFile`,
  `Stt__ModelDirectory=<root>\stt-models` (Modify for the speech SID), `Stt__IdleUnloadSeconds=300`. Port window 5575–5579 like PG,
  kept in `stt.port`. Both key files exist before the service is created or started; `ensure` refuses to start AtriumSpeech without
  them. Health probes send no `Origin`. Registry `stt {version, port, url}` (schema unchanged; no field name with "key").
- 3.3: the client name is the app id; `register-app` refuses an app id with `_` (exit 2), because Stt's name rule has none and one
  bad line would cut speech for every app. Hashes live only in `speech\clients` (rendered atomically from the current file, kept to
  registered apps); a new plain key (32 random bytes Base64) when the app is new, re-attached, its `Speech__ApiKey` secret is missing
  or rotation is asked; `Speech__LocalSttUrl=http://127.0.0.1:<port>/`. `unregister-app` drops the line in both modes.
- 3.4: `register-app` records model needs (default both, O9) under the provisioning lock; downloads run **after** that lock is
  released, under a separate models mutex, through `POST /v1/models/{id}` with the admin key (long timeout, progress in the log), so
  other installers do not wait 10 minutes for a 1 GB download. `atrium models add|remove`. Removal: Atrium deletes the model folder
  itself (Stt has no endpoint) when no registered app needs the model, with the service stopped for the delete; folder names come
  from a pinned map per Stt version. R7 (archive version check) is obsolete with 1.3.0. Supertonic (TTS) only when an app asks.
- Tests added by the refine: `App_id_with_underscore_is_refused_for_speech`, `Speech_service_never_starts_without_key_files`,
  `Admin_token_acl_has_no_broad_group`, `Unregister_drops_client_line_in_both_modes`, `Reattach_issues_new_client_key`.

- **Done 2026-12-19:** 3.1 (c14f4fd, 87a71ce: `pins/stt.json`, self-contained Stt in the payload, verifier checks the stt block, CI
  smoke test incl. 401 without key) and 3.2 (70f3600, ce8ea57, f7f0824: `speech\` folder, AtriumSpeech as `NT SERVICE\AtriumSpeech`,
  token only after the port owner is checked, models folder refused with a junction inside, Stop waits for the process to exit).
  Elevated CI green on win-x64 and win-arm64. Open from the review: unit tests for Relabel of AtriumSpeech and the installer stopping it.
- **Done 2026-12-19:** 3.3 (cd06fae, cb6929f: `speech\clients` with hashes only, `Speech__ApiKey` + `Speech__LocalSttUrl` in the app
  secrets, new key when new/re-attached/missing/not matching its hash, malformed lines dropped, `_` refused while speech is installed,
  unregister drops the line in both modes). Elevated: client key reads `/version`, gets 401 on the install route. The arm64 flake of
  ce8ea57 (version folder still in use after remove) did not recur in 5 runs of f7f0824.
- **3.1 Stt payload** (S, U+manual, [ARCH]): `pins/stt-version` = `1.3.0`, `pins/stt-commit` = commit of tag `v1.3.0` (`ac5a352`); `Save-AtriumPayload.ps1`
  builds Klacks.Stt at that commit for the RID (as Auditus builds it) and records it in `payload.json`. Test `Stt_pin_is_at_least_floor`.
- **3.2 Admin key + service** (M, U+E, **[SEC]**): admin key in `admin\stt-admin-key`, never in the service's registry environment.
  `Stt__ApiKeyFile` = `admin\stt-admin-key` (Klacks.Stt v1.3.0, PC2-22; the earlier interim is dropped). Service
  `AtriumSpeech`, virtual account `NT SERVICE\AtriumSpeech`, port 5575 (1.5), `Stt__IdleUnloadSeconds=300`, `Stt__ModelDirectory` =
  `stt-models`, `Stt__ClientKeyFile`. Tests: `Admin_key_not_in_service_environment` (E, reads `HKLM\...\Services\AtriumSpeech\Environment`),
  `Speech_port_window_5575_to_5579`.
- **3.3 Client keys** (S, U, **[SEC]**): file lines `"<app> <sha256-hex>"`, rendered atomically, ACL read only for `NT SERVICE\AtriumSpeech`
  + admins (0400 on Linux); plain key only into the app's secrets (`Speech__ApiKey`), `Speech__LocalSttUrl` from registry. Tests:
  `Client_key_file_has_one_line_per_app`, `Unregister_removes_line`, `Plain_key_not_in_client_key_file`.
- **3.4 Models + version record** (M, U+E+A, [ARCH]): both models `parakeet-tdt-0.6b-v3-int8` and `ribbon-1-int8` at every `register-app` (O9);
  model needs per app in registry; `atrium models add|remove --app --model` (elevated); a model is deleted only when no app needs it;
  archive version checked before deleting (§8.9, R7). Registry `stt.version` written after install. Tests:
  `Model_kept_while_other_app_needs_it`, `Remove_deletes_unneeded_model`, `Older_archive_version_not_deleted_before_new_installed`;
  E: transcription with app client key works, install with client key → 401/403.
- **Done 2026-12-19:** 3.4 as refined with PC 1: `--models` is explicit (no implicit download; omitted keeps an app's registered needs), `--no-model-download`, exit 11 `ModelsNotInstalled` (app stays registered), pinned catalog of three models, install after the provisioning lock under `Global\Atrium.Models`, `atrium models add|remove`, removal deletes only models this command dropped (service stopped, link-safe delete, registry re-read, not from the backup copy). R7 / `Older_archive_version_not_deleted_before_new_installed` is obsolete with Stt 1.3.0 (an incomplete folder counts as not installed). Open: `unregister-app` does not delete models of the departing app; mutex DACL (reviewer note, DoS only).
- **Done P3:** E2E on PC 2: register app → `POST /transcriptions` with the app key returns text; model install with that key refused.

## P4 Backups, restore, recovery key, keyhelper (W5, W6; size L)

**Gate from the Task 2.2 review (2026-12-19):** `backups\<app>\app-made\` is writable by the app's service account and is untrusted input.
Every elevated job (prune, index rebuild, re-wrap on `rotate-recovery-key`, restore) enumerates and opens entries there with a per-entry
reparse-point check on the opened handle (no check-then-use), never overwrites a file there without that check, and parses backup files
from there as untrusted data.

Refine step first. Tasks 4.1-4.3 depend only on P0 and may run in parallel with P2/P3.

**P4 decisions (PC 1 under the owner night mandate, 2026-12-19; the owner may revise):** (a) the recovery key may be deferred: the interactive
setup shows it once and needs an explicit "I stored it" step; a silent install sets `missing`; `status` warns and returns a non-zero
exit code (not 8) until it exists; nightly backups still run (machine key). (b) Atrium stores no recovery key; keyhelper and README say
"without this key a backup cannot be restored on another machine"; the key text carries a checksum so a typo is caught at once;
`restore` on a new machine verifies the key BEFORE any change (tests: wrong key, mistyped key). (c) New **task 4.9** right after the
core: optional second backup target (folder or UNC path) that only copies the finished `.atrbak`; until configured `status` warns
"backups only on this disk". (d) The NuGet package is built in CI, never published without the owner's go. (e) 14 days nightly,
02:30 + random delay; retention never deletes the newest backup of an app nor a `pre-upgrade`/`pre-delete` backup of the last 24 h;
a failed nightly run never deletes older backups to make room.
**Header trust rule (reviews of 4.1/4.2, 2026-12-19):** the header is not authenticated as a whole and a header MAC would not help (the app holds a
data-key wrap and may write `app-made`). So nothing in a header (app, role, reason, time) ever decides anything: the folder name, the
registry and the file name do. Restore compares the typed recovery key's fingerprint with the wrap's `keyId` before any change.
**4.1 design note:** the header names each section's plaintext size and SHA-256, so a section is written to a temporary body file
first and the finished file is header + body (two passes, extra disk only while writing). Section = 4-byte nonce prefix + chunks
(ciphertext + 16-byte tag, no per-chunk length); the reader derives the last chunk from the header's plaintext size.

- **4.1 `Atrium.Backup.Format`: chunked AEAD stream** (M, U, **[SEC]**): `AtrbakWriter`/`AtrbakReader`, AES-256-GCM, 1 MiB chunks,
  nonce = 4-byte random prefix + 8-byte chunk counter (builder call, §9), final-chunk flag bound as associated data, header 4-byte
  length + JSON. Tests: `Round_trip_1_byte_1MiB_exact_10MiB_plus_1`, `Truncated_file_fails_final_flag_check`, `Reordered_chunks_fail`,
  `Flipped_bit_fails`, `Header_any_size_round_trips`.
- **4.2 Wraps + recovery key** (M, U, **[SEC]**): wrap 1 machine key ring (key id), wrap 2 ephemeral ECDH P-256 + HKDF-SHA256 + AES-256-GCM (BCL, PC2-16) to the recovery
  public key (fingerprint = first 16 bytes SHA-256 of public key, base32), wrap 3 per-app key; separate sections: row counts (data key),
  key ring folder (data key), F3 certificate section (own data key, wraps 1+2 only, never 3). Recovery key text: 24 base32 groups incl.
  checksum group (alphabet RFC 4648 without padding; checksum = builder call in refine step). Tests: `Any_single_wrap_opens_body`,
  `App_key_cannot_open_certificate_section`, `Recovery_text_round_trip`, `Typo_in_recovery_text_fails_checksum_exit_9`.
- **4.3 Golden vectors** (S, U, [ARCH]): `tests/golden/*.atrbak` with fixed keys, committed; tests read them (both here and later in CogiArt.Common,
  P7). `Golden_vectors_decrypt_with_each_wrap`. Package build (`dotnet pack`) in CI as artifact (PC2-17; no publish without owner go).
- **4.4 `atrium backup`** (L, U+E, **[SEC]**): `REPEATABLE READ` + `pg_export_snapshot()`, row counts in that transaction, `pg_dump -Fc
  --snapshot=<id>` as `atrium_backup` piped into the writer; large-object count vs `pg_largeobject_metadata`; `.partial` → rename;
  `index.json` update; retention (14 days nightly, `pre-*` kept 14 days after next successful nightly); reasons `nightly|pre-upgrade|
  pre-app-update|pre-delete|pre-restore`. Tests: `Rls_table_and_large_object_backed_up` (E), `Concurrent_writes_counts_match_dump` (E),
  `Disk_full_leaves_no_partial_and_index_unchanged` (Review Focus 4; inject `IOException` with HResult disk-full), `Retention_prunes_only_expired`,
  `Log_contains_no_key_material`.
- **4.5 Nightly task** (S, E+A, **[SEC]**: runs as SYSTEM): Task Scheduler `\Atrium\Nightly backup`, SYSTEM, 02:30 + random 0-40 min offset applied as
  `RandomDelay PT40M` from 02:10 (= 02:30 ± 20 min), `StartWhenAvailable`, runs `atrium backup --all`. Test (E): task exists with those
  settings; `status` shows last run.
- **4.6 Tool restore** (M, U+E, **[SEC]**): same machine (wrap 1), new machine `--recovery-key-prompt` (wrap 2), into `<db>_restore`,
  `pg_restore --no-owner --role=<approle>`, verify (checksum, row counts, migration table present) → swap by rename, old kept as
  `<db>_prerestore_<ts>`; exit 10 on verify failure (DB unchanged), exit 9 on wrong recovery key. Tests (spec §10): `New_machine_restore_with_recovery_key`
  (CI: second fresh job downloads only the `.atrbak` artifact), `Corrupt_dump_leaves_db_unchanged_exit_10`.
- **4.6a Retained database safety backup** (S, U+E, PC 1 request 2026-12-19): `unregister-app` without `--delete-data` takes an automatic
  `pre-delete` backup of the app BEFORE the rename to a retained DB (the app is still registered, so the backup role still has its hba line;
  a retained DB has none and nightly skips it). A failed backup stops the unregister with exit 1 and changes nothing. Test:
  `Unregister_keep_takes_a_pre_delete_backup_first`, `Failed_backup_stops_unregister`.
- **4.7 Recovery key at interactive setup + rotation** (M, U+E, **[SEC]**): `ensure --recovery-key interactive|defer` (Inno passes
  `defer` when silent); `rotate-recovery-key` re-wraps wrap 2 for every backup whose wrap 1 opens, lists cases (a)-(d) of §8.10. Tests:
  `Silent_setup_sets_state_missing`, `Rotation_then_restore_with_new_key`, `Old_key_opens_unrotated_copy`, `Backup_without_machine_key_listed_not_rewrapped`.
- **4.8 `atrium-keyhelper.exe` + URL scheme** (M, U+E, **[SEC]**): `src/Atrium.KeyHelper` (WinForms, manifest `requireAdministrator`),
  `ensure` registers `HKLM\SOFTWARE\Classes\atrium-keyhelper` (`URL Protocol`, command `"<path>\atrium-keyhelper.exe"` **without** `%1`).
  Owner conditions (spec §8.10) as tests: `Url_parameters_are_ignored` (arguments `atrium-keyhelper:?key=x&path=C:\x&cmd=rotate` +
  extra args → same state machine as no args), `Not_elevated_shows_and_creates_nothing` (token check first), `Clipboard_unchanged_after_create`
  (E, UI automation), `No_new_file_and_no_key_in_log` (file system diff of `%TEMP%`, ProgramData, logs; log has fingerprint only),
  `Second_instance_only_focuses_first` (mutex `Global\Atrium.KeyHelper`; no second key in registry), `Confirmed_state_creates_nothing`
  (PC2-18). Printing via a print dialog the user opens is allowed. No start-menu entry.
- **Status 2026-12-19:** 4.1-4.9 and 4.6a done, CI green on all jobs (x64 + arm64). Owner/PC 1 list from P4: (1) glance at the key helper window on a real
  desktop (no UI test exists; UAC prompt, label shows the key, confirm); (2) review item 6 done 2026-12-20: idle wipe after 3 min and capture exclusion for
  the key window (window code untested); (3) known gaps recorded in the knowledge entry `atrium/atrium-backup-recovery-key-2026-12-19.md` (restore falls back only on the first
  recovery wrap, no self-heal between the two renames, rotation killed between save and re-wrap); (4) `status` exits 12 while no recovery key exists, so
  any health check that treats non-zero as broken must read the JSON; (5) the NuGet package is built in CI (`pack-format`) and never published.
- **Done P4:** CI: nightly run, same-machine restore, new-machine restore, rotation, RLS + large object, keyhelper tests on x64 and arm64.

## P5 Linux native (W8; size M) — tiers L only (PC 2 cannot test; CI `ubuntu-latest`, manual via PC 1 on Hostinger)

- **5.1** (M, L, **[SEC]**: runs as root) `installer/linux/install.sh` (Debian/Ubuntu with `postgresql-common` only; else exit 1 with message), installs PGDG
  `postgresql-19`, tool to `/usr/lib/atrium/atrium` + link `/usr/local/sbin/atrium`, calls `atrium ensure`. `shellcheck` in CI.
- **5.2** (M, L, **[SEC]**: peer auth, modes, admin folder) `LinuxPlatform`: `pg_createcluster 19 atrium --start-conf manual -p 5580`, own unit `atrium-postgres.service`, socket + 127.0.0.1,
  peer auth via `pg_ident.conf` (app OS user → role, root → `atrium_backup`/`postgres`), `/etc/atrium` 0755, `atrium.json` 0644,
  `/etc/atrium/admin` 0700 / files 0600, `flock` lock verified. Tests L: `Main_cluster_untouched` (a `19/main` exists before and after),
  `App_cannot_connect_to_other_db`, `Secrets_env_file_0640_root_appgroup`.
- **5.3** (S, L, [ARCH]) `atrium-speech.service` (user `atrium-speech`), `atrium-backup.timer` (`Persistent=true`, `OnCalendar=*-*-* 02:10`, `RandomizedDelaySec=40m`),
  cron fallback when no systemd. Unit `Description=` from `LANG`.
- **5.2a** Gate from the Task 2.2 review: `FileModeProtector` stores app keys unencrypted; it may only be used once 5.2 enforces
  `/etc/atrium/admin` 0700 and the key files 0600 (test L `App_key_files_are_0600_in_a_0700_folder`).
- **5.4** (S, L) CI job `linux` running the spec §10 cases (A/B, uninstall, backup/restore, new-machine restore).
- **5.5** (S, L, **[SEC]**) Owner decision 2026-12-19: Dictor's server mode runs on the **same** Linux server as Auditus (order: Auditus moves
  to Atrium first, owner-gated, then Dictor joins). Test L `Two_apps_with_key_rings_on_one_server`: register `auditus` and `dictor`,
  each with its own OS user, key ring folder and certificate; each app reaches only its own DB (peer auth), cannot read the other's
  secrets env file, key ring or certificate; a backup of one contains only its own key ring section; unregistering one leaves the other
  running.
- **Status 2026-12-19 (PC 2):** done and in CI (ubuntu): `LinuxAtriumLayout` (spec 8.2 table), `SystemdUnits` (own postgres unit, speech unit, backup
  service + timer), `PgIdentWriter` (map `atrium`), `installer/linux/install.sh` with `shellcheck` in CI. **Not done, and not a small slice:** the Linux
  `ensure`/`register-app`/`backup`/`restore`/`status` wiring. The Windows abstractions (`ServiceSpec` with a binary path + account, `AclSpec` with SIDs,
  `ITaskScheduler` with task XML) do not map onto systemd/chmod/chown, so Linux needs its own `LinuxEnsureService` (cluster via `pg_createcluster`,
  units via `systemctl`, `chown`/`chmod` for 5.2a, peer auth through `PgIdentWriter`) and a real Linux host to test the cluster steps (CI `ubuntu-latest`
  has `postgresql-common`, so most of it can run there). Needs from PC 1: nothing before that; the manual Hostinger run comes at the end.
- **Owner-gated list (PC 1, 2026-12-19):** (a) key helper window glance and Uninstall click (PC 1, elevated); (b) NuGet publish go; (c) P7 push go
  (no push to CogiArt.Common main until the owner agrees; 7.1-7.3 may be prepared in a separate local clone only, additive, README + DevKnowledge entry
  product `common`, reviewers, golden vectors from Atrium files); (d) the second backup copy on PC 2.
- **Slice log P5:** `ISystemd`/`SystemdManager` (only `atrium-*` .service/.timer units, atomic unit write, systemctl through the process runner).
  Then `LinuxHbaWriter`/`LinuxPostgresConf` (peer through map `atrium`, reject rest incl. loopback TCP) and `LinuxClusterProvisioner` (`pg_createcluster 19 atrium
  --start-conf manual`, marker, own unit; refuses a foreign data folder or a config folder without data). CI job `linux-elevated` (ubuntu-latest, PGDG
  `postgresql-19`, tests run as root with explicit `ATRIUM_IT=1 GITHUB_ACTIONS=true` through sudo; `sudo -E` did not carry them): `Own_cluster_starts_next_to_main_and_root_reaches_it_by_peer`
  passed on CI (own cluster up on 5581, root reaches it as `postgres` by peer, the distribution's `18 main` line unchanged).
  Then (all green on CI, `linux-elevated` runs them as root against real PGDG 19): `SocketPostgresAdmin` + `LinuxRoleBootstrap` (backup role by peer; another OS user is
  refused), `LinuxEnsureService` + `LinuxEnsureComposition` (`atrium ensure` on Linux: folders 0755/0700, own cluster, backup role, `atrium-backup.timer`, registry 0644; a second
  run repairs). `install.sh` passes `--payload` which the Linux ensure ignores (PostgreSQL comes from PGDG).
  `LinuxRegisterAppService` (CLI `register-app` on Linux: `--service-account` = OS user, `--secrets-out` = env file path, 0640 `root:<user group>`, no password; speech clients,
  key rings and models not yet) and CI test `Two_apps_on_one_server_reach_only_their_own_database_and_secrets` (5.5, partly): auditus and dictor with own OS users reach only their
  own DB by peer, cannot read the other's env file, registry lists both. **Open in 5.5:** a backup contains only the app's own key ring section; unregister one leaves the other running.
  Backup on Linux (CI run 50552251164 green): `LinuxBackupComposition`, `PgConnectionStyle.Linux` (pg_dump over the socket as `atrium_backup` by peer, no password),
  `UnixAclWriter` (admin 0700, key files 0600; this is the 5.2a gate, test `App_key_files_are_0600_in_a_0700_folder`), `FinalPath` via `/proc/self/fd`, `BackupService`
  no longer Windows-only. CI proves a verified `.atrbak` whose bytes do not contain the table name. `register-app` creates the backup folders (0750, `app-made` 0770).
  Restore, status and unregister-app on Linux (CI run 50561702009 green): restore loads the dump as `postgres` over the socket (`RestoreMode.Linux`, `pg_restore --role=app`, no
  restore role, no pg_hba change) with a CI round trip (backup, change rows, restore, old rows back, `_prerestore_` database kept); status probes the unix socket (public form for any
  user, exit 12 while no recovery key, exit 8 when stopped); unregister-app retains (rename + NOLOGIN) or deletes, rewrites hba/ident, removes the env file, the other app keeps
  working, pre-delete backup, backup folders stay. Reviews (security + architecture) started on these slices.
  Review fixes (CI 50562930154 green): restore now loads as the unprivileged `atrium_restore` role by peer (ident root to atrium_restore, member of the app role), so a dump
  cannot run code as postgres; env file written with CreateNew under a reparse-point check and recorded by exact path (`credentialsDir` holds the file path on Linux); unregister
  validates retained entries and writes the registry before the rename; app group must equal the OS user name; root/postgres refused; backups root 0711.
  **Known, not yet fixed (review):** move Linux compositions to `Platform/Linux/` and share one `LinuxHost` setup; split `RestoreMode`/`PgConnectionStyle` into strategies; restore of
  a backup found under `app-made` should need an explicit admin confirmation (recovery public key is world-readable in the registry); restored key-ring folders become root-owned;
  harden `atrium-backup.service` (NoNewPrivileges, ProtectHome, PrivateTmp); registry 0640; `install.sh` has no payload hash check.
  Compositions moved to `Platform/Linux/` with a shared `LinuxHost` (CI 50563455678). **5.5 done** (CI green after m88): `register-app --keyring-dir` on Linux creates the folder
  owned by the app user (0700), refuses overlaps with the env folder and other apps; CI test `Key_rings_are_private_per_app_and_each_backup_holds_only_its_own`: no cross read/list,
  both backups hold neither secret in clear text, unregistering one leaves the other's ring readable. Key-ring certificate files on Linux are not handled yet.
  **Speech on Linux (CI 50567813131 green):** `LinuxSpeechProvisioner` (system user `atrium-speech`, `speech/` folder root:atrium-speech 0750, admin token 0400 owned by the speech user because Stt
  refuses anything wider, client key file 0640, `speech.env` in the root-only admin folder, unit `atrium-speech.service`, health + 401 without key + version via admin token) is called by
  `LinuxEnsureService` when `<ProgramBase>/stt/Klacks.Stt` and `stt-version.txt` exist. CI builds the pinned Stt (`pins/stt.json`, commit checked) for linux-x64 and runs it as the speech user.
  Systemd unit lesson: `WorkingDirectory=` and `EnvironmentFile=` must not be quoted (systemd ignored the quoted env file; Stt then listened on 5000).
  Not yet: Stt in the Linux payload/`install.sh` (`stt/` + `stt-version.txt`), speech client keys per app on Linux (`register-app`), models install/remove, arm64 build.
  **Linux CLI now complete except the payload** (CI 50571066553 green): speech client key per app in the env file (hash only in `speech/clients`, 0640 root:atrium-speech; unregister drops the
  line), `atrium models` (needs in the registry, install through the speech service with `LinuxPortOwner` = `ss` + unit MainPID, remover stops the unit; no real model download in CI),
  `rotate-recovery-key` (console only; key shown once, status turns 12 to 0, key not in registry), `backup-target`, `remove` (exit 4 with apps, data kept by default, `--delete-data` drops only
  the `19/atrium` cluster after the marker check, the distribution `main` cluster is untouched). Bug found by the remove test and fixed: ensure after a keep-data removal had created a new
  installation id and refused the existing cluster; it now re-uses id, port, backup settings and recovery-key state from the removed registry.
  **Linux payload + end-to-end (CI 50572505693 green):** `scripts/save-atrium-payload-linux.sh <rid> <ver> <out>` builds tool + pinned Stt (commit-checked) + `install.sh`; install.sh copies `stt/` to
  `/usr/lib/atrium/stt`. CI job `linux-install` installs the payload on Ubuntu and drives the installed CLI: status, register-app, backup, restore (row count checked), unregister --delete-data, remove --delete-data;
  the arm64 payload is only built. Found and fixed on the way: status never asked the speech service (always "unhealthy"), and delete-data failed after a restore because the `_prerestore_` copy still depended on the role
  (also fixed for Windows).
  **Review items status 2026-12-20:** done: compositions in `Platform/Linux/`, `app-made` needs `--confirm-app-made`, backup unit hardened, payload checksum in `install.sh`. Open: restored key-ring folders become root-owned;
  `RestoreMode`/`PgConnectionStyle` are flags, not strategies; registry stays 0644 on purpose (apps read it, no secrets). Open on Linux otherwise: arm64 run proof, real model download, the Hostinger manual run (PC 1),
  rotate-recovery-key/backup-target/remove are done (see slice log above); `lock-probe` and the key helper do not exist on Linux (not needed).
- **Done P5:** CI `linux-elevated` and `linux-install` green; one manual run on the Hostinger runner via PC 1 (note result in the plan).

## P6 Docker (W9; size M) — tier D only

**Status 2026-12-22:** 6.1a (image + compose fragment), 6.1b (services start in CI job `docker`) and 6.1c (`atrium ensure` as the job `atrium-provision`) and 6.1d are built and proven in CI (run 51035949123). 6.1d (`register-app` in Docker: password roles, key-per-file secrets in the app's volume, CI step with two apps) is in place. The app's connection string carries `Require Auth=ScramSHA256`: the app must use Npgsql 10.0 or newer (the keyword is absent in the 9.0.0 connection string builder and present in 10.0.0; an older Npgsql rejects the string). 6.1e (`unregister-app` in Docker, keep data only; re-register attaches the retained database; `--delete-data` refused until the backup job exists) is written and covered by unit tests; its CI step has not run yet. Not built: speech client key, key ring and backup key in Docker, the backup job, the restore path unit (6.2) and the app compose CI run (6.3).

- **6.1** (M, D, **[SEC]**: secrets, mounts) `docker/Dockerfile` image `atrium` (tool + PG 19 client tools; speech runs from the Klacks.Stt image pinned by
  `pins/stt-version`, not from this image); `docker/compose.atrium.yaml` fragment: `atrium-postgres` (`POSTGRES_PASSWORD_FILE`), `atrium-speech`, one-shot
  `atrium-backup` (profile `backup`), one-shot `atrium-provision` (profile `provision`), one-shot `atrium-restore`; secrets `atrium-admin`,
  `atrium-backup`, `atrium-speech-admin`; volumes per §8.2; no published ports.
- **6.2** (S, D+L, **[SEC]**: path unit starts a job from app-written input) Host units shipped with the bundle: `atrium-backup.timer` → `docker compose run --rm atrium-backup`, `atrium-restore@<app>.path`
  watching the app's request volume → `atrium-restore --app <app>`.
- **6.3** (S, D) CI job `docker`: app compose `include:`s the fragment, init job `register-app` with `service_completed_successfully`;
  tests: isolation, backup, restore job **without** `atrium-admin` mounted (spec §10), registry volume read-only in the app.
- **Done P6:** CI `docker` green.

## P7 CogiArt.Common runtime client (W11, W7; size M + M) — **CogiArt.Common changes, not this repo**

Listed here for ordering; executed in CogiArt.Common (PC 2 builds the library), with its own plan refinement there.

- **7.1** (M, U in Common, [ARCH]) `CogiArt.Common.Api/Atrium/AtriumRegistryReader` (discovery: PG address, Stt URL, health, backup state, `pendingMajor`,
  `recoveryKey.state`), DTOs, pinned copy of `schema/*.json` + samples, guard test `Atrium_schema_copy_matches_pinned_commit` (fails when
  the copy differs from the Atrium commit named in `Atrium/ATRIUM_PIN`). Depends on Task 1.1 only.
- **7.2** (S, U in Common, [ARCH]) Speech in Atrium mode: no `InstallKey`, model list = installed models only, URL from registry (no 5095 default). Tests in Common.
- **7.3** (S, U in Common, [ARCH]) App notices: recovery key missing (button → keyhelper / documented command per platform), nightly stale (> 26 h), pending major.
- **7.4** (M, U+E in Common, **[SEC]**, R8) App-side restore (W7): maintenance mode → safety backup (app wrap + recovery public key) → decrypt with
  `Atrium__BackupKey` via `Atrium.Backup.Format` package (PC2-17) → `pg_restore -f -` with `DROP OWNED BY <role>` prefix → `psql
  --single-transaction` → row-count check block → migrations → leave maintenance. Tests: broken dump leaves DB unchanged; golden vectors
  from Task 4.3 decrypt in Common's CI; cannot read another app's backup folder.
- **Done P7:** Common CI green incl. golden vectors; security review of 7.4 done.

## P8 PostgreSQL major upgrade (W12; size L)

- **8.1** (S, U, [ARCH]) `pins/major-<n>-min-apps.json` format + schema; `AppEntry.AppVersion` updated by `register-app --app-version`. Tests:
  `All_apps_meet_minimum_runs`, `One_app_below_postpones_with_pendingMajor_never_error` (exit 0, registry lists apps below),
  `Retained_dbs_not_checked`.
- **8.2** (L, E+A+L, **[SEC]**: role export with SCRAM verifiers, admin credential) `upgrade-postgres --payload` steps 1-7 of §8.11 (pre-upgrade backups, `pg_dumpall --roles-only`, new cluster on temp port,
  dump/restore per app, verify, switch to recorded port, old cluster → `fallbackClusters`, disabled). Any failure before step 6 → new
  cluster deleted, old untouched. `drop-fallback --major <n>` (asks for confirmation, refuses current major).
- **8.3** (M, E+A+L) Rehearsal 19 → 19 test cluster (until PG 20 exists) with fault injection at step 5 → old cluster unchanged and serving (spec §10).
  CI x64, arm64, Linux.
- **8.4** (S, docs) **Release list (F1)**: every Atrium release that ships a new major adds `pins/major-<n>-min-apps.json`; the release checklist in
  `docs/release.md` (written in this task) requires all apps' CI to have passed on the new major for one release (Q2).

- **Done P8:** fault-injected rehearsal green on x64, arm64 and Linux; postponement path tested; `docs/release.md` merged.

## P9 Manual Auditus move (W13; size M)

- **9.1** (M, docs, [ARCH] for command correctness) `docs/guides/auditus-move-to-atrium.md`: the eight steps of §8.15 as copy-paste commands for the native Ubuntu server, plus the
  Windows test-machine variant; rollback section; "data written after switchover is lost" warning before step 5.
- **9.2** (M, L via PC 1, **[SEC]**: live-like credentials and age identity) Rehearsal on a **copy** (never the live server): Hostinger runner via PC 1 with an Auditus install from `server-setup.sh` and
  demo data; run all steps incl. rollback; record timings and row counts in the guide. PC 2 cannot run it.
- **9.3** (S, PC 1) Auditus setup stop on old structure: Auditus installer calls `atrium ensure --app-hint auditus` and maps exit 6 to the hint
  page → **Auditus change, PC 1**; this plan delivers only the detector (Task 1.10) and the guide link.

- **Done P9:** guide rehearsed end to end incl. rollback on a copy (timings recorded); no live server touched.

## P10 First consumer: Dictor (W14; size M + PC 1 work)

**Recommendation: Dictor first.** Its Windows installer does not exist yet (GAPS), so it is built against Atrium from day one instead
of being rebuilt, and live Auditus installations stay untouched until the move guide (P9) has been rehearsed. Auditus second, Ratio third.

- **10.1** (M, E+CI, **[SEC]**: recovery-key page, elevated Run lines) (Atrium) `installer/windows/Atrium.iss.inc`: Inno include with `[Files]` for the payload per RID, `[Run]` `atrium ensure
  --payload … --language {language} --recovery-key {interactive|defer}` then `register-app … --models parakeet-tdt-0.6b-v3-int8,ribbon-1-int8`,
  `[UninstallRun]` `unregister-app` with the "delete data?" page (default No), recovery-key wizard page (show once, type last group back,
  "as sensitive as a master password"), exit-code → message mapping (3, 4, 5, 6, 7, 8). Test: a sample `.iss` in CI compiled with ISCC
  (`windows-latest`) + silent install/uninstall of a dummy app service.
- **10.2** (S, CI) (Atrium) Release artifact `atrium-payload-<rid>.zip` + `Atrium.iss.inc` from CI (no tag without owner go).
- **10.3** (M, PC 1) (PC 1, Dictor repo) Dictor installer `#include`s `Atrium.iss.inc`, service account `NT SERVICE\CogiArtDictor`, reads
  secrets key-per-file; Dictor uses CogiArt.Common Atrium mode (P7). **Not done by PC 2**; hand-off note lists inputs.
- **Done P10:** Dictor installs on a clean Windows x64 VM/CI runner, dictates through AtriumSpeech, nightly backup present, app-side
  restore works, uninstall removes Atrium.

---

## Spec coverage (self-review)

| Spec | Task |
|---|---|
| §8.1 split, single-file per RID | 0.1, 0.4 |
| §8.2/8.2a names, display names | 0.3, 1.10 |
| §8.3 ports | 1.5 |
| §8.4 admin folder, initdb pwfile, hba, reparse | 1.4, 1.9 |
| §8.5 registry, lock, atomic write | 1.1-1.3 |
| §8.6 commands, exit codes, secrets out, logs, marker | 0.3, 0.5, 1.9-1.11, 2.3-2.6, 3.4, 4.4-4.7, 8.2 |
| §8.7 refcount, retained, re-attach | 2.4, 2.5 |
| §8.8 nightly task, app-side restore, Docker restore job | 4.5, 7.4, 6.2 |
| §8.9 speech | 3.1-3.4 |
| §8.10 format, wraps, F2, F3, keyhelper conditions, rotation, tool restore | 4.1-4.8 |
| §8.11 major upgrade, F1 | 8.1-8.3 |
| §8.12 thin installers | 10.1, 5.1, 6.1 |
| §8.13 coexistence, legacy detector, sign-in reservation | 1.9, 1.10, 0.3, 1.1 |
| §8.14 dev command | 2.6 |
| §8.15 Auditus move | 9.1-9.3 |
| §10 tests | named per task (E/A/L/D tiers) |
| W15 signing | outside this plan |
