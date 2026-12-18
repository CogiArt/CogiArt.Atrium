# Klacks.Atrium

Atrium is the shared base of Distill, Pennino and Regista: one PostgreSQL and one Klacks.Stt per machine or server, on Windows,
Linux and in Docker alike. Each app gets its own database and its own restricted role, created when the app is installed; the
app never sees the administrator credential. Atrium backs up every app database separately each night and before every upgrade.

Klacks itself does not use Atrium.

Status: design. The specification is being written; no code yet.

License: AGPL-3.0-only (see `LICENSE`).
