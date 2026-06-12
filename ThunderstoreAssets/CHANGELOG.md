# HelpDesk Changelog

## 1.0.2

- Updated BepInEx dependency to 5.4.2333

## 1.0.1

- Added categories to Thunderstore listing

## 1.0.0

- `flags` command to toggle permission overrides (cheats, server, network, secret) with color-coded status display
- Enhanced `help` command showing all commands with per-command permission tags and color-coded access status
- `mods` command listing loaded BepInEx mods on client and server — fetches server mod list and other connected clients via RPC
- `ping` command measuring round-trip time to all connected clients
- Diagnostic output on command validation failures showing real vs. required state for every flag
