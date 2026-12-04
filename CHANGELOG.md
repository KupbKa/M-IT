# Changelog — M&IT (Menu & Inventory Trofimov)

## [2.0.3] — 2026-12-04

### New Features & Improvements
- **Original EFT Item Background Tints & Layering:** Restored original `BackgroundColor` taxonomy tints with soft transparency across stash, character slots, traders, flea market, quests, hideout, and in-raid HUD; fixed equipment and special-slot background layering behind item icons.
- **Character UI & Extended Modded Slots:**
  - Added a persistent per-profile **`3D`** toggle button above equipment to hide/show the 3D character model and expand/shift the inventory panel.
  - Added horizontal scrolling with an auto-hiding scrollbar for extended pockets and modded special slots.
- **Weapon Modding Overhaul:**
  - Unified on the Guided 3D workbench with full edge-to-edge 3D viewport, compact top bar, and per-profile **`SLOTS: ON/OFF`** (default OFF) and **`STEP: ON/OFF`** (default ON; hides `Back`/`Next` when OFF) toggles.
  - Added dynamic Y/X-sorted top and bottom slot rows (no crossing lines when rotating), proximity-fading dots + blinking active dot when `SLOTS: OFF`, and drag-from-stash installation directly onto weapon/slot squares.
  - Removed artificial single-optic restriction (using EFT's native compatibility rules for mounts like `MPR45`), removed ghost/random mod previewing, and fixed child slot discovery after installing mounts or handguards.
- **Traders Category Filters & Partial Consumption:**
  - Added a second-row category filter bar under trader search (Weapons, Mods, Ammo, Magazines, Gear, Medical, Provisions, Keys, Containers, Barter & Other — including all barter deals).
  - Unified partial `FoodDrink` consumption (`USE`) in both menu and raid on the compact `OpenQuantityPopup` slider.
- **Quest Items Inventory & Category Handovers:**
  - Added **`QUEST ITEMS`** button next to **`COMPLETE ALL`**, opening a draggable two-panel window (`In-Raid` and `In-Stash` quest items) with a **`TRANSFER`** button; restricted `QuestItem` moves strictly between those two inventories and enabled drag-to-handover / `COMPLETE ALL` for quest items.
  - Updated quest search placeholder to show filtering by name, map, and condition.
- **BepInEx (`F12`) Localization:** Automatically localizes all BepInEx (`F12`) config labels and descriptions in English or Russian based on game language, and fixed remaining Cyrillic text in Item Viewer.

### Fixes
- **Stash Weapon Icons & Build Purchase Timeouts:** Fixed menu stash not refreshing weapon icons when installing/removing scopes or mods (`StashTileMeta.IconKey` + `InvalidateItemIcon`), and added server timeouts in `CustomMissingBuyWindow` so failed/stalled purchases no longer freeze trading or flea market on fresh profiles.
- **AmmoBox Handling & Top Up:** Quick Equip, Last Raid Gear, Gear Presets, and Quest Gear now unpack sealed `AmmoBox`es before taking loose rounds instead of pulling rounds from inside sealed boxes; `TOP UP` (`ПОПОЛНИТЬ`) now works in stash, character inventory, and in-raid without pulling from sealed boxes or magazines.
- **Post-Raid Repair:** Fixed `BROKEN (<90%)` and repair skipping damaged weapons/armor inserts (`IsRepairUnlocked`), added operation queue flush and fallback across available repairers.
- **Category-Based Quest Handovers:** Fixed handing over items for quests whose targets are category IDs (e.g. *First in Line* — any medical items found in raid).
- **In-Raid Fixes:**
  - Fixed looting items from corpses and containers (`TryMove` owner check) and fixed initial raid container/door interaction lock (`UnlockRaidInput`).
  - Fixed `Ctrl + LMB` icon duplication on enemy rigs/backpacks and `QuickMove` drag-ghost leftovers; added live `0.08s` medkit/food/magazine resource updates while healing; blocked dragging non-raid-moddable parts off weapons in raid.
  - Blocked starting magazine load/unload during weapon reload or hands animations, and cancelled active mag load/unload immediately when beginning to drag the magazine or ammo.

---

## [2.0.2] — 2026-12-03

### New Features & Improvements
- **Navigation Counters & Reduced Blinking:**
  - Removed green blinking from `TASKS`, `FLEA MARKET`, `HIDEOUT`, `SELL JUNK`, and quest sub-tabs (`Available`, `Active`, `Completed`); slowed `SORT TABLE` blinking by 3x.
  - Added corner counters: `TASKS` (available / partial handover / ready to complete), `FLEA MARKET` (occupied/max offer slots + claimable returns), `HIDEOUT` (ready crafts), `SELL JUNK` (marked items), and `MESSAGES` (unread count + total claimable items).
  - Highlighted quests with partial handover items ready in cyan.
- **Daily/Weekly Operational Quest Timers:** Added remaining-time countdown after operational quest names and full expiration details (`expires in` + local end time) in the quest info panel.
- **Messages Management:**
  - Replaced bottom-left `COLLECT ALL` button with `MARK ALL READ` (with Yes/No confirmation) and removed the left dialogue list scrollbar.
  - Added right-click context menu on dialogue cards (`Pin / Unpin`, `Clear Messages`, and `Delete Dialogue` for PMC/player/group chats) with seamless right-click switching between cards.
  - Added loading progress bar while fetching messages from server.
- **Container Sort Button:** Added `SORT` button in container window headers for all sortable stash containers (`InventoryController.IsAllowedToSort`), matching vanilla EFT.
- **Controls & Quick Slots Overhaul (Menu & In-Raid):**
  - Unlocked all rebindable `EGameKey` controls including Quick Slots `4–0`, and synced companion key groups (`PressSlot*`, `PressThrowGrenade`, `ReleaseTactical`).
  - Displayed numeric binds cleanly as `0–9` / `Num0–Num9` instead of `Alpha0–Alpha9`.
  - Quick-slot binding on hover and slot labels now support `Press`, `Release`, `Continuous`, and `DoubleClick` in both Menu and In-Raid inventories, showing `-p.`/`-r.` (`-н.`/`-о.`) suffixes when two slots share the same key.

### Fixes
- **Daily/Weekly Quest Localization:** Fixed English localization for repeatable quest descriptions and dynamic objectives (`ConditionHandoverItem`, `ConditionFindItem`, `SurviveOnLocation`, `Elimination`) when the base game language is Russian.
- **Flea Market Currency & Returns:** Fixed Flea Market cards, buy confirmation, and quantity popup to show the actual currency (`$`, `€`, `₽`) instead of always `₽`; returned money stacks in `My Offers` now display the exact amount instead of `TAKE`; `Shift + Drag` opens the quantity selector.
- **Armor Plate Slots & Localization:** Empty plate slots now display the localized slot name (`FRONT PLATE`, `BACK PLATE`, etc.) instead of `EMPTY`, and inserted plates hide the overlapping slot header.
- **In-Raid Live Weapon Icons & Magazine Check:** Weapon icons in character/enemy equipment slots and grids now update immediately when attaching/detaching mods or magazines without rebuilding the inventory; synchronized the in-icon magazine check progress bar with EFT's `InventoryCheckMagazine` timing; fixed red raid timer remaining over `EXIT` after leaving a raid.
- **Equipped Weapon Preset Safety & Side Selector:** Disabled `EDIT PRESET` in the context menu for weapons equipped in character slots; positioned the `PMC / SCAV` dropdown directly under its button with compact sizing.

---

## [2.0.1] — 2026-12-02

### New Features & Improvements
- **Independent Menu & In-Raid UI Toggles:** Added separate **Enable Custom Menu (M&IT)** and **Enable In-Raid UI** checkboxes in **Settings → Mods** (and `F12`). In-Raid UI switches live mid-raid, and launching a raid from the vanilla menu now properly fades in raid audio (`BetterAudio.FadeInVolumeBeforeRaid`).
- **In-Raid Magazine Scroll Selector:** Hold **`R`** (without `Shift`/`Ctrl`/`Alt`) and scroll to pick a spare compatible magazine with live ammo count; release `R` to reload.
- **Perception-Scaled Ground Loot Dot:** Added the vanilla-style center interaction dot that fades in by distance for loose `LootItem`s only (ignores containers, jackets, doors, and corpses) using `Skills.PerceptionLootDot` / `PerceptionEliteNoIdea`.
- **Recursive Stash Search:** Stash search now recursively searches inside bags, rigs, cases, and nested containers.
- **Quick Buy / Medicine / Grenades UX:** Replaced small quantity input boxes on Grenade cards, Medicine cards, and top **Mags:** with convenient `◄` / `►` arrow buttons.
- **Faster Startup:** Removed the `0.80s` boot wait delay.

### Fixes
- **In-Raid 3D Character Inspect:** Fixed inverted world/weapon camera and inventory overlap by rendering `transparentBg` into an offscreen transparent `ARGB32` `RenderTexture` on the `sortingOrder = 500` overlay.
- **Instant Insurance Border & Armor Plate Refresh:** Stash tiles now immediately show the gold insured border after insuring a single item, and open armor/container inspect windows refresh immediately when moving plates into equipped bags.
- **Input Field Caret & Text Selection:** Fixed missing blinking caret and text selection in Stash search, Split quantity, and Ammo quantity inputs.
- **Water Collector Timer & Localization:** Water Collector without a filter now shows remaining paused time (`Left:`) instead of elapsed time; fixed FIR quest hover tooltips and the `Flea` (`Барах.`) hover tooltip language when switching EN/RU.
- **In-Raid Quests (Ground Zero / Factory):** Fixed `InRaidTasksOverlay` not showing active quests on Ground Zero Lv 21+ (`Sandbox_high` vs `Sandbox` / MongoIDs) and Factory Night (`factory4_night` vs `factory4_day`).
- **In-Raid Tasks Overlay Visibility:** Raised `InRaidTasksOverlay` canvas `sortingOrder` above the inventory HUD (`210` > `200`) and added a clear empty-state message when no active tasks exist for the current location.
- **Language Switching:** Fixed tab views becoming unopenable after switching language in Settings (`_reinitNonSettingsViews` now preserves `_workspaceSections` hosts and uses live `QuestController` / `EftSession` references).
- **In-Raid Minimal Limb HP HUD:**
  - Added `HP HUD: ON/OFF` (`ХП HUD: ВКЛ/ВЫКЛ`) toggle button directly under character weight/stats (next to `HEAD` HP bar).
  - Fixed minimal HUD (`AlwaysBodyHealthHud` & `StaminaSpeedHud`) staying visible during loading / profile sync outside an active raid.
- **In-Raid HUD & Tasks Overlap:** Automatically offsets the left-side `InRaidTasksOverlay` below the top-left paper-doll HP bars when `HP HUD` is enabled.
- **Settings Search & Controls Localization:** Added `(FPS)` tag to English `LobbyFramerate`/`GameFramerate` labels for searchability and fixed 4 remaining untranslated keys in English Controls.

---

## [2.0.0] — 2026-12-02
- Initial public release on GitHub (`KupbKa/M-IT`) and SPT Forge (`sp-mod.com/mod/3514/mit`).
