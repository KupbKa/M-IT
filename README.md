# M&IT — Menu & Inventory Trofimov

**M&IT** is a fast, lightweight, unified UI overhaul for **SPT 4.x** built to replace slow vanilla menu transitions with an instant, single-window interface — plus a full customizable in-raid HUD.

🎥 **Full Mod Showcase (All M&IT Features):** https://youtu.be/vQkds6Jc5Zg — complete overview demonstrating everything the mod can do (unified menu, stash & loadout tools, 3D weapon workbench, in-raid HUD, Floor Vicinity looting, and more).

<p align="center">
  <a href="#features">Features</a> •
  <a href="#screenshots">Screenshots</a> •
  <a href="#installation">Installation</a> •
  <a href="#configuration">Configuration</a> •
  <a href="#interop">Interop</a> •
  <a href="#troubleshooting">Troubleshooting</a> •
  <a href="#building-from-source">Build</a>
</p>

![Character & Stash](screenshots/01_character_stash.png)

---

## Features

✨ **Recently added (v2.0.5+):** Nearby Floor Loot (Vicinity window & direct floor icons with live 3D model/2D icon sync on mod removal), Procedural Field Pencil Map with fog of war, WeaponCustomizer attachment sliding, and Container/Magazine dual-HSV tagging.

- **Click Any Empty Slot to Buy:** Click an empty equipment slot on your character to instantly browse and buy compatible gear from traders or the Flea Market.
- **Pre-Raid Missing Gear Warnings:** Smart warnings alert you if you're missing ammo, mags, meds, armor, or insurance — click any warning to restock or fix it immediately.
- **One-Click Loadout Tools:** **Quick Equip**, **Last Raid Gear**, **Quest Gear**, and **Dump to Stash**.
- **Unified Main Menu:** Instant switching between **Character & Stash**, **Quests**, **Traders**, **Flea Market**, **Weapon Builds**, **Hideout**, **Messages**, **Sorting Table**, and **Settings** — with zero loading screens between tabs.
- **Multiselect & Group Operations:** Select multiple items (`Shift + LMB` or box-select drag) to move, equip, sell, insure, or drop them as a group (`Ctrl + LMB` / `Alt + LMB`), including dropping groups directly onto weapons/helmets (auto-slots) or floor containers.
- **Nearby Floor Loot (Vicinity):** Toggleable in-raid panel or direct on-floor item icons (`H` by default, rebindable in Controls), respecting hand-reach distance, line-of-sight obstruction checks, and optional Attention-skill search reveal. Double-click floor backpacks, rigs, weapons, or helmets to inspect/loot inside with live 3D & 2D model updates when attaching/detaching mods.
- **Procedural Field Pencil Map:** Self-drawing per-profile pencil map in Menu & Raid showing explored fog of war, containers (with revisit markers), floor loot, and locked doors.
- **Attachment Fine-Tuning (WeaponCustomizer):** Slide foregrips, flashlights/lasers, optic mounts, sights, and stocks along the barrel axis in the 3D workbench & in-raid (`Ctrl + LMB` on blue square, `RMB` to reset).
- **Container & Magazine Tagging:** EFT-style `TAG` editing with dual HSV color pickers for text and drop shadow (also works on magazines in raid).
- **In-Raid Weapon Modding:** 3-way mode: *Off (Vanilla)*, *With Multitool* (pockets/rig/special slots), or *Always (No Multitool)*.
- **Co-op Ready (Fika) & Bilingual (EN / RU):** Built-in raid lobby browser, host/join controls, and instant EN/RU switching using original game localization.

<details>
<summary><b>More Improved Features & Optimizations</b></summary>

- **Inventory & Stash:** Recursive stash search with compact gapless packing, original EFT taxonomy background tints, Armor Class / FiR / durability / quick-slot badges, `SORT` button in container windows, automatic Sorting Table expansion when modding enlarges an item, `TOP UP` ammo stacks, automatic sealed `AmmoBox` unpacking, and `QUEST ITEMS` transfer window.
- **Inspect Windows:** Inline stat deltas (`Weight`, `Ergonomics`, `Vert/Horiz Recoil`) when hovering or dragging mods, plus embedded Slots and Grids inside one resizable window.
- **Performance:** ~100x faster idle menu ticks via cached nav counters (`_navScanDirty`) and optional **Memory Cleanup Optimization** (single `GC.Collect()` with 60s/256 MB cooldown, adapted from SPT Speedups by Kaz).
- **Fixes:** Ground Zero Lv 21+ (`Sandbox_high`) and Factory Night task tracking, post-raid repair for damaged armor inserts/weapons, and daily/weekly operational quest localization.

