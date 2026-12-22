# Changelog — M&IT (Menu & Inventory Trofimov)

## [2.1.1] — 2026-12-22

### Hideout & 3D Walk-Around
- **General 3D Entry (`WALK (3D)`):** Added a **`WALK (3D)`** button to the Hideout top bar so you can enter 1st-person 3D Hideout anytime, even before building Shooting Range or Gym.
- **Open Built Zones from 3D (`[F]`):** Approaching any built Hideout zone (except Shooting Range and Gym, which keep their 3D interactions) now shows **`[F] Open Zone`** and opens the Hideout tab directly on that zone's craft/upgrade/buy panel. Unbuilt zones (`Level 0`) no longer show 3D interactions.
- **Zone Lighting Controls (`Illumination`):** Added lighting mode buttons (`OFF / CANDLES / BULBS / FLUOR. / XMAS`) in the top-right corner of the **Illumination** zone panel (filtered by current level), saved per profile and applied automatically in 3D Hideout.
- **3D Hideout Stability Fixes:** Fixed `FirstPersonHideoutRestrictionPatch` failing to apply on startup (`QteSpecialActionPrefix` parameter mismatch `areaData` → `data`) and fixed the top-right **`EXITING...`** button lock after returning from cached 3D Hideout.

### UI, Icons & Controls
- **2–3 Key Combinations in Controls:** Fixed keybind capture in Settings (`Controls`) so holding a modifier key (e.g., `Shift + R`) no longer finishes prematurely on `EKeyPress.None`.
- **Native Slot & Context Menu Icons:** Added authentic EFT empty-slot background icons (`Equipment`, weapon/armor/mod slots) and context menu action icons (`Inspect`, `Modding`, `Discard`, `Wishlist`, etc.), plus cleaner submenu indicators.
- **Character Top Bar Cleanup:** Reorganized top action rows (`OVERALL`, `GEAR PRESETS`, `QUEST GEAR`, `MAGAZINES/AMMO`, `MEDICINE`, `DUMP TO STASH`), separated `POCKETS` / `SPECIAL SLOTS` headers, and added dynamic ammo/grenades label.

## [2.1.0] — 2026-12-13

### New Features
- **Consumable Merging (Drag-and-Drop):** Optional toggle (`EnableConsumableMerge`, default on) to merge matching items with remaining charges — **medkits/pills/stimulators**, **food/drink**, **keys/keycards**, and **repair kits** — in both stash (synced via `MITMergeServer`) and raid (including vanilla `GridView`). Target highlights green, empty sources are removed, and merging FiR with non-FiR strips the FiR mark.
- **Foldable Backpacks & Rigs:** Optional toggle (`EnableFoldableContainers`, default on) to fold empty backpacks and rigs (height > 1) into **`Width × 1`** via **RMB → `FOLD`/`UNFOLD`** or **MMB**. Blocks folding equipped or non-empty containers (including plates/inserts/mods), prevents dropping items inside folded containers, checks free space before unfolding, and auto-unfolds when equipped. Fully synced with `MITMergeServer`.
- **Modular Rig & Pocket Layout:** Freely arrange grid sections on tactical rigs, multi-grid containers (2+ grids), and in-raid pockets via **`EDIT`** (RMB to reset). Supports click, `Shift`-click, box selection, group dragging, magnetic snapping, AABB collision prevention, union-polygon borders, and persistent `PlayerPrefs` positions synced across open windows.
- **Magazine Loadout Presets:** New **`Magazine Loadout`** editor (`520×636`) backed by native profile `MagBuildsStorage` presets (up to 30, search, create/rename/delete/save). Includes a 5-slot tape (`Top` / `Loop` / `Bottom`) with `▲`/`▼` reordering, 4-column ammo picker with stock counts, `±1` (`Shift` `±5`) / manual input, smart partial magazine top-up (`Bottom → Loop → Top`), and one-click missing ammo purchasing outside raid. Accessible via **RMB → `Magazine Loadout ▸`** and the in-raid quick-load hotkey **`K`**.
- **Server Mod (`MITMergeServer`, SPT 4.1.x):** Added companion server plugin (`SPT_Runtime/user/mods/MITMergeServer/`) handling persistent `MergeConsumable` and `FoldContainer` item events and folded container sizing.

