# Speech client keys in the Docker flavour (draft, not built)

Status 2026-12-23: proposal for a decision. Nothing of this exists in code.

## Today

- `atrium-speech` runs the pinned speech image with `Stt__ApiKeyFile` (admin key, secret `atrium-speech-admin`) and its model
  volume. It has no client key file, so no app has a key of its own.
- The registry written by `ensure` in Docker has no speech section; `register-app` writes no speech values and refuses `--models`.
- The speech service supports `Stt__ClientKeyFile` (one line `<app> <sha256-hex>` per app) and reads it again at intervals while
  running, so a new line needs no restart (read from `ClientKeyStore.cs` at the pinned commit).

## Compose change (fragment)

```yaml
  atrium-provision:
    volumes:
      - atrium-speech-clients:/atrium/data/speech      # the tool already keeps the client list in <data>/speech/clients

  atrium-speech:
    environment:
      Stt__ApiKeyFile: /run/secrets/atrium-speech-admin
      Stt__ClientKeyFile: /atrium/speech-clients/clients
    volumes:
      - atrium-stt-models:/models
      - atrium-speech-clients:/atrium/speech-clients:ro

volumes:
  atrium-speech-clients:
```

- A volume of its own and the whole folder, not a single file: the tool replaces the list by rename, and a single-file mount would
  keep showing the old file. The data volume is not mounted into the speech container, so it never sees backups.
- The job writes the list as owner uid 1654 (the user of the speech image), mode 0400, and reads it without a lock.
- Apps do not mount this volume.

## Tool change

- `ensure` (Docker) writes the registry speech section: URL `http://atrium-speech:8000/`, version from `pins/stt.json`. This needs a schema change: the
  registry schema accepts only `http://127.0.0.1:<port>/` as speech URL, so the pattern has to allow the Docker service name, and
  the tool's validator and apps that check the schema must follow.
- `register-app` sets the client line and writes `Speech__ApiKey` and `Speech__LocalSttUrl` into the app's secrets volume, keeping
  a key that still matches (same rule as on Windows and Linux). App ids with `_` are refused.
- `unregister-app` removes the line and the two files.
- `status` and `models` stay refused in Docker.

## What an app compose has to change

- Nothing for the key itself: it arrives in the secrets volume the app already mounts.
- The app must reach `atrium-speech` on the network `atrium` (it already does for PostgreSQL).
- The app reads `Speech__ApiKey` and `Speech__LocalSttUrl` from its key-per-file folder.

## Existing installations

No version has been released, so there is no migration. A test setup takes the new fragment, runs `ensure` once and lets each app
run `register-app` again; database passwords are kept.

## Open decisions

1. **Models.** A key without an installed model transcribes nothing. Apps get no admin key, so the job would have to install
   models: `register-app --models` with the secret `atrium-speech-admin` also mounted into `atrium-provision`. This gives the job
   one more secret. Recommendation: yes, only the job, never an app.
2. **Rate and resource limits** between apps sharing one speech service are not covered here.

## Proof needed when built

CI job `docker`: two apps registered; each key transcribes or lists models over the compose network, a wrong key is refused, the
key of an unregistered app is refused after the reload interval, and no key appears in the registry or the job output.
