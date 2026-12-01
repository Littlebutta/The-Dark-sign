# boss-starts-1201 (content 1.0.863, main 4bdabbb), read-only dumps, 2026-12-01

- `*-863-events.txt`: every event and instruction (bank[id] and int32 args + hex) of the built event scripts m45_00, m38_12, m38_14, m11_72, m45_04, common and common_func. Made with EvTool dump, the same format as m11_70-851-events.txt.
- `tae-<ER chr>-<DS3 chr>-<name>.txt`: every TAE animation of the ported anibnd (header with ImportsHKX / source ID, every event with type, start..end and raw params; SpEffect events decoded). Made with TaeList "all".
  - Characters: c7129 Yhorm (c5260), c7112 Corrupted Gundyr (c5110), c7107 Nameless King (c5010), c7111 King of the Storm (c5030), c7131 Soul of Cinder (c5280), c7086 Abyss Watcher (c3040), c7025 Lothric Knight (c1280).
  - **Halflight / Spear of the Church:** no ported anibnd. Neither is in enemy-port.tsv or as a "chr" row of darksign_chr_map.tsv. They are human (c0000) NPCs that play Elden Ring's player animations.
- `darksign_chr_map.tsv`, `enemy-port.tsv`: copies of the built tables.
