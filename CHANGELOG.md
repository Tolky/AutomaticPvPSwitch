# Changelog

## 1.1.0

First public release.

- Automatic switch to a saved PvP build when entering PvP combat, detected from the `Buff_InCombat_PvPVampire` debuff.
- Manual `.pvp` / `.pve` build saving and switching, with a 10s cooldown between manual switches.
- Per-player auto-switch toggle (`.pvp enable` / `.pvp disable`) and a server-wide admin toggle (`.pvpswitch`).
- Admin commands to reset all builds or a single player's builds.
- Forgotten school abilities (including Veils) are skipped instead of being re-equipped.
