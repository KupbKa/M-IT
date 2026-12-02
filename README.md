# M&IT — Menu & Inventory Trofimov

A lightweight, fast, unified UI replacement for SPT 4.x built for instant navigation without vanilla menu delays.

## Key Features
- **Unified Menu:** Instant switching between Character, Stash, Quests, Traders, Flea Market, Weapon Presets, Hideout, Messages, and Settings.
- **Fast Stash & Inventory:** Drag-and-drop, multi-select, quick move/equip, folding, ammo packing/unpacking, and sorting table.
- **In-Raid HUD & Inventory:** Clean minimal HUD (body health bars with original effect icons, quickslots, fire mode, extracts) and fast in-raid inventory.
- **Co-op Friendly:** Works with Fika (raid list, host/join controls, status display).
- **Bilingual (EN / RU):** Automatic or manual switching between English and Russian using original game localization.

## Installation
1. Download the release archive.
2. Extract `BepInEx` into your SPT root folder (`BepInEx/plugins/M&IT.dll`).
3. Launch the game.

## Building from Source
1. Open `FastMenu.csproj` (targets .NET / SPT 4.x references in `EscapeFromTarkov_Data/Managed` and `BepInEx`).
2. Run:
   ```bash
   dotnet build FastMenu.csproj -c Release
   ```
