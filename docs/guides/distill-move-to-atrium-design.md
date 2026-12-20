# Moving Distill onto Atrium (Linux, native): design and plan

Status 2026-12-20: PLAN ONLY (phase P9, task 9.1/9.2 design). Written from the spec section 8.15 and from what the Atrium tool does today. Nothing here was run, the
Distill server and repo were not touched, and nobody has read Distill's real files for this: every statement about the Distill server below is the spec's
description (`server-setup.sh`, `distill-api`, `distill-stt`, `19/main`, peer auth, Caddy on a unix socket) and has to be checked in step 0.

Source of truth for the final guide: this file becomes `docs/guides/distill-move-to-atrium.md` after the rehearsal, with timings and row counts.

Owner decision open: copy models vs re-download (P9-c/d parked until then).

## What stays and what moves

| Thing | Today (per spec) | After |
|---|---|---|
| PostgreSQL | cluster `19/main`, DB and role `distill`, peer, no TCP | Atrium cluster `19/atrium` (port from 5580), DB and role `distill`, peer through the Atrium map |
| Speech | `distill-stt` | `atrium-speech.service` with a per-app client key; models re-installed |
| App | `distill-api`, `/etc/distill/distill.env`, key ring `/var/lib/distill/keyring` | same unit and key ring, env connection string and speech settings changed |
| Front | Caddy on `/run/distill/api.sock` | untouched |
| Backups | `distill-backup.timer` (age) | Atrium nightly (`.atrbak`); age backups kept for the pre-Atrium state |

## What Atrium must offer that is missing today (found by reading the tool)

1. ~~`register-app --database <name>` on Linux~~ **done 2026-12-20** (`LinuxRegisterAppRequest.Database`; CI test `An_app_can_be_registered_with_another_database_name_and_that_name_cannot_change`; the name cannot change afterwards).
2. ~~Legacy detector on Linux~~ **done 2026-12-20**: the detector existed (`/etc/distill`) but Linux `ensure` ignored its options. It now refuses `--app-hint distill` with exit 6 while `/etc/distill` exists, unless `--allow-legacy-distill` is passed (unit-tested through `LegacyDistillGuard`). Only the folder `/etc/distill` counts on Linux, not the units; check in step 0 that the real server has it.
3. **Loading a plain dump into an Atrium database.** Atrium restores only its own `.atrbak`. The old `distill-backup pre-deploy` produces an age-encrypted
   dump. The guide uses plain commands (`age -d`, `pg_restore`/`psql` as `postgres` into the Atrium socket, ownership to role `distill`); no new
   Atrium command is needed if the guide's commands are rehearsed, but this is the riskiest manual step (owner of objects, extensions, large objects).
4. **Models without a download.** `atrium models add` downloads. Distill's models live in `/var/lib/distill-stt`; either accept the download once (hundreds of MB) or
   add a documented copy into `stt-models/` with the right owner (`atrium-speech`) and a `status` check. Decision needed from the owner.
5. **Port collision check.** The Atrium speech port is 5575 and the old `distill-stt` may already use it. `ensure` reports exit 7 on a collision, but the guide must say
   how to move the old one aside (stop it first) or pick the other port by hand. Check in step 0.
6. **A restore check against the real data size.** Atrium's restore needs free disk for the copy `<db>_restore` plus the safety backup: at least 3 times the DB size
   (the spec says so in step 1); the tool does not check it. Add a disk check or keep it as a guide step.

## Plan (steps with rollback)

0. **Read, do not change.** Version of Distill, DB size, free disk, who owns `/var/lib/distill/keyring`, the OS user and group names of `distill-api` (must be
   one user with a group of the same name, or `register-app` refuses), ports in use (`ss -ltnp`), RAM (two PostgreSQL clusters and two speech services run side by side
   for a while), the speech port of `distill-stt`, the age identity location. Output: a one-page inventory, signed off by the owner.
1. **Pre-conditions.** Age identity confirmed in the password manager; an off-server copy of `distill-backup pre-deploy` decrypted once as a test.
2. **Install Atrium beside it.** Linux payload, `sudo sh install.sh`. Nothing of Distill changes. Check: `atrium status`, `pg_lsclusters` shows `main` and `atrium`.
3. **Rehearsal copy.** `register-app --app distill --database distill_copy` (after slice 1), restore the dump into `distill_copy`, compare row counts per table and the
   migration history, start a second API instance against the copy on its own socket, health + login + one read. Caddy untouched.
4. **Switchover window** (announce before: data written after this point is lost on rollback). Stop `distill-api`, final `distill-backup pre-deploy`, `register-app --app distill`,
   load the final dump, verify as in 3, change only the connection string and speech settings in `distill.env` (copy kept as `distill.env.pre-atrium`), start `distill-api`, smoke test.
5. **Stop, do not delete:** `postgresql@19-main`, `distill-stt`, `distill-backup.timer`. Atrium's nightly backup starts that night; run one by hand now and test-restore it
   into a throwaway database.
6. **Rollback** (any time before step 7): stop `distill-api`, restore `distill.env.pre-atrium`, start `postgresql@19-main`, `distill-stt`, the timer, start `distill-api`.
7. **Cleanup only after owner approval and 14 green Atrium nightlies:** drop `distill_copy`, remove `19/main` (after a last age backup), remove `distill-stt` and the old timer.

## Risks

- Data written between the final dump and a rollback is lost (said before step 4, exported by hand if it matters).
- Object ownership and extensions in the restored dump differ from what the Atrium role expects; found only in the rehearsal, so the rehearsal on a copy is mandatory.
- The speech client key changes; the old key stays valid until `distill-stt` is stopped. A mixed state (API on the new key, old service stopped) must be smoke-tested.
- Two clusters and two speech services together may not fit into the server's RAM; step 0 decides whether the copy is made with the old services stopped.
- A forgotten age identity makes the old backups useless; step 1 blocks on it.
- The Atrium Linux code has run only on CI (ubuntu-latest) so far, never on a real server or arm64 machine: the rehearsal is also the first real-hardware test of the Linux side.

## Dry run on a throwaway VM (no live server)

1. A fresh Ubuntu 24.04 VM (Hostinger runner via PC 1, or a local VM) with `server-setup.sh` from the Distill repo, demo data, and one `distill-backup` run: this is a copy of the
   old structure, not the live one.
2. Run steps 0-7 including a rollback, record timings, row counts and every deviation from the commands above.
3. Repeat once from the rollback state to prove it is repeatable. Only then write the final guide.
Needs from PC 1/owner: the Distill repo's `server-setup.sh` and a VM; neither is touched by this session.

## Slices to build before the rehearsal (Atrium side)

| Slice | Content | Test |
|---|---|---|
| P9-a | `register-app --database` on Linux (done) | `linux-elevated`: second database name, peer works, unregister drops it |
| P9-b | Linux `ensure` honours the legacy-Distill guard, exit 6 (done) | unit test |
| P9-c | free-disk check for restore and rehearsal (3x DB size) | unit test |
| P9-d | optional: model copy instead of download, or a documented step | decision first |
