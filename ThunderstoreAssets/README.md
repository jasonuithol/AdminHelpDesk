# HelpDesk

Allows server admins and hosts to bypass Valheim's command permission restrictions, enabling access to cheat/server-only/network-only console commands without enabling global cheat mode.

## Core Feature: Override System

Four independent toggles that each bypass a specific gate-check on commands:

| Toggle | What it bypasses |
|---|---|
| `cheats` | Commands that require cheat mode |
| `server` | Commands that require running server-side |
| `network` | Commands that require an active network |
| `secret` | Commands that are hidden from listings |

All can be toggled via the `flags` console command:

- `flags` — Show current override status
- `flags cheats` — Toggle cheats override
- `flags server` — Toggle server override
- `flags network` — Toggle network override
- `flags secret` — Toggle secret override
- `flags all` — Toggle all overrides at once
- `flags off` / `flags reset` — Disable all overrides

## Enhanced `help` Command

Overrides the default help display to show:

- All commands (including normally hidden ones)
- Per-command permission tags (cheat, server, network, remote, secret)
- Color-coded status showing exactly which requirements are met or blocking access

## `mods` Command

Lists loaded BepInEx mods. When connected to a server, also fetches and displays the server's mod list. If other connected clients have AdminCheats installed, their mod lists are shown too.

## Diagnostic Output

When a command fails, a detailed breakdown is printed showing the real state vs. required state for every relevant flag — useful for debugging why a command isn't working.