### Inventory, Character & Raid HUD
- **Non-Extractable Magazines & Revolvers:** Prevented removing revolver cylinders (`CylinderMagazine`), enabled direct ammo drag-and-drop and unlimited **`LOAD AMMO ▸`** context submenus for internal/tubular/cylinder magazines, and disabled low-mag warnings/auto-buy for them.
- **One-Click Healing & Quick-Equip Swap:** Added **`HEAL ALL`** in the out-of-raid meds context menu. Equipping into an occupied slot now cleanly swaps, relocates to free space (both orientations), or moves the old item out (`TryEquipOrSwapSlot`); unexamined items cannot be quick-equipped in raid.
- **Expanded Inspect Windows:** Separated item descriptions/stats into a bordered `InfoHost` panel; added **knife** stats, **repair kit** resources, detailed **med** effects (`UseTime`, colored `HealthEffects`), and line-by-line **stimulator** buff breakdowns using native `Loc.Eft(...)` localization.
- **In-Raid HUD Split & Hotkeys:** Split player windows into **`Weapons`**, **`Pockets`** (modular), and **`SpecialSlots`** (and enemy **`Weapons`/`Pockets`**); added **`N`** to toggle helmet night-vision/visor/modules and **`K`** for preset mag loading. Added `SETTINGS` button to the vanilla pause menu when custom raid HUD is disabled; `EnableInRaidUI` now latches at raid start and applies on the next raid.
- **Character, Clothing & Weapon Customizer:** Clothing preview hint and **`RESET ✕`** moved to header with RMB try-on and async load guards; Medicine window adds **`i`** inspect buttons, armor class badges, and detailed hover tooltips; Character `NO GRENADES` badge supports list tooltip and click auto-equip/buy; attachment sliding now uses plain **LMB** (no `Ctrl` needed).

### Quests, Flea Market, Traders & Messages
- **Weapon Parts Sale Toggle (`Parts`):** Added a **`Parts`** checkbox next to `Flea` in the header to globally choose whether weapons are sold disassembled or whole across all sell actions.
- **Flea Auto-Sell Progress Bar:** Header now displays live Flea auto-sell progress (`sold/total`, remaining count) with a cancel (**`✕`**) button.
- **Flea Market Upgrades:** Added box selection, configurable page size (`10–300`, default `100`), server re-query for hiding locked offers, improved paged filtering, removed `Valuables` category and `Lv.0` armor filter (row auto-hides if empty), added currency-aware undercut conversion (`$`/`€`), return dragging & currency symbols, unified return collection across all Flea dialogs, and detailed listing restriction tooltips (up to 4 blocked nested items/ammo or missing FiR).
- **Traders, Quests & Messages:** Added **`ACCEPT ALL`** in Quests (respecting selected trader & search filter); added **MMB** examining in Traders; unified cursor-anchored quantity popup (`Enter`/`Space` confirm, `Escape`/outside click cancel) across Traders and Flea.

### UI, Localization & Fixes
- **Cascading RMB Submenus & Cleaner Grids:** Moved ammo loading and magazine loadout actions into right-side submenus, changed context menu text from gold to beige, and removed background grid lines in Builds, Hideout crafts, Messages attachments, Traders assort, and Flea offers.
- **Language Sync & Instant Examine Updates:** `Mod Language` now syncs EFT game language and `LocalizationManager` culture; examining items instantly updates icons, names, and `?` overlays across all open views via `OnItemExamined`.
- **Fixes & Cleanup:** Fixed box selection state on mouse hold, Hideout tooltip restoration, nested `TogglableComponent` (`:T`) icon signatures, Build mod scroll auto-hide, and `Escape` handling; disabled dev hotkey (`Alt+Shift+F9`).

## [2.0.9] — 2026-12-10

