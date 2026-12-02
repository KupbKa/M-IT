# M&IT — Menu & Inventory Trofimov

**M&IT** is a fast, lightweight, unified UI overhaul for **SPT 4.x** built to replace slow vanilla menu transitions with an instant, single-window interface.

![Character & Stash](screenshots/01_character_stash.png)

## Key Features

- **Unified Main Menu:** Instant switching between **Character & Stash**, **Quests**, **Traders**, **Flea Market**, **Weapon Builds**, **Hideout**, **Messages**, **Sorting Table**, and **Settings** — with zero loading screens between tabs.
- **Fast Stash & Inventory Management:**
  - Drag-and-drop, multi-select (`Shift + LMB` / box select), quick move (`Ctrl + LMB`), quick equip (`Alt + LMB`), middle-click folding/examining/unpacking.
  - One-click **Sell Junk**, **Sort**, **Quick Equip**, **Last Raid Gear**, **Gear Presets**, **Quest Gear**, **Insurance**, and **Repair**.
- **Weapon Builds & Modding:** Interactive 3D weapon preview with slot-by-slot part picking, price comparison across traders/flea, and instant **Assemble / Buy**.
- **Hideout & Flea Market:** Fast craft & upgrade management (with craft timers, water/air filter tracking, BTC farm, Scav Case) and instant Flea Market search/filtering.
- **Clean In-Raid HUD & Inventory:**
  - Transparent paper-doll body health HUD in the top-left corner with original EFT effect icons (bleedings, fractures, pain, stims).
  - Stamina/speed bars, quickslots (`1`–`3`, `V`, `4`–`0`), fire mode toast, interaction prompt, extracts list, and fast in-raid Tab inventory.
- **Co-op Ready (Fika):** Built-in raid lobby browser, host/join controls, and squad status indicators.
- **Bilingual (EN / RU):** Instant language switching in Settings using original game localization.

## Screenshots

### Quests
![Quests](screenshots/02_quests.png)

### Traders
![Traders](screenshots/03_traders.png)

### Flea Market
![Flea Market](screenshots/04_flea_market.png)

### Weapon Builds (3D)
![Weapon Builds](screenshots/05_weapon_builds.png)

### Hideout
![Hideout](screenshots/06_hideout.png)

### Settings
![Settings](screenshots/07_settings.png)

### In-Raid Inventory
![In-Raid Inventory](screenshots/08_inraid_inventory.png)

### In-Raid Looting
![In-Raid Looting](screenshots/09_inraid_looting.png)

## Installation

1. Download the release archive.
2. Extract `BepInEx` into your SPT root folder (`SPT/BepInEx/plugins/M&IT.dll`).
3. Launch the game.

## Building from Source

1. Open `FastMenu.csproj` (targets SPT 4.x references in `EscapeFromTarkov_Data/Managed` and `BepInEx`).
2. Run:
   ```bash
   dotnet build FastMenu.csproj -c Release
   ```
