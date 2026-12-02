# M&IT — Menu & Inventory Trofimov

**M&IT** is a fast, lightweight, unified UI overhaul for **SPT 4.x** built to replace slow vanilla menu transitions with an instant, single-window interface.

![Character & Stash](screenshots/01_character_stash.png)

- **Click Any Empty Slot to Buy:** Click an empty equipment slot on your character to instantly browse and buy compatible gear from traders or the Flea Market.
- **Pre-Raid Missing Gear Warnings:** Smart warnings alert you if you're missing ammo, mags, meds, armor, or insurance — click any warning to restock or fix it immediately.
- **One-Click Loadout Tools:**
  - **Quick Equip:** Automatically equips the best available gear from your stash.
  - **Last Raid Gear:** Re-equips your exact loadout from the previous raid.
  - **Quest Gear:** Suggests and equips/assembles the required weapons and gear for active quests.
  - **Dump to Stash:** Unloads everything from your rig, pockets, and backpack straight into your stash in one click.

## Key Features

- **Unified Main Menu:** Instant switching between **Character & Stash**, **Quests**, **Traders**, **Flea Market**, **Weapon Builds**, **Hideout**, **Messages**, **Sorting Table**, and **Settings** — with zero loading screens between tabs.
- **Fast Stash & Inventory Management:**
  - Drag-and-drop, multi-select (`Shift + LMB` / box select), quick move (`Ctrl + LMB`), quick equip (`Alt + LMB`), middle-click folding/examining/unpacking, and recursive search inside containers/bags.
  - One-click **Sell Junk**, **Sort**, **Gear Presets**, **Insurance**, and **Repair**.
- **Co-op Ready (Fika):** Built-in raid lobby browser, host/join controls, and squad status indicators.
- **Bilingual (EN / RU):** Instant language switching in Settings using original game localization.

## Screenshots

### Quests
![Quests](screenshots/02_quests.png)

- **Instant Quests (Eliminates 20+ Second Lag with Many Traders!):** Accepting and completing quests executes directly via `QuestController` without reloading heavy vanilla trader screens, portraits, or animations — **instant response even with lots of modded traders**.
- **All Traders in One Place:** View **All Quests** together or filter by any trader (including custom traders) from the left column.
- **One-Click "COMPLETE ALL":** Automatically hands over matching items from your stash and completes every ready quest at once (with quest sound throttling).
- **Claim Rewards Directly in Quests:** Completed quests with unclaimed rewards are highlighted — claim items right inside the Quests tab by **left-clicking**, **dragging & dropping** into your stash, or clicking **RECEIVE ALL** (without even opening Messages).
- **Drag-and-Drop Handover & Smart Search:** Drag items onto the quest panel to turn them in; color-coded statuses (**green** = ready to turn in, **gold** = handover items in stash); instant search by name, location, or objective + **TASKS** filter.

### Traders
![Traders](screenshots/03_traders.png)

- **All Traders in One View (Custom Trader Support):** Browse any trader (including modded traders) or view **All Traders** together with live Loyalty Level, Reputation, and Money Spent stats, instant search, and category filters.
- **Drag-and-Drop Buying & Barters:** Drag items from a trader directly into any stash cell, click to buy with custom quantity, or auto-fill barter requirements from your stash.
- **Instant Selling & Best Price:** While in the Traders tab, your stash displays live sell prices (or the **best offer across all traders** in All Traders mode). Sell single items or selected groups via `Ctrl + LMB`, drag-and-drop, or one-click **Sell Junk** (mark items with `F`).

### Flea Market
![Flea Market](screenshots/04_flea_market.png)

- **Fast Browsing & Filters:** Full category tree, instant search, **Armor Class (`CL.1`–`CL.6`)** filter, and one-click **Linked / Required / Filter by Item** search from any item's context menu.
- **Quick Buy & Listing:** Buy offers directly into your stash or list items with live fee calculation.
- **Auto-Undercut & Smart Queueing:** Instant-list items at **min Flea price −1 ₽**, or enable the **Flea** toggle next to **Sell Junk** to list all junk-marked items at min price −1 ₽ with **automatic background queueing** when offer slots are full, plus one-click **Collect All** for sold items.

### Weapon Builds (3D)
![Weapon Builds](screenshots/05_weapon_builds.png)

- **Interactive 3D Preview & Fullscreen Inspect:** Rotate, zoom, and inspect your weapon build in real time (plus fullscreen 3D inspection).
- **Guided 3D Build Mode:** Step-by-step slot-by-slot part picking (**Back / Next** through every available slot) with live weapon stat updates.
- **Presets & Search:** Browse **My Builds** and **All Weapons**, save custom builds, and filter parts instantly.
- **Price Comparison & One-Click Assemble / Buy:** Automatically compares part prices across traders and the Flea Market, and lets you **Assemble / Buy Missing Parts** in one click.

### Hideout
![Hideout](screenshots/06_hideout.png)

- **Instant Zone & Craft Management:** View all Hideout stations, upgrade requirements, and active crafts in one clean list with `READY` / `MAX` status indicators.
- **Live Timers & Resource Tracking:** Real-time craft countdowns, **Water Collector** pause/resume timer when swapping filters, **Air Filter**, **Bitcoin Farm** collection, and **Scav Case** rewards.
- **First-Person Hideout Mode:** One-click **Enter Hideout** to walk into your Hideout for Shooting Range & Gym access.

### Settings
![Settings](screenshots/07_settings.png)

- **All-in-One Settings Tabs:** **All Settings** (Game, Graphics, Sound, Display/Resolution, Audio/Mic), **Controls** (full key & axis rebinding), **PostFX & 3D Color Grading** (Brightness / Contrast / Gamma), **Mods**, and **Info**.
- **Independent Menu & In-Raid UI Toggles:** Enable or disable the **Custom Menu** and **In-Raid UI** separately right in the **Mods** tab (or via `F12`).
- **Live Search & Language Switch:** Filter settings in real time and switch between **EN / RU** instantly without restarting.

### In-Raid Inventory
![In-Raid Inventory](screenshots/08_inraid_inventory.png)

- **Instant Tab Inventory:** Opens immediately over the raid view with zero screen freeze.
- **Full Gear & Container Management:** Equipment slots, pockets, rig, backpack, and secure container grids with fast drag-and-drop and quick actions.
- **Transparent 3D Character Inspect & Quick Toggles:** Inspect your PMC in 3D right over the raid background, and toggle **QSL** (Quick Slots), **TASKS**, and **HP HUD** directly from the header.

### In-Raid Looting
![In-Raid Looting](screenshots/09_inraid_looting.png)

- **Minimalist Raid HUD:** Top-left paper-doll limb health HUD with original EFT status effect icons, compact stamina/speed bars, quick-slots bar (`1`–`3`, `V`, `4`–`0`), fire mode toast, and extracts/tasks overlays.
- **Smart Looting Prompt & Perception Dot:** Displays live Flea Market price-per-slot on loose loot, plus a Perception-scaled proximity interaction dot for ground items.
- **Grenade & Magazine Scroll Selectors:** Hold `G` + scroll to pick a grenade, or hold `R` (without `Shift`) + scroll to pick a spare magazine; hold `Shift + R` to pack/unpack magazines while walking.

## Feedback & Bug Reports

This mod is actively maintained and updated. If you notice any bugs, UI glitches, or have feature requests, please leave a comment or open an Issue (screenshots and `BepInEx/LogOutput.log` are always helpful). Every report is read and fixed as quickly as possible!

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