### Fixes & Stability
- **Post-Raid Equipment Move Fix:** Fixed stale raid item references (`SinglePlayerInventoryController`) remaining in Character left equipment slots after returning from a raid by tracking object/controller references (`ItemRef`, `InvCtrl`) in `_renderedLeftSlotState` and clearing the cache on `Rebind`, plus fixing post-raid `ShowPostRaidMainMenu` sync and `InventoryController` binding in `DropPreview` / `TryMove`.
- **Quick-Buy & Weapon Builds:** Quick-shop now shows one best offer per lot with left/right arrows to step through higher-priced offers, an explicit refresh (`↻`) button, and center-only click buying (`CenterBuyZone`) to avoid accidental purchases; sped up missing-part purchasing/assembly and fixed part marker points and default slot cell size (`15`).
- **Tactical Rigs & Layout:** Fixed internal grid layouts and spacing on tactical rigs (`PackContainerGrids`), automatic slot layout refresh on resolution/window/aspect changes, and prevented duplicate 3D character previews when swapping clothing (`DisposeImmediate` + `DestroyImmediate`).
- **UI, Localization & Mod Compatibility:** Hideout tooltips now follow the cursor; Messages **MARK ALL READ** clears yellow unread borders immediately; improved English localization (traders, locations, Ragfair messages, scav name transliteration); added **Repair Max Durability** (`egbog-RepairMaxDurabilityServer`) support.

## [2.0.8] — 2026-12-08