</details>

---

## Screenshots

### Quests
![Quests](screenshots/02_quests.png)

- **Instant Quests (Eliminates 20+ Second Lag with Many Traders!):** Accepting and completing quests executes directly via `QuestController` without reloading heavy vanilla trader screens, portraits, or animations — **instant response even with lots of modded traders**.
- **All Traders in One Place:** View **All Quests** together or filter by any trader (including custom traders) from the left column.
- **One-Click "COMPLETE ALL":** Automatically hands over matching items from your stash and completes every ready quest at once (with quest sound throttling).
- **Claim Rewards Directly in Quests:** Claim items right inside the Quests tab by **left-clicking**, **dragging & dropping** into your stash, or clicking **RECEIVE ALL** (without even opening Messages).
- **Drag-and-Drop Handover & Smart Search:** Color-coded statuses (**green** = ready to turn in, **gold** = handover items in stash), operational quest timers, and instant search by name, location, or objective.

### Traders
![Traders](screenshots/03_traders.png)

- **All Traders in One View (Custom Trader Support):** Browse any trader (including modded traders) or view **All Traders** together with live Loyalty Level, Reputation, and Money Spent stats, instant search, and second-row category filters.
- **Drag-and-Drop Buying & Barters:** Drag items from a trader directly into any stash cell, click to buy with custom quantity, or auto-fill barter requirements from your stash.
- **Instant Selling & Best Price:** Live sell prices (or the **best offer across all traders** in All Traders mode); sell single items, selected groups (`Ctrl + LMB`), or one-click **Sell Junk** (`F` to mark).

### Flea Market
![Flea Market](screenshots/04_flea_market.png)

- **Fast Browsing & Filters:** Full category tree, instant search, **Armor Class (`CL.1`–`CL.6`)** filter, and one-click **Linked / Required / Filter by Item** search from any item's context menu.
- **Quick Buy & Listing:** Buy offers directly into your stash with quick quantity popups, accurate currency display (`₽`, `$`, `€`), and live fee calculation.
- **Auto-Undercut & Smart Queueing:** Instant-list items at **min Flea price −1 ₽**, or enable the **Flea** toggle next to **Sell Junk** with **automatic background queueing** when offer slots are full, plus one-click **Collect All**.

### Weapon Builds (3D)
![Weapon Builds](screenshots/05_weapon_builds.png)

- **Interactive 3D Preview & Fullscreen Inspect:** Full edge-to-edge 3D viewport with real-time rotation, zoom, and fullscreen 3D inspection.
- **Guided 3D Build Mode:** Step-by-step slot-by-slot part picking (`STEP: ON/OFF`, `SLOTS: ON/OFF`), drag-from-stash installation directly onto weapon/slot squares, and native EFT mount compatibility (e.g. `MPR45`).
- **Presets & Price Comparison:** Browse **My Builds** and **All Weapons**, compare part prices across traders and the Flea Market, and **Assemble / Buy Missing Parts** in one click.

### Hideout
![Hideout](screenshots/06_hideout.png)

- **Instant Zone & Craft Management:** View all Hideout stations, upgrade requirements, and active crafts in one clean list with `READY` / `MAX` status indicators.
- **Live Timers & Resource Tracking:** Real-time craft countdowns, **Water Collector** pause/resume timer when swapping filters, **Air Filter**, **Bitcoin Farm** collection, and **Scav Case** rewards.
- **First-Person Hideout Mode:** One-click **Enter Hideout** to walk into your Hideout for Shooting Range & Gym access.

### Settings
![Settings](screenshots/07_settings.png)

- **All-in-One Settings Tabs:** **All Settings** (Game, Graphics, Sound, Display/Resolution, Audio/Mic), **Controls** (full key & axis rebinding including Quick Slots `4–0` and `Press`/`Release`/`Continuous`/`DoubleClick`), **PostFX & 3D Color Grading**, **Mods**, and **Info**.
- **Independent Menu & In-Raid UI Toggles:** Enable or disable the **Custom Menu** and **In-Raid UI** separately right in **Settings → Mods** (or via `F12`).
- **Live Search & Language Switch:** Filter settings in real time and switch between **EN / RU** instantly without restarting.

### In-Raid Inventory
![In-Raid Inventory](screenshots/08_inraid_inventory.png)

