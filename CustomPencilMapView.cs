using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    internal sealed class PencilMapDragSurface : MonoBehaviour, IDragHandler, IScrollHandler
    {
        public Action<Vector2>? OnPanDelta;
        public Action<float, Vector2>? OnZoom;

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                OnPanDelta?.Invoke(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData)
        {
            OnZoom?.Invoke(eventData.scrollDelta.y, eventData.position);
        }
    }

    internal class CustomPencilMapView : MonoBehaviour
    {
        private const int TexSize = 512;

        private Transform _canvasRoot = null!;
        private TMP_FontAsset? _font;
        private bool _inRaidMode;

        private Texture2D? _tex;
        private Color32[] _pixels = new Color32[TexSize * TexSize];
        private RawImage _mapRawImg = null!;
        private RectTransform _mapAreaRt = null!;
        private RectTransform _pinLayerRt = null!;
        private TextMeshProUGUI _titleTxt = null!;
        private TextMeshProUGUI _statsTxt = null!;

        private bool _showContainers = true;
        private bool _showLoot = true;
        private bool _showDoors = true;
        private bool _showTrail = true;

        private float _centerX;
        private float _centerZ;
        private float _pixelsPerMeter = 2.2f;
        private bool _viewInitialized;

        private PencilMapData? _data;
        private string _selectedLocationId = "";
        private int _lastTrackerVersion = -1;
        private float _nextLiveRefreshAt;
        private bool _dirtyRender = true;

        private readonly List<GameObject> _pinPool = new();
        private RectTransform? _playerArrowRt;

        public void Init(Transform canvasRoot, TMP_FontAsset? font, bool inRaidMode, Action? onClose = null)
        {
            _canvasRoot = canvasRoot;
            _font = font;
            _inRaidMode = inRaidMode;
            BuildUI(onClose);
            Refresh();
        }

        private void OnDestroy()
        {
            if (_tex != null)
            {
                Destroy(_tex);
                _tex = null;
            }
        }

        private void BuildUI(Action? onClose)
        {
            var topBar = FastMenuWidgets.CreatePanel("PencilMapTopBar", transform,
                new Vector2(0.006f, 0.925f), new Vector2(0.994f, 0.994f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _titleTxt = FastMenuWidgets.CreateText(topBar.transform, _font,
                Loc.T("КАРТА (КАРАНДАШ)", "FIELD MAP (PENCIL)"), 13f,
                new Vector2(0.012f, 0.05f), new Vector2(0.30f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextGold);

            float btnX = 0.305f;
            if (!_inRaidMode)
            {
                var prevBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "◀", 12f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => CycleSavedMap(-1));
                SetAnchorRect(prevBtn.GetComponent<RectTransform>(), btnX, 0.14f, btnX + 0.028f, 0.86f);
                btnX += 0.032f;

                var nextBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "▶", 12f, FastMenuWidgets.BtnNormal, FastMenuWidgets.TextGold, () => CycleSavedMap(1));
                SetAnchorRect(nextBtn.GetComponent<RectTransform>(), btnX, 0.14f, btnX + 0.028f, 0.86f);
                btnX += 0.036f;
            }

            void AddFilterToggle(string label, Func<bool> getter, Action<bool> setter, float wFrac)
            {
                TextMeshProUGUI? t = null;
                Image? img = null;
                var b = FastMenuWidgets.CreateButton(topBar.transform, _font, label, 12f,
                    getter() ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal,
                    getter() ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim, () =>
                    {
                        bool next = !getter();
                        setter(next);
                        if (t != null) t.color = next ? FastMenuWidgets.TextGold : FastMenuWidgets.TextDim;
                        if (img != null) img.color = next ? FastMenuWidgets.BtnActive : FastMenuWidgets.BtnNormal;
                        _dirtyRender = true;
                        RenderNow();
                    });
                t = b.GetComponentInChildren<TextMeshProUGUI>();
                img = b.GetComponent<Image>();
                SetAnchorRect(b.GetComponent<RectTransform>(), btnX, 0.14f, btnX + wFrac, 0.86f);
                btnX += wFrac + 0.005f;
            }

            AddFilterToggle(Loc.T("Контейнеры", "Containers"), () => _showContainers, v => _showContainers = v, 0.095f);
            AddFilterToggle(Loc.Eft("LootGeneric"), () => _showLoot, v => _showLoot = v, 0.060f);
            AddFilterToggle(Loc.T("Двери", "Doors"), () => _showDoors, v => _showDoors = v, 0.065f);
            AddFilterToggle(Loc.T("Маршрут", "Trail"), () => _showTrail, v => _showTrail = v, 0.078f);

            if (_inRaidMode)
            {
                var centerMeBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("На мне", "Center"), 12f,
                    FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, CenterOnPlayer);
                SetAnchorRect(centerMeBtn.GetComponent<RectTransform>(), btnX, 0.14f, btnX + 0.072f, 0.86f);
                btnX += 0.077f;
            }

            var fitBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, Loc.T("Вся карта", "Fit All"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige, FitAllExplored);
            SetAnchorRect(fitBtn.GetComponent<RectTransform>(), btnX, 0.14f, btnX + 0.078f, 0.86f);

            if (onClose != null)
            {
                var closeBtn = FastMenuWidgets.CreateButton(topBar.transform, _font, "✕", 12f,
                    new Color(0.28f, 0.10f, 0.10f, 1f), new Color(0.95f, 0.65f, 0.65f, 1f), onClose);
                SetAnchorRect(closeBtn.GetComponent<RectTransform>(), 0.956f, 0.14f, 0.992f, 0.86f);
            }

            // Map canvas area
            var canvasPanel = FastMenuWidgets.CreatePanel("PencilMapCanvas", transform,
                new Vector2(0.006f, 0.062f), new Vector2(0.994f, 0.918f),
                new Color(0.10f, 0.09f, 0.075f, 1f), FastMenuWidgets.BorderOlive);
            canvasPanel.AddComponent<RectMask2D>();
            _mapAreaRt = canvasPanel.GetComponent<RectTransform>();

            _tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
            _tex.filterMode = FilterMode.Bilinear;
            _tex.wrapMode = TextureWrapMode.Clamp;

            var rawGo = new GameObject("MapTexture", typeof(RectTransform), typeof(RawImage), typeof(PencilMapDragSurface));
            rawGo.transform.SetParent(canvasPanel.transform, false);
            var rrt = rawGo.GetComponent<RectTransform>();
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            _mapRawImg = rawGo.GetComponent<RawImage>();
            _mapRawImg.texture = _tex;

            var dragSurf = rawGo.GetComponent<PencilMapDragSurface>();
            dragSurf.OnPanDelta = delta =>
            {
                float w = Mathf.Max(100f, _mapAreaRt.rect.width);
                float h = Mathf.Max(100f, _mapAreaRt.rect.height);
                float scaleX = TexSize / w;
                float scaleY = TexSize / h;
                _centerX -= (delta.x * scaleX) / _pixelsPerMeter;
                _centerZ -= (delta.y * scaleY) / _pixelsPerMeter;
                _dirtyRender = true;
            };
            dragSurf.OnZoom = (scroll, _) =>
            {
                if (Mathf.Abs(scroll) < 0.01f) return;
                float factor = scroll > 0f ? 1.18f : 0.85f;
                _pixelsPerMeter = Mathf.Clamp(_pixelsPerMeter * factor, 0.35f, 12f);
                _dirtyRender = true;
            };

            var pinGo = new GameObject("PinLayer", typeof(RectTransform));
            pinGo.transform.SetParent(canvasPanel.transform, false);
            _pinLayerRt = pinGo.GetComponent<RectTransform>();
            _pinLayerRt.anchorMin = Vector2.zero;
            _pinLayerRt.anchorMax = Vector2.one;
            _pinLayerRt.offsetMin = Vector2.zero;
            _pinLayerRt.offsetMax = Vector2.zero;

            // Bottom legend bar
            var botBar = FastMenuWidgets.CreatePanel("PencilMapLegendBar", transform,
                new Vector2(0.006f, 0.006f), new Vector2(0.994f, 0.055f),
                FastMenuWidgets.PanelDark, FastMenuWidgets.BorderOlive);

            _statsTxt = FastMenuWidgets.CreateText(botBar.transform, _font, "", 12f,
                new Vector2(0.012f, 0.05f), new Vector2(0.988f, 0.95f),
                TextAlignmentOptions.MidlineLeft, FastMenuWidgets.TextBeige);
        }

        private static void SetAnchorRect(RectTransform rt, float minX, float minY, float maxX, float maxY)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void CycleSavedMap(int dir)
        {
            string profileId = CustomDragState.EftSession?.Profile?.Id ?? "default";
            var locs = PencilMapStore.GetSavedLocationsForProfile(profileId);
            if (locs.Count == 0) return;
            int idx = locs.FindIndex(l => l.Equals(_selectedLocationId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = 0;
            else idx = (idx + dir + locs.Count) % locs.Count;
            _selectedLocationId = locs[idx];
            _viewInitialized = false;
            Refresh();
        }

        public void CenterOnPlayer()
        {
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp == null) return;
            _centerX = mp.Position.x;
            _centerZ = mp.Position.z;
            _viewInitialized = true;
            _dirtyRender = true;
            RenderNow();
        }

        public void FitAllExplored()
        {
            if (_data == null || _data.VisitedCells.Count == 0)
            {
                _centerX = 0f;
                _centerZ = 0f;
                _pixelsPerMeter = 2.2f;
                _dirtyRender = true;
                RenderNow();
                return;
            }

            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var c in _data.VisitedCells)
            {
                float wx = c.Gx * PencilMapStore.CellSizeMeters;
                float wz = c.Gz * PencilMapStore.CellSizeMeters;
                if (wx < minX) minX = wx;
                if (wx > maxX) maxX = wx;
                if (wz < minZ) minZ = wz;
                if (wz > maxZ) maxZ = wz;
            }
            _centerX = (minX + maxX) * 0.5f;
            _centerZ = (minZ + maxZ) * 0.5f;
            float span = Mathf.Max(30f, Mathf.Max(maxX - minX, maxZ - minZ) * 1.25f);
            _pixelsPerMeter = Mathf.Clamp(TexSize / span, 0.35f, 8f);
            _viewInitialized = true;
            _dirtyRender = true;
            RenderNow();
        }

        public void Refresh()
        {
            if (_inRaidMode)
            {
                _data = PencilMapTracker.ActiveData;
                if (_data == null)
                {
                    var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                    var mp = gw?.MainPlayer;
                    string pid = mp?.Profile?.Id ?? CustomDragState.EftSession?.Profile?.Id ?? "default";
                    string lid = gw?.LocationId ?? PlayerPrefs.GetString("FastMenu_LastLocationId", "bigmap");
                    _data = PencilMapStore.Load(pid, lid);
                }
                if (!_viewInitialized)
                {
                    var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
                    if (mp != null)
                    {
                        _centerX = mp.Position.x;
                        _centerZ = mp.Position.z;
                        _viewInitialized = true;
                    }
                    else
                    {
                        FitAllExplored();
                    }
                }
            }
            else
            {
                string profileId = CustomDragState.EftSession?.Profile?.Id ?? "default";
                var savedLocs = PencilMapStore.GetSavedLocationsForProfile(profileId);
                string lastLoc = PencilMapStore.NormalizeLocationId(PlayerPrefs.GetString("FastMenu_LastLocationId", "bigmap"));
                if (string.IsNullOrEmpty(_selectedLocationId))
                    _selectedLocationId = savedLocs.Contains(lastLoc, StringComparer.OrdinalIgnoreCase)
                        ? lastLoc
                        : (savedLocs.Count > 0 ? savedLocs[0] : lastLoc);

                _data = PencilMapStore.Load(profileId, _selectedLocationId);
                if (!_viewInitialized)
                    FitAllExplored();
            }

            _dirtyRender = true;
            RenderNow();
        }

        private void Update()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_inRaidMode)
            {
                if (PencilMapTracker.Version != _lastTrackerVersion)
                {
                    _lastTrackerVersion = PencilMapTracker.Version;
                    _data = PencilMapTracker.ActiveData;
                    _dirtyRender = true;
                }
                if (Time.unscaledTime >= _nextLiveRefreshAt)
                {
                    _nextLiveRefreshAt = Time.unscaledTime + 0.12f;
                    if (_dirtyRender)
                        RenderNow();
                    else
                        UpdatePlayerArrowOnly();
                }
            }
            else if (_dirtyRender)
            {
                RenderNow();
            }
        }

        private void RenderNow()
        {
            _dirtyRender = false;
            if (_tex == null || _mapAreaRt == null) return;

            string locName = _data != null ? PencilMapStore.GetMapDisplayName(_data.LocationId) : Loc.T("Нет данных", "No Data");
            if (_titleTxt != null)
                _titleTxt.text = $"{Loc.Eft("MAP")}: <color=#F0E6D2>{locName}</color>";

            int visitedCount = _data?.VisitedCells?.Count ?? 0;
            int contCount = _data?.Containers?.Count ?? 0;
            int lootCount = _data?.FloorLoot?.Count ?? 0;
            int doorCount = _data?.LockedDoors?.Count ?? 0;
            if (_statsTxt != null)
            {
                _statsTxt.text =
                    $"<color=#E0C060>[□]</color> {Loc.T("Контейнеры", "Containers")}: {contCount}   " +
                    $"<color=#B8A860>[?]</color> {Loc.T("Может не быть", "Uncertain")}   " +
                    $"<color=#7CC850>[+]</color><color=#E0C060>[K]</color><color=#58D0E0>[◆]</color><color=#E89840>[▲]</color> {Loc.Eft("LootGeneric")}: {lootCount}   " +
                    $"<color=#E06058>[🔒]</color> {Loc.T("Двери", "Doors")}: {doorCount}   " +
                    $"<color=#8E897A>({Loc.T("Клеток", "Cells")}: {visitedCount}) • {Loc.T("ЛКМ: двигать | Колесо: зум", "LMB: pan | Wheel: zoom")}</color>";
            }

            // 1. Procedural paper + diagonal pencil hatch for unexplored area
            for (int py = 0; py < TexSize; py++)
            {
                int rowOff = py * TexSize;
                for (int px = 0; px < TexSize; px++)
                {
                    int hash = (px * 73856093 ^ py * 19349663) & 7;
                    bool hatch = ((px + py) % 9 == 0) && ((px ^ py) & 1) == 0;
                    byte r = (byte)(24 + hash + (hatch ? 6 : 0));
                    byte g = (byte)(22 + hash + (hatch ? 5 : 0));
                    byte b = (byte)(18 + (hash >> 1) + (hatch ? 4 : 0));
                    _pixels[rowOff + px] = new Color32(r, g, b, 255);
                }
            }

            if (_data != null && _data.VisitedCells.Count > 0)
            {
                var visitedMap = new Dictionary<long, float>(_data.VisitedCells.Count);
                foreach (var c in _data.VisitedCells)
                    visitedMap[PencilMapStore.CellKey(c.Gx, c.Gz)] = c.Y;

                float halfTex = TexSize * 0.5f;
                float invPpm = 1f / _pixelsPerMeter;
                float invCell = 1f / PencilMapStore.CellSizeMeters;

                // 2. Explored parchment cells + graphite pencil frontier outline
                for (int py = 0; py < TexSize; py++)
                {
                    float wz = _centerZ + (py - halfTex) * invPpm;
                    int gz = Mathf.FloorToInt(wz * invCell);
                    float localZ = wz * invCell - gz;
                    int rowOff = py * TexSize;

                    for (int px = 0; px < TexSize; px++)
                    {
                        float wx = _centerX + (px - halfTex) * invPpm;
                        int gx = Mathf.FloorToInt(wx * invCell);
                        long key = PencilMapStore.CellKey(gx, gz);
                        if (!visitedMap.TryGetValue(key, out float cellY)) continue;

                        float localX = wx * invCell - gx;
                        bool edge = false;
                        float borderBand = Mathf.Clamp(0.18f, 0.08f, 0.35f);
                        if (localX < borderBand && !visitedMap.ContainsKey(PencilMapStore.CellKey(gx - 1, gz))) edge = true;
                        else if (localX > 1f - borderBand && !visitedMap.ContainsKey(PencilMapStore.CellKey(gx + 1, gz))) edge = true;
                        else if (localZ < borderBand && !visitedMap.ContainsKey(PencilMapStore.CellKey(gx, gz - 1))) edge = true;
                        else if (localZ > 1f - borderBand && !visitedMap.ContainsKey(PencilMapStore.CellKey(gx, gz + 1))) edge = true;

                        if (edge)
                        {
                            _pixels[rowOff + px] = new Color32(142, 130, 104, 255);
                        }
                        else
                        {
                            int grain = ((px * 31 + py * 17) & 7);
                            int elev = Mathf.Clamp(Mathf.RoundToInt(cellY * 0.6f), -6, 10);
                            byte r = (byte)Mathf.Clamp(52 + grain + elev, 32, 82);
                            byte g = (byte)Mathf.Clamp(46 + grain + elev, 28, 74);
                            byte b = (byte)Mathf.Clamp(35 + (grain >> 1) + (elev >> 1), 22, 58);
                            _pixels[rowOff + px] = new Color32(r, g, b, 255);
                        }
                    }
                }

                // 3. Pencil path trail
                if (_showTrail && _data.Trail.Count > 1)
                {
                    var trailCol = new Color32(168, 152, 118, 255);
                    for (int i = 1; i < _data.Trail.Count; i++)
                    {
                        var a = _data.Trail[i - 1];
                        var b = _data.Trail[i];
                        float distSq = (b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z);
                        if (distSq > 25f * 25f) continue; // avoid connecting across raid restarts

                        int x0 = Mathf.RoundToInt(halfTex + (a.X - _centerX) * _pixelsPerMeter);
                        int y0 = Mathf.RoundToInt(halfTex + (a.Z - _centerZ) * _pixelsPerMeter);
                        int x1 = Mathf.RoundToInt(halfTex + (b.X - _centerX) * _pixelsPerMeter);
                        int y1 = Mathf.RoundToInt(halfTex + (b.Z - _centerZ) * _pixelsPerMeter);
                        DrawLine(x0, y0, x1, y1, trailCol);
                    }
                }
            }

            _tex.SetPixels32(_pixels);
            _tex.Apply(false);

            RebuildPins();
            UpdatePlayerArrowOnly();
        }

        private void DrawLine(int x0, int y0, int x1, int y1, Color32 col)
        {
            if ((x0 < -10 && x1 < -10) || (x0 > TexSize + 10 && x1 > TexSize + 10) ||
                (y0 < -10 && y1 < -10) || (y0 > TexSize + 10 && y1 > TexSize + 10))
                return;

            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            int guard = 0;
            while (guard++ < 1024)
            {
                if (x0 >= 0 && x0 < TexSize && y0 >= 0 && y0 < TexSize)
                    _pixels[y0 * TexSize + x0] = col;
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        private bool WorldToPinAnchored(float wx, float wz, out Vector2 normPos)
        {
            float nx = 0.5f + ((wx - _centerX) * _pixelsPerMeter) / TexSize;
            float ny = 0.5f + ((wz - _centerZ) * _pixelsPerMeter) / TexSize;
            normPos = new Vector2(nx, ny);
            return nx >= -0.02f && nx <= 1.02f && ny >= -0.02f && ny <= 1.02f;
        }

        private void RebuildPins()
        {
            for (int i = 0; i < _pinPool.Count; i++)
            {
                if (_pinPool[i] != null) Destroy(_pinPool[i]);
            }
            _pinPool.Clear();

            if (_data == null || _pinLayerRt == null) return;

            if (_showContainers)
            {
                foreach (var c in _data.Containers.Values)
                {
                    if (c == null || !WorldToPinAnchored(c.X, c.Z, out var np)) continue;
                    string sym = c.Uncertain ? "□?" : "□";
                    Color col = c.Uncertain ? new Color(0.75f, 0.70f, 0.45f, 0.85f) : new Color(0.92f, 0.78f, 0.42f, 1f);
                    string tip = c.Uncertain
                        ? $"<color=#E0C060>{c.Name}</color>\n<color=#B8A860>? {Loc.T("Может быть здесь (не было в последнем обходе)", "May spawn here (absent on last check)")}</color>"
                        : $"<color=#E0C060>{c.Name}</color>\n{Loc.T("Контейнер", "Container")}";
                    SpawnPin(np, sym, col, 13f, tip);
                }
            }

            if (_showLoot)
            {
                foreach (var l in _data.FloorLoot.Values)
                {
                    if (l == null || !WorldToPinAnchored(l.X, l.Z, out var np)) continue;
                    (string sym, Color col, string catName) = l.Category switch
                    {
                        MapLootCategory.Medical => ("+", new Color(0.45f, 0.86f, 0.45f, 1f), Loc.T("Медицина", "Medical")),
                        MapLootCategory.Keys => ("K", new Color(0.96f, 0.84f, 0.25f, 1f), Loc.Eft("storyteller_HasTheKey")),
                        MapLootCategory.Valuables => ("◆", new Color(0.35f, 0.85f, 0.94f, 1f), Loc.T("Ценности/Бартер", "Valuables/Barter")),
                        MapLootCategory.AmmoWeapon => ("▲", new Color(0.94f, 0.62f, 0.28f, 1f), Loc.T("Оружие/Патроны", "Weapon/Ammo")),
                        MapLootCategory.Provisions => ("●", new Color(0.48f, 0.72f, 0.96f, 1f), Loc.T("Провизия", "Provisions")),
                        _ => ("•", new Color(0.82f, 0.78f, 0.70f, 1f), Loc.Eft("UI/Quest/Reward/ItemCaption"))
                    };
                    if (l.Uncertain)
                    {
                        sym += "?";
                        col.a = 0.72f;
                    }
                    string tip = l.Uncertain
                        ? $"<color=#E0C060>{l.Label}</color> ({catName})\n<color=#B8A860>? {Loc.T("Точка спавна лута", "Floor loot spawn")}</color>"
                        : $"<color=#E0C060>{l.Label}</color> ({catName})";
                    SpawnPin(np, sym, col, 12f, tip);
                }
            }

            if (_showDoors)
            {
                foreach (var d in _data.LockedDoors.Values)
                {
                    if (d == null || !WorldToPinAnchored(d.X, d.Z, out var np)) continue;
                    string sym = d.CurrentlyUnlocked ? "🔓" : "🔒";
                    Color col = d.CurrentlyUnlocked ? new Color(0.55f, 0.85f, 0.50f, 1f) : new Color(0.94f, 0.42f, 0.38f, 1f);
                    string tip = $"<color=#E86860>{Loc.T("Закрытая дверь", "Locked Door")}</color>\n{Loc.Eft("storyteller_HasTheKey")}: <color=#E0C060>{d.KeyName}</color>";
                    SpawnPin(np, sym, col, 13f, tip);
                }
            }
        }

        private void SpawnPin(Vector2 normPos, string symbol, Color color, float fontSize, string tooltip)
        {
            var go = new GameObject("MapPin", typeof(RectTransform), typeof(Image), typeof(HideoutReqHover));
            go.transform.SetParent(_pinLayerRt, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = normPos;
            rt.anchorMax = normPos;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(20f, 20f);

            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.06f, 0.05f, 0.72f);

            var txt = FastMenuWidgets.CreateText(go.transform, _font, symbol, fontSize,
                Vector2.zero, Vector2.one, TextAlignmentOptions.Center, color);
            txt.raycastTarget = false;

            var hov = go.GetComponent<HideoutReqHover>();
            hov.CanvasRoot = _canvasRoot;
            hov.Font = _font;
            hov.Text = tooltip;

            _pinPool.Add(go);
        }

        private void UpdatePlayerArrowOnly()
        {
            if (!_inRaidMode || _pinLayerRt == null) return;
            var mp = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (mp == null)
            {
                if (_playerArrowRt != null) _playerArrowRt.gameObject.SetActive(false);
                return;
            }

            if (_playerArrowRt == null)
            {
                var go = new GameObject("PlayerArrow", typeof(RectTransform));
                go.transform.SetParent(_pinLayerRt, false);
                _playerArrowRt = go.GetComponent<RectTransform>();
                _playerArrowRt.pivot = new Vector2(0.5f, 0.5f);
                _playerArrowRt.sizeDelta = new Vector2(24f, 24f);
                var txt = FastMenuWidgets.CreateText(go.transform, _font, "▲", 16f,
                    Vector2.zero, Vector2.one, TextAlignmentOptions.Center, new Color(1f, 0.88f, 0.28f, 1f));
                txt.raycastTarget = false;
            }

            if (WorldToPinAnchored(mp.Position.x, mp.Position.z, out var np))
            {
                _playerArrowRt.gameObject.SetActive(true);
                _playerArrowRt.anchorMin = np;
                _playerArrowRt.anchorMax = np;
                _playerArrowRt.anchoredPosition = Vector2.zero;
                _playerArrowRt.localEulerAngles = new Vector3(0f, 0f, -mp.Transform.eulerAngles.y);
                _playerArrowRt.SetAsLastSibling();
            }
            else
            {
                _playerArrowRt.gameObject.SetActive(false);
            }
        }
    }
}
