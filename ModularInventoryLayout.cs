using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FastMenu
{
    /// <summary>
    /// Modular UI layout engine for draggable inventory sub-blocks (e.g. tactical rig pockets):
    /// - Magnetic edge/axis snapping within a resolution-scaled threshold.
    /// - Hard AABB collision resolution preventing any block overlap (preserving scaled gap).
    /// - Real-time union-of-rectangles (orthogonal polygon) background fill & contour border meshes.
    /// - Live cross-window synchronization for the same container template (ScopeKey).
    /// - Explicit Edit Mode toggle (blocks item interaction while dragging whole compartments).
    /// </summary>
    internal static class ModularInventoryLayout
    {
        public const float BaseGapPx = 3f;
        public const float BaseSnapThresholdPx = 12f;
        public const float BaseSlotSizePx = 50f;
        public const float MaxNeighborSlots = 6f;
        public const float BasePaddingPx = 4f;

        /// <summary>
        /// True when an item should use modular compartment dragging & polygonal union frame:
        /// all tactical vests, plus any backpack/pouch/container with 2+ grids.
        /// </summary>
        public static bool IsModularContainer(EFT.InventoryLogic.Item? item)
        {
            if (item is not EFT.InventoryLogic.CompoundItem ci || ci.Grids == null || ci.Grids.Length == 0)
                return false;
            if (item is EFT.InventoryLogic.Vest)
                return true;
            return ci.Grids.Length > 1;
        }

        /// <summary>Fired when any host moves blocks for a ScopeKey (args: scopeKey, sourceHost).</summary>
        public static event Action<string, ModularLayoutHost?>? OnLayoutChanged;

        /// <summary>Fired when Edit Mode changes for a ScopeKey (args: scopeKey, isEditing).</summary>
        public static event Action<string, bool>? OnEditModeChanged;

        /// <summary>Fired when user confirms resetting a ScopeKey back to its default positions.</summary>
        public static event Action<string>? OnLayoutResetRequested;

        private static readonly HashSet<string> _editingScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Dictionary<string, Vector2>> _livePositions =
            new Dictionary<string, Dictionary<string, Vector2>>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<ModularLayoutHost> _activeHosts = new List<ModularLayoutHost>();

        public static bool IsAnyEditMode => _editingScopes.Count > 0;

        public static void RegisterActiveHost(ModularLayoutHost host)
        {
            if (host != null && !_activeHosts.Contains(host))
                _activeHosts.Add(host);
        }

        public static void UnregisterActiveHost(ModularLayoutHost host)
        {
            if (host == null) return;
            _activeHosts.Remove(host);

            // If no active window remains for this scope (e.g. rig closed/collapsed), exit edit mode
            if (!string.IsNullOrEmpty(host.ScopeKey) && IsEditMode(host.ScopeKey))
            {
                bool anyLeft = false;
                for (int i = 0; i < _activeHosts.Count; i++)
                {
                    var h = _activeHosts[i];
                    if (h != null && h.gameObject.activeInHierarchy &&
                        string.Equals(h.ScopeKey, host.ScopeKey, StringComparison.OrdinalIgnoreCase))
                    {
                        anyLeft = true;
                        break;
                    }
                }
                if (!anyLeft)
                    SetEditMode(host.ScopeKey, false);
            }
        }

        public static void ClearAllSelections()
        {
            for (int i = 0; i < _activeHosts.Count; i++)
            {
                if (_activeHosts[i] != null)
                    _activeHosts[i].ClearSelection();
            }
        }

        public static void SelectBlocksInOverlayRect(RectTransform overlayRt, Rect selRect, bool additive)
        {
            var corners = new Vector3[4];
            for (int h = 0; h < _activeHosts.Count; h++)
            {
                var host = _activeHosts[h];
                if (host == null || !host.gameObject.activeInHierarchy) continue;
                if (!IsEditMode(host.ScopeKey)) continue;
                host.ApplyBoxSelection(overlayRt, selRect, additive, corners);
            }
        }

        public static bool IsEditMode(string? scopeKey)
        {
            if (string.IsNullOrEmpty(scopeKey)) return false;
            return _editingScopes.Contains(scopeKey!);
        }

        public static void SetEditMode(string? scopeKey, bool editing)
        {
            if (string.IsNullOrEmpty(scopeKey)) return;
            if (editing)
            {
                // Only one rig template can be in edit mode at a time — close any other active edit scope
                var toClose = new List<string>();
                foreach (var s in _editingScopes)
                {
                    if (!string.Equals(s, scopeKey, StringComparison.OrdinalIgnoreCase))
                        toClose.Add(s);
                }
                for (int i = 0; i < toClose.Count; i++)
                {
                    _editingScopes.Remove(toClose[i]);
                    OnEditModeChanged?.Invoke(toClose[i], false);
                }

                if (_editingScopes.Add(scopeKey!))
                    OnEditModeChanged?.Invoke(scopeKey!, true);
            }
            else
            {
                if (_editingScopes.Remove(scopeKey!))
                    OnEditModeChanged?.Invoke(scopeKey!, false);
            }
        }

        public static void ToggleEditMode(string? scopeKey)
        {
            if (string.IsNullOrEmpty(scopeKey)) return;
            SetEditMode(scopeKey, !IsEditMode(scopeKey));
        }

        public static void SetLivePosition(string scopeKey, string blockId, Vector2 pos)
        {
            if (string.IsNullOrEmpty(scopeKey) || string.IsNullOrEmpty(blockId)) return;
            if (!_livePositions.TryGetValue(scopeKey, out var map))
            {
                map = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
                _livePositions[scopeKey] = map;
            }
            map[blockId] = pos;
        }

        public static bool TryGetLivePosition(string scopeKey, string blockId, out Vector2 pos)
        {
            if (!string.IsNullOrEmpty(scopeKey) && _livePositions.TryGetValue(scopeKey, out var map) &&
                map.TryGetValue(blockId, out pos))
            {
                return true;
            }
            pos = Vector2.zero;
            return false;
        }

        public static void NotifyLayoutChanged(string scopeKey, ModularLayoutHost? source)
        {
            if (string.IsNullOrEmpty(scopeKey)) return;
            OnLayoutChanged?.Invoke(scopeKey, source);
        }

        /// <summary>
        /// Project-wide resolution compensation rule (matches FastMenuWidgets.PackContainerGrids):
        /// keeps visual gaps consistent on smaller resolutions and prevents collapse on larger ones.
        /// </summary>
        public static float GetScaleComp()
        {
            return Screen.height > 0 && Screen.height < 1080 ? (1080f / Screen.height) : 1f;
        }

        public static float EffectiveGap => Mathf.Max(1f, BaseGapPx * GetScaleComp());
        public static float EffectiveSnapThreshold => Mathf.Max(4f, BaseSnapThresholdPx * GetScaleComp());
        public static float EffectivePadding => Mathf.Max(2f, BasePaddingPx * GetScaleComp());

        public struct OrthoSegment
        {
            public float X0, Y0, X1, Y1;
            public bool IsHorizontal;
            public OrthoSegment(float x0, float y0, float x1, float y1, bool isHorizontal)
            {
                X0 = x0; Y0 = y0; X1 = x1; Y1 = y1;
                IsHorizontal = isHorizontal;
            }
        }

        /// <summary>
        /// Computes the exact orthogonal union of rectangles via coordinate compression.
        /// Returns merged filled rectangles (for fill mesh) and merged outer boundary segments (for border mesh).
        /// Coordinates use standard UI local space (X right, Y up).
        /// </summary>
        public static void ComputeUnionPolygon(
            IReadOnlyList<Rect> inputRects,
            List<Rect> outFilledRects,
            List<OrthoSegment> outBorderSegments)
        {
            outFilledRects.Clear();
            outBorderSegments.Clear();

            int n = inputRects.Count;
            if (n == 0) return;

            var xs = new List<float>(n * 2);
            var ys = new List<float>(n * 2);
            const float eps = 0.05f;

            for (int i = 0; i < n; i++)
            {
                var r = inputRects[i];
                if (r.width <= eps || r.height <= eps) continue;
                xs.Add(r.xMin);
                xs.Add(r.xMax);
                ys.Add(r.yMin);
                ys.Add(r.yMax);
            }

            if (xs.Count < 2 || ys.Count < 2) return;

            SortAndDedupe(xs, eps);
            SortAndDedupe(ys, eps);

            int cols = xs.Count - 1;
            int rows = ys.Count - 1;
            if (cols <= 0 || rows <= 0) return;

            var grid = new bool[cols, rows];
            for (int i = 0; i < n; i++)
            {
                var r = inputRects[i];
                if (r.width <= eps || r.height <= eps) continue;
                for (int cx = 0; cx < cols; cx++)
                {
                    float mx = (xs[cx] + xs[cx + 1]) * 0.5f;
                    if (mx < r.xMin - eps || mx > r.xMax + eps) continue;
                    for (int ry = 0; ry < rows; ry++)
                    {
                        float my = (ys[ry] + ys[ry + 1]) * 0.5f;
                        if (my >= r.yMin - eps && my <= r.yMax + eps)
                            grid[cx, ry] = true;
                    }
                }
            }

            // Build horizontal runs per row for clean fill mesh (minimizes quad count)
            for (int ry = 0; ry < rows; ry++)
            {
                float y0 = ys[ry];
                float y1 = ys[ry + 1];
                int cx = 0;
                while (cx < cols)
                {
                    if (!grid[cx, ry]) { cx++; continue; }
                    int start = cx;
                    while (cx < cols && grid[cx, ry]) cx++;
                    outFilledRects.Add(Rect.MinMaxRect(xs[start], y0, xs[cx], y1));
                }
            }

            // Horizontal boundary segments (merged collinear runs)
            for (int ry = 0; ry <= rows; ry++)
            {
                float y = ys[ry];
                int cx = 0;
                while (cx < cols)
                {
                    bool below = ry > 0 && grid[cx, ry - 1];
                    bool above = ry < rows && grid[cx, ry];
                    if (below == above) { cx++; continue; }
                    int start = cx;
                    bool dir = above;
                    while (cx < cols)
                    {
                        bool b = ry > 0 && grid[cx, ry - 1];
                        bool a = ry < rows && grid[cx, ry];
                        if (b == a || a != dir) break;
                        cx++;
                    }
                    outBorderSegments.Add(new OrthoSegment(xs[start], y, xs[cx], y, true));
                }
            }

            // Vertical boundary segments (merged collinear runs)
            for (int cx = 0; cx <= cols; cx++)
            {
                float x = xs[cx];
                int ry = 0;
                while (ry < rows)
                {
                    bool left = cx > 0 && grid[cx - 1, ry];
                    bool right = cx < cols && grid[cx, ry];
                    if (left == right) { ry++; continue; }
                    int start = ry;
                    bool dir = right;
                    while (ry < rows)
                    {
                        bool l = cx > 0 && grid[cx - 1, ry];
                        bool r = cx < cols && grid[cx, ry];
                        if (l == r || r != dir) break;
                        ry++;
                    }
                    outBorderSegments.Add(new OrthoSegment(x, ys[start], x, ys[ry], false));
                }
            }
        }

        private static void SortAndDedupe(List<float> vals, float eps)
        {
            vals.Sort();
            int write = 0;
            for (int i = 0; i < vals.Count; i++)
            {
                if (write == 0 || Mathf.Abs(vals[i] - vals[write - 1]) > eps)
                {
                    vals[write++] = vals[i];
                }
            }
            if (write < vals.Count)
                vals.RemoveRange(write, vals.Count - write);
        }

        /// <summary>
        /// Checks whether two rects overlap or violate the minimum required gap.
        /// </summary>
        public static bool OverlapsWithGap(Rect a, Rect b, float gap)
        {
            return a.xMin < b.xMax + gap - 0.01f
                && a.xMax + gap - 0.01f > b.xMin
                && a.yMin < b.yMax + gap - 0.01f
                && a.yMax + gap - 0.01f > b.yMin;
        }

        /// <summary>
        /// Resolves hard AABB collisions for a moving rect against static rects.
        /// Pushes the moving rect along the axis of minimum penetration while enforcing `gap`.
        /// When `clampToOrigin` is true, keeps xMin >= 0 and yMax <= 0 (blocks can expand freely right/down, never over headers/left slot).
        /// </summary>
        public static Rect ResolveCollisions(Rect moving, IReadOnlyList<Rect> others, int selfIndex, float gap, int iterations = 6, bool clampToOrigin = false)
        {
            Rect r = clampToOrigin ? ClampToOrigin(moving) : moving;
            for (int iter = 0; iter < iterations; iter++)
            {
                bool anyPush = false;
                for (int i = 0; i < others.Count; i++)
                {
                    if (i == selfIndex) continue;
                    var o = others[i];
                    if (!OverlapsWithGap(r, o, gap)) continue;

                    float pushLeft = (o.xMin - gap) - r.xMax;
                    float pushRight = (o.xMax + gap) - r.xMin;
                    float pushDown = (o.yMin - gap) - r.yMax;
                    float pushUp = (o.yMax + gap) - r.yMin;

                    float dx = Mathf.Abs(pushLeft) < Mathf.Abs(pushRight) ? pushLeft : pushRight;
                    float dy = Mathf.Abs(pushDown) < Mathf.Abs(pushUp) ? pushDown : pushUp;

                    if (clampToOrigin)
                    {
                        if (r.x + dx < 0f) dx = pushRight;
                        if (r.yMax + dy > 0f) dy = pushDown;
                    }

                    if (Mathf.Abs(dx) <= Mathf.Abs(dy))
                        r.x += dx;
                    else
                        r.y += dy;

                    if (clampToOrigin)
                        r = ClampToOrigin(r);

                    anyPush = true;
                }
                if (!anyPush) break;
            }
            return clampToOrigin ? ClampToOrigin(r) : r;
        }

        public static Rect ClampToOrigin(Rect r)
        {
            if (r.x < 0f) r.x = 0f;
            if (r.yMax > 0f) r.y -= r.yMax;
            return r;
        }

        public static float RectEdgeDistance(Rect a, Rect b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax));
            float dy = Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Pulls `moving` back toward the nearest other block if its edge-to-edge distance exceeds `maxDist`.
        /// </summary>
        public static Rect ClampToMaxNeighborDistance(Rect moving, IReadOnlyList<Rect> others, int selfIndex, float maxDist)
        {
            if (maxDist <= 0f || others.Count <= 1) return moving;
            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < others.Count; i++)
            {
                if (i == selfIndex) continue;
                float d = RectEdgeDistance(moving, others[i]);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0 || bestDist <= maxDist) return moving;

            Rect target = others[bestIdx];
            float dx = 0f;
            if (moving.xMin > target.xMax) dx = moving.xMin - target.xMax;
            else if (moving.xMax < target.xMin) dx = moving.xMax - target.xMin;

            float dy = 0f;
            if (moving.yMin > target.yMax) dy = moving.yMin - target.yMax;
            else if (moving.yMax < target.yMin) dy = moving.yMax - target.yMin;

            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len <= 0.0001f || len <= maxDist) return moving;

            float pullBack = len - maxDist;
            moving.x -= (dx / len) * pullBack;
            moving.y -= (dy / len) * pullBack;
            return moving;
        }

        /// <summary>
        /// Applies magnetic edge-to-edge snapping (with `gap`) and edge-alignment snapping
        /// when the moving rect approaches neighboring blocks within `threshold`.
        /// </summary>
        public static Rect ApplyMagneticSnap(Rect moving, IReadOnlyList<Rect> others, int selfIndex, float gap, float threshold)
        {
            float bestDx = threshold + 1f;
            float snapDx = 0f;
            float bestDy = threshold + 1f;
            float snapDy = 0f;

            for (int i = 0; i < others.Count; i++)
            {
                if (i == selfIndex) continue;
                var o = others[i];

                float yOverlapOrNear = Mathf.Min(moving.yMax, o.yMax) - Mathf.Max(moving.yMin, o.yMin);
                if (yOverlapOrNear > -threshold * 2f)
                {
                    TrySnap(moving.xMax, o.xMin - gap, ref bestDx, ref snapDx);
                    TrySnap(moving.xMin, o.xMax + gap, ref bestDx, ref snapDx);
                    TrySnap(moving.xMin, o.xMin, ref bestDx, ref snapDx);
                    TrySnap(moving.xMax, o.xMax, ref bestDx, ref snapDx);
                }

                float xOverlapOrNear = Mathf.Min(moving.xMax, o.xMax) - Mathf.Max(moving.xMin, o.xMin);
                if (xOverlapOrNear > -threshold * 2f)
                {
                    TrySnap(moving.yMax, o.yMin - gap, ref bestDy, ref snapDy);
                    TrySnap(moving.yMin, o.yMax + gap, ref bestDy, ref snapDy);
                    TrySnap(moving.yMin, o.yMin, ref bestDy, ref snapDy);
                    TrySnap(moving.yMax, o.yMax, ref bestDy, ref snapDy);
                }
            }

            if (bestDx <= threshold) moving.x += snapDx;
            if (bestDy <= threshold) moving.y += snapDy;
            return moving;
        }

        private static void TrySnap(float movingEdge, float targetEdge, ref float bestAbsDist, ref float bestDelta)
        {
            float d = targetEdge - movingEdge;
            float ad = Mathf.Abs(d);
            if (ad < bestAbsDist)
            {
                bestAbsDist = ad;
                bestDelta = d;
            }
        }

        public static string BuildPrefsKey(string scopeKey, string blockId)
        {
            return $"FastMenu_ModRig_{scopeKey}_{blockId}";
        }

        public static bool TryLoadBlockPos(string scopeKey, string blockId, out Vector2 pos)
        {
            if (TryGetLivePosition(scopeKey, blockId, out pos))
                return true;

            string kx = BuildPrefsKey(scopeKey, blockId) + "_X";
            string ky = BuildPrefsKey(scopeKey, blockId) + "_Y";
            if (PlayerPrefs.HasKey(kx) && PlayerPrefs.HasKey(ky))
            {
                pos = new Vector2(PlayerPrefs.GetFloat(kx), PlayerPrefs.GetFloat(ky));
                SetLivePosition(scopeKey, blockId, pos);
                return true;
            }
            pos = Vector2.zero;
            return false;
        }

        public static void SaveBlockPos(string scopeKey, string blockId, Vector2 pos)
        {
            SetLivePosition(scopeKey, blockId, pos);
            string kx = BuildPrefsKey(scopeKey, blockId) + "_X";
            string ky = BuildPrefsKey(scopeKey, blockId) + "_Y";
            PlayerPrefs.SetFloat(kx, pos.x);
            PlayerPrefs.SetFloat(ky, pos.y);
        }

        public static void ClearSavedLayout(string scopeKey, IEnumerable<string> blockIds)
        {
            _livePositions.Remove(scopeKey);
            foreach (var id in blockIds)
            {
                PlayerPrefs.DeleteKey(BuildPrefsKey(scopeKey, id) + "_X");
                PlayerPrefs.DeleteKey(BuildPrefsKey(scopeKey, id) + "_Y");
            }
            PlayerPrefs.Save();
            NotifyLayoutChanged(scopeKey, null);
        }

        public static void ResetScopeToDefault(string scopeKey)
        {
            if (string.IsNullOrEmpty(scopeKey)) return;
            _livePositions.Remove(scopeKey);
            OnLayoutResetRequested?.Invoke(scopeKey);
        }

        public static void AttachRightClickReset(Button? btn, string scopeKey, Transform? dialogParent, TMPro.TMP_FontAsset? font)
        {
            if (btn == null || string.IsNullOrEmpty(scopeKey)) return;
            var rc = btn.gameObject.GetComponent<ModularEditButtonRightClick>() ?? btn.gameObject.AddComponent<ModularEditButtonRightClick>();
            rc.ScopeKey = scopeKey;
            rc.DialogParent = dialogParent;
            rc.Font = font;
        }

        public static void ShowResetConfirmDialog(Transform? parent, TMPro.TMP_FontAsset? font, string scopeKey)
        {
            if (parent == null || string.IsNullOrEmpty(scopeKey)) return;

            var existing = parent.Find("ModularResetConfirmDialog");
            if (existing != null)
                UnityEngine.Object.Destroy(existing.gameObject);

            var overlay = new GameObject("ModularResetConfirmDialog", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(parent, false);
            overlay.transform.SetAsLastSibling();
            var ort = overlay.GetComponent<RectTransform>();
            ort.anchorMin = Vector2.zero;
            ort.anchorMax = Vector2.one;
            ort.offsetMin = Vector2.zero;
            ort.offsetMax = Vector2.zero;
            var oimg = overlay.GetComponent<Image>();
            oimg.color = new Color(0f, 0f, 0f, 0.45f);
            oimg.raycastTarget = true;

            var box = FastMenuWidgets.CreatePanel("Box", overlay.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Color(0.06f, 0.065f, 0.075f, 0.98f), FastMenuWidgets.BorderOlive);
            var brt = box.GetComponent<RectTransform>();
            brt.sizeDelta = new Vector2(360f, 124f);
            brt.anchoredPosition = Vector2.zero;

            FastMenuWidgets.CreateText(box.transform, font,
                Loc.T("Сбросить отделы на стандартные позиции?", "Reset compartments to default positions?"),
                13f, new Vector2(0.06f, 0.46f), new Vector2(0.94f, 0.90f),
                TMPro.TextAlignmentOptions.Center, FastMenuWidgets.TextGold);

            var yesBtn = FastMenuWidgets.CreateButton(box.transform, font,
                Loc.T("ДА", "YES"), 12f,
                FastMenuWidgets.BtnDanger, Color.white,
                () =>
                {
                    ResetScopeToDefault(scopeKey);
                    UnityEngine.Object.Destroy(overlay);
                });
            var yrt = yesBtn.GetComponent<RectTransform>();
            yrt.anchorMin = new Vector2(0.10f, 0.12f);
            yrt.anchorMax = new Vector2(0.46f, 0.40f);
            yrt.offsetMin = Vector2.zero;
            yrt.offsetMax = Vector2.zero;

            var noBtn = FastMenuWidgets.CreateButton(box.transform, font,
                Loc.T("НЕТ", "NO"), 12f,
                FastMenuWidgets.BtnNormal, FastMenuWidgets.TextBeige,
                () => UnityEngine.Object.Destroy(overlay));
            var nrt = noBtn.GetComponent<RectTransform>();
            nrt.anchorMin = new Vector2(0.54f, 0.12f);
            nrt.anchorMax = new Vector2(0.90f, 0.40f);
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Styles an edit toggle button to clearly show whether compartment editing is active.
        /// </summary>
        public static void ApplyEditButtonStyle(Button? btn, bool isEditing)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            var txt = btn.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            if (img != null)
            {
                img.color = isEditing
                    ? new Color(0.55f, 0.42f, 0.14f, 0.96f)
                    : FastMenuWidgets.BtnNormal;
            }
            if (txt != null)
            {
                txt.text = isEditing ? Loc.T("ГОТОВО", "DONE") : Loc.T("СЕТКА", "EDIT");
                txt.color = isEditing ? Color.white : FastMenuWidgets.TextGold;
            }
        }
    }

    /// <summary>
    /// Procedural UI Graphic that renders the exact union of rectangles (orthogonal polygon)
    /// without any grey bounding-box filler in empty corners.
    /// </summary>
    internal class ModularPolygonFillGraphic : MaskableGraphic
    {
        private readonly List<Rect> _rects = new List<Rect>();

        public void SetRects(IReadOnlyList<Rect> filledRects)
        {
            _rects.Clear();
            for (int i = 0; i < filledRects.Count; i++)
                _rects.Add(filledRects[i]);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_rects.Count == 0) return;

            Color32 col = color;
            for (int i = 0; i < _rects.Count; i++)
            {
                var r = _rects[i];
                int idx = vh.currentVertCount;
                vh.AddVert(new Vector3(r.xMin, r.yMin), col, Vector2.zero);
                vh.AddVert(new Vector3(r.xMin, r.yMax), col, Vector2.up);
                vh.AddVert(new Vector3(r.xMax, r.yMax), col, Vector2.one);
                vh.AddVert(new Vector3(r.xMax, r.yMin), col, Vector2.right);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
        }
    }

    /// <summary>
    /// Procedural UI Graphic that renders a crisp orthogonal border outline around
    /// the union-of-rectangles polygon (following L-shapes, steps, and cutouts).
    /// </summary>
    internal class ModularPolygonBorderGraphic : MaskableGraphic
    {
        private readonly List<ModularInventoryLayout.OrthoSegment> _segments = new List<ModularInventoryLayout.OrthoSegment>();
        public float Thickness = 1.5f;

        public void SetSegments(IReadOnlyList<ModularInventoryLayout.OrthoSegment> segments, float thickness = 1.5f)
        {
            _segments.Clear();
            for (int i = 0; i < segments.Count; i++)
                _segments.Add(segments[i]);
            Thickness = Mathf.Max(1f, thickness);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_segments.Count == 0) return;

            Color32 col = color;
            float half = Thickness * 0.5f;

            for (int i = 0; i < _segments.Count; i++)
            {
                var s = _segments[i];
                float x0, y0, x1, y1;
                if (s.IsHorizontal)
                {
                    x0 = s.X0 - half;
                    x1 = s.X1 + half;
                    y0 = s.Y0 - half;
                    y1 = s.Y0 + half;
                }
                else
                {
                    x0 = s.X0 - half;
                    x1 = s.X0 + half;
                    y0 = s.Y0 - half;
                    y1 = s.Y1 + half;
                }

                int idx = vh.currentVertCount;
                vh.AddVert(new Vector3(x0, y0), col, Vector2.zero);
                vh.AddVert(new Vector3(x0, y1), col, Vector2.up);
                vh.AddVert(new Vector3(x1, y1), col, Vector2.one);
                vh.AddVert(new Vector3(x1, y0), col, Vector2.right);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
        }
    }

    /// <summary>
    /// Host controller managing a set of modular draggable blocks (rig grids) inside a parent RectTransform.
    /// Maintains magnetic snapping, hard AABB collision resolution, PlayerPrefs persistence,
    /// live cross-window sync, explicit edit mode overlays, and real-time polygonal fill & border graphics.
    /// </summary>
    internal class ModularLayoutHost : MonoBehaviour
    {
        public string ScopeKey = "";
        public float BorderThickness = 1.5f;
        public float SlotSize = ModularInventoryLayout.BaseSlotSizePx;
        public Color FillColor = new Color(0.04f, 0.045f, 0.05f, 0.94f);
        public Color BorderColor = new Color(0.42f, 0.45f, 0.30f, 1f);
        public Action<Rect>? OnBoundsChanged { get; set; }
        public Action<bool>? OnEditStateChanged { get; set; }

        private readonly List<BlockEntry> _blocks = new List<BlockEntry>();
        private readonly List<Rect> _paddedRects = new List<Rect>();
        private readonly List<Rect> _rawRects = new List<Rect>();
        private readonly List<Rect> _filledRects = new List<Rect>();
        private readonly List<ModularInventoryLayout.OrthoSegment> _borderSegments = new List<ModularInventoryLayout.OrthoSegment>();

        private ModularPolygonFillGraphic? _fillGraphic;
        private ModularPolygonBorderGraphic? _borderGraphic;
        private readonly HashSet<int> _selectedIndices = new HashSet<int>();
        private bool _initialized;

        public bool IsBlockSelected(int idx) => _selectedIndices.Contains(idx);

        public void ClearSelection()
        {
            if (_selectedIndices.Count == 0) return;
            _selectedIndices.Clear();
            RefreshOverlayVisuals();
        }

        public void SelectSingle(int idx)
        {
            _selectedIndices.Clear();
            if (idx >= 0 && idx < _blocks.Count)
                _selectedIndices.Add(idx);
            RefreshOverlayVisuals();
        }

        public void ToggleSelection(int idx)
        {
            if (idx < 0 || idx >= _blocks.Count) return;
            if (!_selectedIndices.Add(idx))
                _selectedIndices.Remove(idx);
            RefreshOverlayVisuals();
        }

        public void ApplyBoxSelection(RectTransform overlayRt, Rect selRect, bool additive, Vector3[] corners)
        {
            if (!additive)
                _selectedIndices.Clear();

            for (int i = 0; i < _blocks.Count; i++)
            {
                var rt = _blocks[i].RectTransform;
                if (rt == null) continue;
                rt.GetWorldCorners(corners);
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 lp = overlayRt.InverseTransformPoint(corners[c]);
                    if (lp.x < minX) minX = lp.x;
                    if (lp.x > maxX) maxX = lp.x;
                    if (lp.y < minY) minY = lp.y;
                    if (lp.y > maxY) maxY = lp.y;
                }
                var bRect = new Rect(minX, minY, maxX - minX, maxY - minY);
                if (bRect.Overlaps(selRect))
                    _selectedIndices.Add(i);
            }
            RefreshOverlayVisuals();
        }

        private void RefreshOverlayVisuals()
        {
            bool editing = ModularInventoryLayout.IsEditMode(ScopeKey);
            Color normalFill = new Color(0.90f, 0.72f, 0.22f, 0.14f);
            Color selectedFill = new Color(0.22f, 0.68f, 0.88f, 0.28f);
            for (int i = 0; i < _blocks.Count; i++)
            {
                var ov = _blocks[i].DragOverlay;
                if (ov == null) continue;
                ov.SetActive(editing);
                var img = ov.GetComponent<Image>();
                if (img != null)
                    img.color = _selectedIndices.Contains(i) ? selectedFill : normalFill;
                if (editing)
                    ov.transform.SetAsLastSibling();
            }
        }

        public sealed class BlockEntry
        {
            public string BlockId = "";
            public RectTransform RectTransform = null!;
            public Vector2 DefaultPos;
            public Vector2 Size;
            public GameObject? DragOverlay;
        }

        private void OnEnable()
        {
            ModularInventoryLayout.RegisterActiveHost(this);
            ModularInventoryLayout.OnLayoutChanged -= HandleExternalLayoutChanged;
            ModularInventoryLayout.OnLayoutChanged += HandleExternalLayoutChanged;
            ModularInventoryLayout.OnEditModeChanged -= HandleExternalEditModeChanged;
            ModularInventoryLayout.OnEditModeChanged += HandleExternalEditModeChanged;
            ModularInventoryLayout.OnLayoutResetRequested -= HandleLayoutResetRequested;
            ModularInventoryLayout.OnLayoutResetRequested += HandleLayoutResetRequested;
        }

        private void OnDisable()
        {
            ModularInventoryLayout.UnregisterActiveHost(this);
            ModularInventoryLayout.OnLayoutChanged -= HandleExternalLayoutChanged;
            ModularInventoryLayout.OnEditModeChanged -= HandleExternalEditModeChanged;
            ModularInventoryLayout.OnLayoutResetRequested -= HandleLayoutResetRequested;
        }

        private void HandleLayoutResetRequested(string scopeKey)
        {
            if (string.IsNullOrEmpty(ScopeKey) || !string.Equals(ScopeKey, scopeKey, StringComparison.OrdinalIgnoreCase)) return;

            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                PlayerPrefs.DeleteKey(ModularInventoryLayout.BuildPrefsKey(ScopeKey, b.BlockId) + "_X");
                PlayerPrefs.DeleteKey(ModularInventoryLayout.BuildPrefsKey(ScopeKey, b.BlockId) + "_Y");
                if (b.RectTransform != null)
                    b.RectTransform.anchoredPosition = b.DefaultPos;
            }
            PlayerPrefs.Save();
            RebuildPolygon();
        }

        private void HandleExternalLayoutChanged(string scopeKey, ModularLayoutHost? source)
        {
            if (source == this) return;
            if (string.IsNullOrEmpty(ScopeKey) || !string.Equals(ScopeKey, scopeKey, StringComparison.OrdinalIgnoreCase)) return;
            if (!_initialized) return;

            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (b.RectTransform == null) continue;
                if (ModularInventoryLayout.TryGetLivePosition(ScopeKey, b.BlockId, out var livePos))
                    b.RectTransform.anchoredPosition = livePos;
            }
            RebuildPolygon();
        }

        private void HandleExternalEditModeChanged(string scopeKey, bool editing)
        {
            if (string.IsNullOrEmpty(ScopeKey) || !string.Equals(ScopeKey, scopeKey, StringComparison.OrdinalIgnoreCase)) return;
            ApplyEditModeVisuals(editing);
            OnEditStateChanged?.Invoke(editing);
        }

        public void ApplyEditModeVisuals(bool editing)
        {
            if (!editing)
                _selectedIndices.Clear();
            RefreshOverlayVisuals();
            if (_borderGraphic != null)
            {
                _borderGraphic.color = editing
                    ? new Color(0.88f, 0.72f, 0.25f, 1f)
                    : BorderColor;
                _borderGraphic.transform.SetAsLastSibling();
            }
        }

        public void EnsureGraphics()
        {
            if (!_fillGraphic)
            {
                var existing = transform.Find("ModularPolyFill");
                if (existing != null)
                    _fillGraphic = existing.GetComponent<ModularPolygonFillGraphic>();
            }
            if (!_fillGraphic)
            {
                var fillGo = new GameObject("ModularPolyFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(ModularPolygonFillGraphic));
                fillGo.transform.SetParent(transform, false);
                fillGo.transform.SetAsFirstSibling();
                var frt = fillGo.GetComponent<RectTransform>();
                frt.anchorMin = new Vector2(0f, 1f);
                frt.anchorMax = new Vector2(0f, 1f);
                frt.pivot = new Vector2(0f, 1f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = Vector2.zero;
                _fillGraphic = fillGo.GetComponent<ModularPolygonFillGraphic>();
                _fillGraphic.color = FillColor;
                _fillGraphic.raycastTarget = false;
            }
            if (!_borderGraphic)
            {
                var existing = transform.Find("ModularPolyBorder");
                if (existing != null)
                    _borderGraphic = existing.GetComponent<ModularPolygonBorderGraphic>();
            }
            if (!_borderGraphic)
            {
                var borderGo = new GameObject("ModularPolyBorder", typeof(RectTransform), typeof(CanvasRenderer), typeof(ModularPolygonBorderGraphic));
                borderGo.transform.SetParent(transform, false);
                borderGo.transform.SetAsLastSibling();
                var brt = borderGo.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0f, 1f);
                brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = Vector2.zero;
                brt.sizeDelta = Vector2.zero;
                _borderGraphic = borderGo.GetComponent<ModularPolygonBorderGraphic>();
                _borderGraphic.color = BorderColor;
                _borderGraphic.raycastTarget = false;
            }
        }

        public void ClearBlocks()
        {
            _blocks.Clear();
            _initialized = false;
            RebuildPolygon();
        }

        /// <summary>
        /// Registers a compartment block with NO header bar.
        /// Creates a full-block transparent drag overlay active only when Edit Mode is enabled.
        /// </summary>
        public void RegisterBlock(string blockId, RectTransform rt, Vector2 defaultPos, Vector2 size)
        {
            EnsureGraphics();

            var ovGo = new GameObject("ModEditOverlay", typeof(RectTransform), typeof(Image));
            ovGo.transform.SetParent(rt, false);
            var ovRt = ovGo.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero;
            ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero;
            ovRt.offsetMax = Vector2.zero;

            var ovImg = ovGo.GetComponent<Image>();
            ovImg.color = new Color(0.90f, 0.72f, 0.22f, 0.14f);
            ovImg.raycastTarget = true;
            FastMenuWidgets.AttachCrispRectBorder(ovGo.transform, new Color(0.92f, 0.75f, 0.28f, 0.85f), 1.5f);

            var entry = new BlockEntry
            {
                BlockId = blockId,
                RectTransform = rt,
                DefaultPos = defaultPos,
                Size = size,
                DragOverlay = ovGo
            };
            int index = _blocks.Count;
            _blocks.Add(entry);

            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = size;
            rt.anchoredPosition = defaultPos;

            var handle = ovGo.AddComponent<ModularBlockDragHandle>();
            handle.Host = this;
            handle.BlockIndex = index;

            ovGo.SetActive(ModularInventoryLayout.IsEditMode(ScopeKey));
        }

        /// <summary>
        /// Loads saved/live positions, resolves any overlaps automatically (e.g. after resolution change),
        /// applies current edit mode state, and builds the initial polygon frame.
        /// </summary>
        public void FinalizeAndResolveOverlaps()
        {
            if (_blocks.Count == 0)
            {
                RebuildPolygon();
                return;
            }

            float gap = ModularInventoryLayout.EffectiveGap;

            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (!string.IsNullOrEmpty(ScopeKey) && ModularInventoryLayout.TryLoadBlockPos(ScopeKey, b.BlockId, out var saved))
                    b.RectTransform.anchoredPosition = saved;
                else
                    b.RectTransform.anchoredPosition = b.DefaultPos;
            }

            SyncRawRects();
            bool movedAny = false;
            for (int i = 0; i < _blocks.Count; i++)
            {
                var before = _rawRects[i];
                var resolved = ModularInventoryLayout.ResolveCollisions(before, _rawRects, i, gap, iterations: 10, clampToOrigin: true);
                if ((resolved.position - before.position).sqrMagnitude > 0.01f)
                {
                    _rawRects[i] = resolved;
                    _blocks[i].RectTransform.anchoredPosition = new Vector2(resolved.xMin, resolved.yMax);
                    movedAny = true;
                }
            }

            if (movedAny && !string.IsNullOrEmpty(ScopeKey))
                SaveAllPositions();

            _initialized = true;
            ApplyEditModeVisuals(ModularInventoryLayout.IsEditMode(ScopeKey));
            RebuildPolygon();
        }

        public Dictionary<int, Vector2> CaptureSelectedStartPositions()
        {
            var dict = new Dictionary<int, Vector2>(_selectedIndices.Count);
            foreach (var idx in _selectedIndices)
            {
                if (idx >= 0 && idx < _blocks.Count && _blocks[idx].RectTransform != null)
                    dict[idx] = _blocks[idx].RectTransform.anchoredPosition;
            }
            return dict;
        }

        public void MoveGroupByDelta(Dictionary<int, Vector2> startPositions, Vector2 delta)
        {
            if (!_initialized || startPositions.Count == 0) return;

            SyncRawRects();
            float gap = ModularInventoryLayout.EffectiveGap;

            // Clamp delta so no selected block crosses x < 0 or y > 0
            float minShiftX = float.MinValue;
            float maxShiftY = float.MaxValue;
            foreach (var kv in startPositions)
            {
                if (kv.Key < 0 || kv.Key >= _blocks.Count) continue;
                float targetX = kv.Value.x + delta.x;
                float targetY = kv.Value.y + delta.y;
                if (targetX < 0f) minShiftX = Mathf.Max(minShiftX, -kv.Value.x);
                if (targetY > 0f) maxShiftY = Mathf.Min(maxShiftY, -kv.Value.y);
            }
            if (minShiftX > float.MinValue) delta.x = Mathf.Max(delta.x, minShiftX);
            if (maxShiftY < float.MaxValue) delta.y = Mathf.Min(delta.y, maxShiftY);

            // Build list of static (unselected) rects
            var staticRects = new List<Rect>(_blocks.Count);
            for (int i = 0; i < _blocks.Count; i++)
            {
                if (!startPositions.ContainsKey(i))
                    staticRects.Add(_rawRects[i]);
            }

            // Reject move if any selected block would collide with a static block
            bool blocked = false;
            float maxNeighborDist = ModularInventoryLayout.MaxNeighborSlots * (SlotSize > 0f ? SlotSize : ModularInventoryLayout.BaseSlotSizePx);
            float curMinDist = float.MaxValue;
            float newMinDist = float.MaxValue;
            foreach (var kv in startPositions)
            {
                if (kv.Key < 0 || kv.Key >= _blocks.Count) continue;
                var b = _blocks[kv.Key];
                Vector2 np = kv.Value + delta;
                Rect nr = new Rect(np.x, np.y - b.Size.y, b.Size.x, b.Size.y);
                Rect curR = _rawRects[kv.Key];
                for (int s = 0; s < staticRects.Count; s++)
                {
                    if (ModularInventoryLayout.OverlapsWithGap(nr, staticRects[s], gap))
                    {
                        blocked = true;
                        break;
                    }
                    float cd = ModularInventoryLayout.RectEdgeDistance(curR, staticRects[s]);
                    if (cd < curMinDist) curMinDist = cd;
                    float nd = ModularInventoryLayout.RectEdgeDistance(nr, staticRects[s]);
                    if (nd < newMinDist) newMinDist = nd;
                }
                if (blocked) break;
            }
            if (blocked) return;
            if (staticRects.Count > 0 && newMinDist > maxNeighborDist && newMinDist > curMinDist)
                return;

            foreach (var kv in startPositions)
            {
                if (kv.Key < 0 || kv.Key >= _blocks.Count) continue;
                var b = _blocks[kv.Key];
                Vector2 np = kv.Value + delta;
                if (b.RectTransform != null)
                    b.RectTransform.anchoredPosition = np;
                if (!string.IsNullOrEmpty(ScopeKey))
                    ModularInventoryLayout.SetLivePosition(ScopeKey, b.BlockId, np);
            }

            if (!string.IsNullOrEmpty(ScopeKey))
                ModularInventoryLayout.NotifyLayoutChanged(ScopeKey, this);
            RebuildPolygon();
        }

        public Vector2 MoveBlockWithSnapAndCollision(int blockIndex, Vector2 desiredAnchoredPos)
        {
            if (!_initialized || blockIndex < 0 || blockIndex >= _blocks.Count)
                return desiredAnchoredPos;

            SyncRawRects();
            var b = _blocks[blockIndex];
            float gap = ModularInventoryLayout.EffectiveGap;
            float snap = ModularInventoryLayout.EffectiveSnapThreshold;

            float maxNeighborDist = ModularInventoryLayout.MaxNeighborSlots * (SlotSize > 0f ? SlotSize : ModularInventoryLayout.BaseSlotSizePx);
            Rect desired = new Rect(desiredAnchoredPos.x, desiredAnchoredPos.y - b.Size.y, b.Size.x, b.Size.y);
            Rect snapped = ModularInventoryLayout.ApplyMagneticSnap(desired, _rawRects, blockIndex, gap, snap);
            snapped = ModularInventoryLayout.ClampToMaxNeighborDistance(snapped, _rawRects, blockIndex, maxNeighborDist);
            snapped = ModularInventoryLayout.ClampToOrigin(snapped);
            Rect finalRect = ModularInventoryLayout.ResolveCollisions(snapped, _rawRects, blockIndex, gap, iterations: 8, clampToOrigin: true);

            Vector2 finalPos = new Vector2(finalRect.xMin, finalRect.yMax);
            b.RectTransform.anchoredPosition = finalPos;
            _rawRects[blockIndex] = finalRect;

            if (!string.IsNullOrEmpty(ScopeKey))
            {
                ModularInventoryLayout.SetLivePosition(ScopeKey, b.BlockId, finalPos);
                ModularInventoryLayout.NotifyLayoutChanged(ScopeKey, this);
            }

            RebuildPolygon();
            return finalPos;
        }

        public void SaveAllPositions()
        {
            if (string.IsNullOrEmpty(ScopeKey)) return;
            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (b.RectTransform != null)
                    ModularInventoryLayout.SaveBlockPos(ScopeKey, b.BlockId, b.RectTransform.anchoredPosition);
            }
            PlayerPrefs.Save();
            ModularInventoryLayout.NotifyLayoutChanged(ScopeKey, this);
        }

        public void RebuildPolygon()
        {
            EnsureGraphics();
            if (_fillGraphic == null || _borderGraphic == null) return;

            if (_blocks.Count == 0)
            {
                _filledRects.Clear();
                _borderSegments.Clear();
                _fillGraphic.SetRects(_filledRects);
                _borderGraphic.SetSegments(_borderSegments, BorderThickness);
                return;
            }

            float pad = ModularInventoryLayout.EffectivePadding;
            float gap = ModularInventoryLayout.EffectiveGap;
            float fusePad = Mathf.Max(pad, gap * 0.5f + 0.5f);

            _paddedRects.Clear();
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (b.RectTransform == null) continue;
                var p = b.RectTransform.anchoredPosition;
                var r = Rect.MinMaxRect(p.x - fusePad, p.y - b.Size.y - fusePad, p.x + b.Size.x + fusePad, p.y + fusePad);
                _paddedRects.Add(r);
                if (r.xMin < minX) minX = r.xMin;
                if (r.xMax > maxX) maxX = r.xMax;
                if (r.yMin < minY) minY = r.yMin;
                if (r.yMax > maxY) maxY = r.yMax;
            }

            ModularInventoryLayout.ComputeUnionPolygon(_paddedRects, _filledRects, _borderSegments);

            _fillGraphic.color = FillColor;
            _fillGraphic.SetRects(_filledRects);
            _fillGraphic.transform.SetAsFirstSibling();

            bool editing = ModularInventoryLayout.IsEditMode(ScopeKey);
            _borderGraphic.color = editing
                ? new Color(0.88f, 0.72f, 0.25f, 1f)
                : BorderColor;
            _borderGraphic.SetSegments(_borderSegments, BorderThickness);
            _borderGraphic.transform.SetAsLastSibling();

            if (minX <= maxX && minY <= maxY)
                OnBoundsChanged?.Invoke(Rect.MinMaxRect(minX, minY, maxX, maxY));
        }

        private void SyncRawRects()
        {
            _rawRects.Clear();
            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                var p = b.RectTransform != null ? b.RectTransform.anchoredPosition : b.DefaultPos;
                _rawRects.Add(new Rect(p.x, p.y - b.Size.y, b.Size.x, b.Size.y));
            }
        }

        public static RectTransform GetBlockHostRt(ModularLayoutHost host, int blockIndex)
        {
            return host._blocks[blockIndex].RectTransform;
        }
    }

    internal class ModularBlockDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerDownHandler
    {
        public ModularLayoutHost? Host;
        public int BlockIndex;

        private Vector2 _startAnchoredPos;
        private Vector2 _startLocalPointer;
        private RectTransform? _parentRt;
        private Dictionary<int, Vector2>? _groupStartPositions;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Host == null || !ModularInventoryLayout.IsEditMode(Host.ScopeKey)) return;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                Host.ToggleSelection(BlockIndex);
            else if (!Host.IsBlockSelected(BlockIndex))
                Host.SelectSingle(BlockIndex);

            var blockRt = ModularLayoutHost.GetBlockHostRt(Host, BlockIndex);
            if (blockRt != null)
            {
                blockRt.SetAsLastSibling();
                Host.RebuildPolygon();
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Host == null || !ModularInventoryLayout.IsEditMode(Host.ScopeKey)) return;
            var blockRt = ModularLayoutHost.GetBlockHostRt(Host, BlockIndex);
            if (blockRt == null) return;

            blockRt.SetAsLastSibling();
            CustomWindowDragHeader.IsAnyWindowDragging = true;
            _parentRt = blockRt.parent as RectTransform;
            _startAnchoredPos = blockRt.anchoredPosition;
            _groupStartPositions = Host.IsBlockSelected(BlockIndex)
                ? Host.CaptureSelectedStartPositions()
                : null;
            if (_groupStartPositions != null && _groupStartPositions.Count <= 1)
                _groupStartPositions = null;

            if (_parentRt != null)
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRt, eventData.position, eventData.pressEventCamera, out _startLocalPointer);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Host == null || _parentRt == null || !ModularInventoryLayout.IsEditMode(Host.ScopeKey)) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRt, eventData.position, eventData.pressEventCamera, out var curLocal))
            {
                Vector2 delta = curLocal - _startLocalPointer;
                if (_groupStartPositions != null)
                    Host.MoveGroupByDelta(_groupStartPositions, delta);
                else
                    Host.MoveBlockWithSnapAndCollision(BlockIndex, _startAnchoredPos + delta);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _groupStartPositions = null;
            CustomWindowDragHeader.IsAnyWindowDragging = false;
            Host?.SaveAllPositions();
        }

        private void OnDisable()
        {
            CustomWindowDragHeader.IsAnyWindowDragging = false;
        }
    }

    internal class ModularEditButtonRightClick : MonoBehaviour, IPointerClickHandler
    {
        public string ScopeKey = "";
        public Transform? DialogParent;
        public TMPro.TMP_FontAsset? Font;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Right) return;
            var root = DialogParent != null ? DialogParent : transform.root;
            ModularInventoryLayout.ShowResetConfirmDialog(root, Font, ScopeKey);
        }
    }
}