- **Instant Tab Inventory:** Opens immediately over the raid view with zero screen freeze.
- **Full Gear, Floor Loot & Container Management:** Equipment slots, pockets, rig, backpack, secure container, Nearby Floor Loot (`РЯДОМ НА ПОЛУ`), and Field Pencil Map (`КАРТА`).
- **Transparent 3D Character Inspect & Layout Tools:** Inspect your PMC in 3D right over the raid background, and toggle **QSL**, **TASKS**, **ВЫН (STM)**, **HP HUD**, or **БЛК (LCK)** (unlock drag/resize/font editing; `RMB` to reset).

### In-Raid Looting
![In-Raid Looting](screenshots/09_inraid_looting.png)

- **Minimalist Raid HUD:** Top-left paper-doll limb health HUD (with drag-to-heal), compact stamina/speed bars, quick-slots bar (`1`–`3`, `V`, `4`–`0`), fire mode toast, and extracts/tasks overlays.
- **Smart Looting Prompt & Perception Dot:** Displays live Flea Market price-per-slot on loose loot, plus a Perception-scaled proximity interaction dot for ground items.
- **Grenade & Magazine Scroll Selectors:** Hold `G` + scroll to pick a grenade, or hold `R` (without `Shift`) + scroll to pick a spare magazine; hold `Shift + R` to pack/unpack magazines while walking. Triple-click LMB to cancel healing animations.

---

## Installation

1. Download the latest **M&IT** release archive from [Releases](https://github.com/KupbKa/M-IT/releases).
2. Extract `BepInEx` into your SPT root folder (`SPT/BepInEx/plugins/M&IT.dll`). Use [7-Zip](https://www.7-zip.org/) if Windows built-in extractor has issues.
3. Launch the game.

<details>
<summary><b>Important Note for Fika Users & Uninstallation</b></summary>

- **Fika:** M&IT is a client-side UI/HUD mod. Install it on each client that wants the custom menu & in-raid HUD; host/client coop raid loading and transit timers are supported.
- **Uninstallation:** Delete `BepInEx/plugins/M&IT.dll` (and optionally `BepInEx/config/com.fastmenu.mit.cfg`).

</details>

---

## Configuration

All settings stay synchronized between two places:
- **In-game:** **Settings → Mods** (collapsible sub-categories) and **Settings → Controls** for keybinds.
- **BepInEx Configuration Manager (`F12`):** Localized in English and Russian depending on your game language.

In raid, toggle **`БЛК` / `LCK`** in the inventory header to drag, resize, and adjust font sizes of HUD overlays (right-click **`БЛК` / `LCK`** to reset all positions).

---

## Interop

- **Other UI / HUD mods:** Independently toggle **Enable Custom Menu (M&IT)** and **Enable In-Raid UI** in *Settings → Mods* or `F12`.
- **Extended Pockets / Special Slots mods:** Supported automatically with horizontal scrolling.

---

## Troubleshooting

<details>
<summary><b>Q: How do I reset all in-raid HUD window positions and sizes?</b></summary>
Right-click the <code>БЛК</code> (<code>LCK</code>) button in the top-right of the in-raid inventory header, or use the reset option in <i>Settings → Mods</i>.
</details>

<details>
<summary><b>Q: Nearby floor items are dimmed and cannot be picked up?</b></summary>
Dimmed items are within 2.25 m visibility range (or obscured) but outside vanilla hand-reach distance (<code>LOOT_RAYCAST_DISTANCE</code>). Step closer or crouch to reach them.
</details>

<details>
<summary><b>Q: Can I use the vanilla EFT menu instead of the custom menu?</b></summary>
Yes — disable <i>Enable Custom Menu (M&amp;IT)</i> or <i>Enable In-Raid UI</i> independently in <i>Settings → Mods</i> or <code>F12</code>.
</details>

<details>
<summary><b>Q: Where can I report bugs or check logs?</b></summary>
Please attach your <code>BepInEx/LogOutput.log</code> when opening a GitHub Issue or Forge comment.
</details>

---

## Building from Source

1. Open `FastMenu.csproj` (targets SPT 4.x references in `EscapeFromTarkov_Data/Managed` and `BepInEx`).
2. Run:
   ```bash
   dotnet build FastMenu.csproj -c Release
   ```

---

## Credits & Testing

- **Creator:** KupbKa (Kirill Trofimov) — <a href="https://boosty.to/kupbka/donate?forPost=12818293"><img src="https://raw.githubusercontent.com/KupbKa/M-IT/main/Resources/boosty.png" width="20" height="20" align="absmiddle" alt="Boosty" /> Support on Boosty</a>
- **Ideas & Testing:** Zarublyu, ZIKE, Vindan, AlfaMIM, Fallen777, HandGrade

*If you enjoy M&IT and want to support further development, any support on [Boosty](https://boosty.to/kupbka/donate?forPost=12818293) is greatly appreciated.*