### New Features
- **BackpackGunSlot Mod Support (`com.20fpsguy.backpackgunslot`):**
  - Added vertical **`ON PACK` / `НА РЮКЗАКЕ`** (`mod_backpack_weapon`) slot rendering in Character equipment, in-raid inventory & loot panels, and to the left of the grid in Backpack inspect windows (without expanding the weapon's internal slots inside the backpack window).
  - Weapons in `ON PACK` render vertically butt-up; empty slots display native game/mod silhouettes (`Holster`, `smg.png`, `shotgun.png`, vanilla slot) and a mouse-following compatibility tooltip (`Fits: ...` / `Подходит: ...`); contents stay hidden in raid until searched.
  - Trader quick-sell and Flea Market auto-sell now unequip/handle items in `mod_backpack_weapon` before selling/listing a backpack.
- **Quest Group Handover & Location Badges:**
  - Dragging a multi-selected group (`DraggedGroup`) onto a Quest's details panel now hands over all matching items sequentially.
  - Added `[Location]` / `[Any]` badges to quest list titles and improved location detection from quest conditions and text.
- **Author Info:** Added an embedded Boosty icon button (`Support on Boosty` / `Поддержать на Boosty`) in the **About M&IT** section.

### Performance & 3D Rebuild Guards
- **Faster Item Moving & Targeted UI Refresh:**
  - Split equipment vs. stash refreshes (`OnEquipRefreshRequested` vs. `OnStashRefreshRequested`) and cached unchanged left equipment slots (`_renderedLeftSlotState`, tracking `ItemId`, `ReadOnly`, `Insured`, `IconKey`, and `DurKey` so insurance outlines, durability, and mod changes update immediately).
  - Removed `RaycastAll` during dragging and replaced it with fast open-window rectangle checks (`IsPointerOverGridOrDescendant`).
  - Fixed installing weapon mods onto already-occupied slot parts (`TryFindAcceptingSlotRecursive`), `InvalidateItemIcon` cache rollback, and unnecessary backpack icon invalidation when moving items in backpack grids/slots.
- **Strict 3D Model Guards (Menu & Raid):**
  - Character 3D preview in menu and loose backpacks on the ground in raid no longer rebuild when moving items inside backpack grids — 3D updates trigger only for allowed visible equipment slots (and `mod_backpack_weapon` when `BackpackGunSlot` is installed).
- **Start Raid Cleanup:** Automatically closes open inspect windows for items equipped on the player (`CloseEquippedWindows`) upon pressing **Start Raid**.

### Fixes & Localization
- **Clothing (`Services` / `ОДЕЖДА`):** Fixed prices across all currencies & barters (`₽`, `$`, `€`, items), added full unlock requirement checks (quests, skills, achievements, prestige), and sorted the list: **Purchased (equipped first)** → **Available to buy** → **Locked**.
- **`NO EARS` Warning:** Now accounts for headsets mounted on helmets (`Headphones` / `HeadphonesTemplate`) and headgear with `BlocksEarpiece` (e.g., EXFIL ear covers, Altyn, RAC Headset).
- **Medicine, Traders & Flea Tooltips:** Fixed `$` / `€` / `GP` currency display and ruble-equivalent sorting in the Medicine quick-shop; hid redundant `₽/slot` and `RagfairPriceCache` estimates in Trader and Flea tooltips.
- **English Localization:** Fixed Russian text appearing in English mode for trader names (`Loc.TraderName` in Clothing & Weapon Builds), extraction/transit point names (`Loc.Eft`), kill-list body parts/weapons (`Loc.Eft`), and scav/player names (`Transliteration.Transliterate`).

## [2.0.7] — 2026-12-07

### New Features
- **Adaptive UI Scaling:** Automatic resolution & aspect-ratio scaling (`16:9`, `21:9`, `4:3`, etc.) across all menus and raid HUD overlays, fixing edge clipping and cursor/hitbox offsets.
- **Mod Item Source (`Settings -> Tooltips`):** Optional toggle (off by default) to display the source mod name from `user/mods` JSONs in tooltips and inspect headers.
- **Weapon Builder Controls:** Horizontal **Slot Color / Drag Color / Marker Size** (`5–99`, default `20`) bar and RMB context menus directly on parts, slots, and presets.
- **Loot Boxes, Ammo Packs & Smart Group Selling:** Added unpacking for modded chests/lootboxes and multi-unpacking for ammo packs; restored group-selection context menu buttons and filtered group selling to items/currency accepted by the selected trader.
- **Messages & Quest Start Gear:** Added **All Traders** view, **MARK ALL READ**, `Shift + LMB` box selection, stash-style highlight, multi-drag to stash, and vanilla expiration timers. Quests now preview **Quest Start Gear** icons and clear claimed starter items from Messages.
- **In-Raid Quest Items & HUD:** Added a quest-items count badge + popup grid on the Tasks overlay, an **HP HUD** header toggle, and numeric `InputField` font-size editing.

### Improvements & Fixes
- **Container & Rig Grids (`PackContainerGrids`):** Unified into adaptive **Auto** mode — preserves native/creator-defined multi-grid layouts when present, or centers grids symmetrically with `3px` gaps and crisp vanilla-style borders; restored standard item backgrounds for inoperable weapons (red tint on icon only).
- **Controls & Stack Splitting:** `Ctrl + LMB` click now always quick-moves (including money and multi-selection); split quantity popup triggers only on **`Ctrl + drag`**, and source icons in Character & Raid no longer move visually before confirming **OK**. Switched Trader/Flea drag-quantity modifier from `Shift` to `Ctrl`.
- **Traders, Flea & Progression:** Replaced generic barter badges with trader name & loyalty level; dimmed/hid unavailable offers (Flea filter on by default) and blocked MMB/RMB on unavailable Flea lots; added RMB context menu on Traders and hid Delete on Flea; hid **Jaeger**, **Ref**, and **Lightkeeper** until unlocked.
- **In-Raid HUD Layering & Visuals:** Kept Tasks on the bottom layer (`190`) while allowing hover/badge clicks through the open inventory backdrop; raised quest popups (`32755`) and the **`O`-key Extracts** panel (`32765`) above all HUD windows; merged Pockets & Special Slots into the main gear panel.
- **Typography, Localization & Cleanup:** Raised minimum font size to `12px`, added text drop shadows (`ApplyItemTextShadow`) across item tiles and the red raid timer, switched remaining UI strings to native `Loc.Eft(...)`, fixed Profile Creator nickname caret/selection & duplicate voice buttons, and disabled `Ctrl+Shift+F9` / `Alt+Shift+F9` debug hotkeys.

## [2.0.6] — 2026-12-06

### New Features
- **In-Raid Floor Vicinity (`FLOOR` / `ПОЛ`):**
  - Video Showcase (Floor Interaction): https://youtu.be/7oca1XE5lgk
  - Added a **`FLOOR` (`ПОЛ`)** button in the in-raid inventory header (with mode configuration in `Settings -> Mods`) to view all loose loot, containers, and weapons lying on the ground around the player.
  - **Direct Drag-and-Drop Pickup:** Pick up items by dragging them directly from the Floor Vicinity window — or straight by their on-screen/world icons — into your pockets, rig, backpack, or weapon slots.
  - **Disassemble Weapons on the Floor:** Inspect weapons lying on the ground and strip/take attachments and parts directly from them without having to pick up the entire weapon first.
  - Supports dragging, resizing, and synchronized 2D/3D display of nearby floor items.

### Fixes & Stability
- **Server Connection / SSL & Timeout Fix:**
  - Fixed an infinite `/client/mail/dialog/list` request loop in `CustomMessagesView` (triggered on fresh profiles with 0 dialogues) and removed redundant 10-second `UpdateDialogueList` polling in `FastMenuUI`, preventing `SPT.Server.exe` HTTPS pool saturation (`Backend error: Unable to complete SSL connection` / purchase & insurance timeouts).
  - Added timeouts and SSL-error retry handling in `CustomMissingBuyWindow`, and ensured the close (`X`) button remains responsive while requests are in flight.
  - Skipped unnecessary Flea Market (`GetOffers`) queries in `CustomMedicineWindow` when the player level is below the Flea Market unlock level.
  - Unified character insurance handling (`InsureListWithCompany` -> `CustomDragState.InsureItemsAsync`).
- **Quest Gear (`QUEST GEAR` / `ОДЕТЬ ПО КВЕСТАМ`) Overhaul:**
  - Replaced bulk auto-selection of all matching items with a **per-type Quest Loadout Picker**: groups quest requirements by equipment type (Weapon, Face Cover, Tactical Rig, Headwear, etc.), shows the **top 3 cheapest available options** per type (all unselected/grey by default), and enforces **1 item per type**.
  - Fixed full localization of quest names (`Loc.QuestName`), item short names (`Loc.ItemShortName`), and trader names (`Loc.TraderName`) in Quest Gear windows when Mod Language differs from the game's language.
- **Localization & UI Fixes:**
  - Localized startup and Hideout loading progress texts (`StartupBlockerPatches`) via `Loc.T(...)` so Russian text no longer appears in English mode.
  - Added a red restart notice in `Settings -> Mod Language` when the language option is changed, indicating that a game restart is required for the change to take full effect.
  - Fixed Controls keybind row reuse, Floor Vicinity window parenting/dragging/3D & 2D sync, and disabled the map-loading cancel button.
- **Release Cleanup:**
  - Hidden the unfinished **MAP / КАРТА** button in both the main menu navigation bar and the in-raid inventory header.
  - Disabled developer hotkeys (`Ctrl+Shift+F9` and `Alt+Shift+F9`).

## [2.0.5] — 2026-12-05

### Performance & Bug Fixes
- **Menu Stutter Fix (~100x faster idle ticks):**
  - Cached heavy inventory-scanning nav badge calculations (`CustomQuestsView.GetNavCounts`, `CountMarkedForSaleInInventory`, `SortingTable.HasItems`) in `FastMenuUI.Update()` so they only recompute when inventory/quests actually change (`_navScanDirty`) instead of every 3.5 seconds.
  - Optimized `CustomQuestsView.GetNavCounts` to index stash items once by unique `TemplateId` + FiR flag instead of scanning the full item list per quest condition (reduced 15,668-item stash scan from ~83 ms to ~11.6 ms on change and ~0.00 ms in idle).
- **In-Raid Multi-Select & HUD Fixes:**
  - Dropping multiple selected items onto the ground backdrop in raid now discards all non-blocked items sequentially instead of stopping after the first item.
  - Box selection (`CustomBoxSelectArea`) can now be started from any empty screen space in raid, Character equipment/containers, and Stash — and automatically disables in raid while `БЛК` (`LCK`) window editing mode is unlocked so windows drag cleanly.
  - Fixed Stamina & `AlwaysBodyHealthHud` appearing prematurely during pre-raid profile sync, added dynamic English localization for Stamina (`LEGS`/`ARMS`/`SPD`) and `AlwaysBodyHealthHud` limbs, and added a compact **`ВЫН`** (`STM`) toggle button between `QSL` and `TASKS`.
  - Fixed enemy rig/pocket item icon duplication on move (`IconImage` instead of root hitbox), immediate in-raid magazine tag refresh, and `TMP_InputField` keyboard input in the in-raid Settings search bar.
  - Locked the Sorting Table immediately upon pressing Start Game (`OnPlayClicked` / Phase 1 raid loading).

## [2.0.4] — 2026-12-05

### New Features & Improvements
- **WeaponCustomizer Integration (Inspired by tyfon7's WeaponCustomizer):**
  - Added an F12/Mods toggle (**Attachment fine-tuning / Подгонка обвесов**) allowing visual sliding of attachments along the central barrel axis in the 3D weapon workbench (foregrips, flashlights/lasers, optic mounts, sights without a mount, buffer-tube stocks; excluding dovetail optics/mounts and recoil pads).
  - Applies in 3D preview, weapon icons, and in-raid (`Ctrl + LMB` on blue square to slide, `RMB` to reset part, `RESET POS` button to reset all).
- **Container & Magazine Tagging (EFT-Style + Custom Dual HSV Palettes):**
  - Added EFT-style `TAG` (`ТЕГ`) editing for containers, magazines, rigs, and backpacks (plus in-raid `TAG` support for magazines), with dual HSV color pickers for both label text and drop shadow and live text preview.
- **In-Raid Weapon Modding Mode & Disassembly:**
  - Unified in-raid weapon modding into a 3-way setting (**Off (Vanilla)** / **With Multitool** in pockets, rig, or special slots / **Always (No Multitool)**).
  - Fixed removing required/vital parts (such as handguards with attached mods) into backpacks/rigs (`MovePathCheck` & `CanBeMoved` bypass when modding is allowed).
- **In-Raid HUD Customization & Layout Tools:**
  - Added unified drag, resize, and font-size editing for all raid HUD overlays (**Tasks**, **HP HUD**, **Stamina/Speed**, **Quick Slots**, **Mag Load/Unload**, **Fire Mode/Ammo**, **Action Prompt**), controlled centrally by the **`БЛК`** (`LCK`) toggle in the inventory header (`RMB` on `БЛК` resets all window positions, sizes, and fonts to defaults).
  - Added semi-transparent inventory mode when `БЛК` is unlocked with LMB cycling through overlapping windows under the cursor.
  - Added drag-to-heal directly onto limb bars in the standalone **HP HUD** (`AlwaysBodyHealthHud`), compact inventory height when **HP HUD** is moved to the top bar, and auto-fitting frames for **Fire Mode** toasts.
  - Positioned enemy gear, enemy weapons, enemy rig/backpack, and ground container loot neatly in the top-right corner by default.
- **Inspect Deltas & Quick Quantity Popups:**
  - Added recursive child-mod stat totals and inline stat deltas (`Ergo`, `Vert/Horiz Recoil`, `Weight`) when inspecting or dragging weapon mods, plus direct quantity popup on Flea Market & Trader clicks.
- **Memory Cleanup Optimization (Adapted from SPT Speedups by Kaz):**
  - Added an optional toggle (**Memory Cleanup Optimization (SPT Speedups — Kaz)**) replacing 4 consecutive full GC passes in `InGameMemoryManagement.Collect` with a single `GC.Collect()` and skipping redundant cleanups within 60s when under 256 MB allocated.

### Fixes
- **Mods Settings Tab:** Unified `M&IT` settings in `Settings -> Mods` directly with BepInEx `Config` (`F12`), collapsible in the installed mods list with working cycle buttons for string lists.
- **Slot Expansion via Sorting Table:** Installing parts that expand a stash weapon/item now automatically moves it to the Sorting Table to expand and returns it to the stash (or leaves it on the Sorting Table if full), removing redundant error notices.
- **Special Slots & 3D Preview:** Fixed immediate UI refresh when moving items in/out of Special Slots in raid, eliminated the 1-frame pockets scrollbar flash, and skipped rebuilding the character 3D model when moving items in Special Slots.
- **Empty Slot Quick-Buy:** Clicking empty weapon/rig/armor slots now opens the quick-buy/equip picker instead of barter offers.

---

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
