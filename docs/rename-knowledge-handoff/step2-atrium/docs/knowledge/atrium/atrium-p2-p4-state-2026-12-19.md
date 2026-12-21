# Atrium: Stand P2–P4, Verträge und Owner-Entscheide (2026-12-19)

Ergänzt `atrium-overview-2026-12-18.md`. Gebaut von der Atrium-Session auf PC 2 (Repo CogiArt.Atrium, Stand cf760e8 bis de4f9cf und
weiter), geführt und real geprüft von PC 1. Alle Aussagen unten sind in CI oder im Versuch auf PC 1 belegt, ausser wo "unsicher" steht.

## Fertig und belegt

- **P2** (Apps anmelden): `register-app`, `unregister-app` (Daten bleiben standardmässig: Rolle NOLOGIN, DB wird `<db>_retained_<yyyymmdd>`),
  `remove` (Exit 4 solange Apps angemeldet sind), `dev-provision` (nur Debug-Builds; verweigert, wenn Rolle oder DB gleichen Namens
  existiert und nicht von dev-provision angelegt wurde, getaggt per COMMENT `atrium_dev_provision`).
- **P3** (Sprache): Klacks.Stt 1.3.0 (Commit ac5a352) selbstenthalten im Payload; Dienst `AtriumSpeech` als `NT SERVICE\AtriumSpeech`
  auf `127.0.0.1:5575..5579`. Admin-Token und Clientliste in `C:\ProgramData\Atrium\speech\` (nichts für Users). `register-app` schreibt
  `Speech__ApiKey` und `Speech__LocalSttUrl` ins Secrets-Verzeichnis der App; `speech\clients` enthält nur den SHA-256. App-IDs mit
  `_` werden mit Exit 2 abgewiesen (Stt-Namensregel `^[a-z][a-z0-9]{1,31}$`, eine schlechte Zeile leert dort die ganze Clientliste:
  Stt-Backlog 1.3.1, die Zeile überspringen und loggen).
- **Modelle (3.4):** `register-app --models a,b` lädt die ausdrückliche Liste; ohne `--models` wird nichts geladen und eine angemeldete App
  behält ihre Bedarfe. `--no-model-download` nur notieren. Bekannte Ids: `parakeet-tdt-0.6b-v3-int8`, `ribbon-1-int8`, `supertonic-3-int8`.
  Dictor-Installer: `--models parakeet-tdt-0.6b-v3-int8,supertonic-3-int8`. Fehlgeschlagener Download nach festgeschriebener Anmeldung:
  **Exit 11**, App bleibt angemeldet. `atrium models add|remove --app --model`. `unregister-app` löscht keine Modelle.
- **Version:** kommt aus dem Tag `vX.Y.Z` auf CogiArt.Atrium (CI), nur aufwärts; ungetaggte Builds bleiben 0.1.0 mit `channel: dev`.
  Ein älteres Payload ändert nichts (Exit 0, "kept newer Atrium"). App-Installer bündeln ein Payload mindestens so neu wie ihr Pin und
  rufen `register-app --atrium-min-version X.Y.Z` (zu alt: Exit 11 `AtriumTooOld` laut Plan; **unsicher**, ob die Zahl mit 3.4 kollidiert).
- **P4** (Backup/Restore): Format `Atrium.Backup.Format` (.atrbak, AES-256-GCM in Abschnitten, Schlüssel-Wraps Maschine/Recovery/App,
  Golden-Datei plattformübergreifend gelesen). `atrium backup`, nächtliche Aufgabe `\Atrium\Nightly backup` (SYSTEM, 02:30 plus bis
  30 min Zufall, Nachholen), Aufbewahrung 14 Tage (die neueste Sicherung wird nie gelöscht, ebensowenig ein pre-upgrade/pre-delete der
  letzten 24 h, ein gescheiterter Lauf löscht nie ältere), `atrium restore` (Schlüsselprüfung zuerst, Exit 9; Zeilenzahl-Vergleich,
  Exit 10; Tausch per Rename, alte DB als `_prerestore_<ts>`), automatische pre-delete-Sicherung vor `unregister-app` (4.6a),
  Recovery-Key (`ensure --recovery-key interactive|defer`, `rotate-recovery-key`, 14 Gruppen zu 4 Zeichen, die letzte ist die Prüfgruppe),
  zweites Sicherungsziel `atrium backup-target` (4.9). Aus dem Kopf einer .atrbak wird nie etwas entschieden (Ordnername, Register und
  Dateiname entscheiden): der Kopf ist als Ganzes nicht beglaubigt.
- **Status:** `atrium status --json` zeigt Postgres, `speech` (Zustand, Port, Version, Modelle ohne Pfad) und den Recovery-Key.
  **Exit 12**, solange kein Recovery-Key existiert und sonst alles gesund ist; Exit 8 (nicht gesund) hat Vorrang. Wer einen
  Status-Exit ungleich 0 als "kaputt" liest, muss 12 akzeptieren oder das JSON lesen.

## Entscheide des Owner-Vertreters (PC-1-Lead, Nachtvollmacht, vom Owner überprüfbar)

(a) Recovery-Key darf bei stiller Installation aufgeschoben werden, `status` warnt bis er existiert. (b) Atrium speichert den Schlüssel
nie; ohne ihn kein Restore auf einem anderen Rechner, das muss im Schlüsselfenster und README stehen. (c) Ein zweites Ziel ist nötig
(Sicherungen nur auf derselben Platte überstehen keinen Plattenausfall), als eigene Aufgabe 4.9 direkt nach dem Kern. (d) Das NuGet-Paket
wird gebaut, aber nichts veröffentlicht ohne ausdrückliches Owner-Ja. (e) Aufbewahrung 14 Tage, 02:30.

## Reale Prüfungen auf PC 1 (Surface arm64, Versuchsinstallation mit Dictor auf Port 5197)

- Unregister/Re-Register (Payload 4a2e0da): 48 PASS, 0 FAIL. Dieselbe DB-OID kommt zurück, BackupKey byte-gleich, Dictor sieht seine alten Daten.
- Sprache (Payload 193c9d5): 85 PASS, 0 FAIL. Atrium-eigenes Stt auf 5575, nur Loopback, ohne Key 401; Client-Key listet Parakeet als
  installiert, kann aber kein Modell installieren (401); Transkription eines deutschen Testsatzes korrekt. Hand-kopiertes Parakeet
  (vollständig nur mit `bpe.vocab`) wird erkannt. Ein erster Lauf scheiterte an einer falschen Annahme des Testskripts (kein `stt`-Block im
  Status zu dieser Zeit), nicht an Atrium.
- **Noch ungeprüft auf echtem Gerät:** Schlüsselfenster (4.8) und URL-Schema, Deinstallieren-Klick (UAC-Neustart, Exit-4-Meldung),
  Nachtaufgabe und Recovery-Key auf der Versuchsinstallation, Linux (P5), Gemeinsame Bibliothek (P7).

## Nachtrag 2026-12-20 (Stand Ende der Nacht)

- **Linux (P5) gebaut und in CI mit echtem Ubuntu + PGDG 19 geprüft:** ensure, register-app (Betriebssystem-Benutzer pro App, Rolle ohne Passwort,
  Peer-Zeile, Env-Datei 0640), backup, restore (als Rolle atrium_restore, nicht als postgres), status, unregister-app, models, Sprachdienst
  `atrium-speech.service`, rotate-recovery-key, backup-target, remove, Installationsskript mit Prüfsumme, Job `linux-install` über die installierte CLI.
  Unquoted `WorkingDirectory=`/`EnvironmentFile=` in systemd-Units (Anführungszeichen werden nicht entfernt).
- **Neuer Exit-Code 13 `AtriumTooOld`** (`register-app --atrium-min-version X.Y.Z`); 11 bleibt "Modelle nicht installiert".
  Exit 6 bei Linux-ensure mit `--app-hint auditus`, solange `/etc/auditus` existiert (`--allow-legacy-auditus` hebt es auf).
- **Version/Release (2.7):** `payload.json` trägt `channel` dev|release; ein Release-Payload verweigert eine intakte installierte Kopie derselben Version mit anderen
  Dateien und repariert eine beschädigte. `release.yml` baut vier Payloads (win-x64/arm64 zip, linux-x64/arm64 tar.gz+sha256) und erzeugt nur einen
  Draft; kein Tag, keine Veröffentlichung, Windows unsigniert.
- **Windows-Installer-Baustein** `installer/windows/Atrium.iss.inc`: still installiert/deinstalliert in CI (`inno-silent`); ungeprüft sind
  interaktive Schlüsselabfrage, Daten-löschen-Ja, Modell-Download, arm64. Schlüsselfenster löscht den Schlüssel nach 3 Minuten Leerlauf und ist von der
  Bildschirmaufnahme ausgenommen (Fenster selbst ungetestet).
- **Docker (P6):** 6.1a/6.1b gebaut (Compose startet in CI: postgres:19 + Stt-Container, Stt-Schlüsseldatei 0400 mit uid 1654); Docker-Modus des Werkzeugs entworfen, nicht gebaut.
- **Gemeinsame Bibliothek (P7):** Lesebaustein vorbereitet in `C:\Repos\CogiArt.Common-atrium`, lokal, nicht gepusht (wartet auf das Ja des Owners).
- **Auditus-Umzug (P9):** Planungsdokument in CogiArt.Atrium (`docs/guides/auditus-move-to-atrium-design.md`); Linux `register-app --database` und der Legacy-Detektor gebaut;
  offen: Entscheid Modelle kopieren oder neu laden, Klartext-Dump laden, Platzprüfung.
- Handtests für den Owner: `docs/owner-manual-tests.md` in CogiArt.Atrium; Morgenübersicht `docs/morning-report-2026-12-20.md`.
