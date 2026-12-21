# Knowledge hand-off for step 2 (Klacks.Atrium -> CogiArt.Atrium)

Prepared on PC 2 from super-repo origin/main 9bb76201; the super-repo and the DevKnowledge store were NOT touched. PC 1 copies the files over the entries and re-ingests (SourcePath unchanged: the folder atrium/ keeps its name; the file names carry no old name).

Tool: scripts/rename apply in a scratch git repo with all slots (Distill, Pennino, Regista, Giano, Klacks.Atrium) plus a hand pass for the lower-case forms the tool does not see (app ids, commands, service names). Residue 0 (tool) and no old name case-insensitively (git grep). No ormerly line was added: the only entry that may name the old words is the mapping entry.

| Entry (super-repo path) | SourcePath (old = new) | Changed lines |
|---|---|---|
| docs/knowledge/atrium/atrium-overview-2026-12-18.md | atrium/atrium-overview-2026-12-18.md = atrium/atrium-overview-2026-12-18.md | 56 of 232 lines (see the file) |
| docs/knowledge/atrium/atrium-p2-p4-state-2026-12-19.md | atrium/atrium-p2-p4-state-2026-12-19.md = atrium/atrium-p2-p4-state-2026-12-19.md | 8 of 70 lines (see the file) |

Review lines the tool flagged (partial product enumerations, 11 in the overview) were NOT changed: the entries are dated records of the three-app design of 2026-12-18 (Auditus, Dictor, Ratio); Ianus was not part of them.
Left unchanged on purpose: Klacks.Stt, KlacksPostgres, KlacksStt (Klacks product services), Klacks.Api release names.
