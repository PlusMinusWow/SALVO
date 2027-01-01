using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    // Renders crisp enemy AA/SAM threat range rings as native Unity UI Images inside
    // DynamicMap.i.infoLayer so they:
    //   1. Appear on BOTH the corner minimap AND the maximized 2D tactical map,
    //   2. Clip 100% cleanly inside the map border (never bleeding onto the 3D screen),
    //   3. Use a crisp 512x512 anti-aliased sprite with zero OnGUI per-frame overhead.
    public sealed class WsoMapOverlay
    {
        public struct ThreatBubble
        {
            public Unit Unit;
            public float RangeMeters;
            public float InterceptRangeMeters; // real max weapon range usable against missiles
            public bool IsSam;
        }

        private struct HeatSource
        {
            public Unit Anchor;
            public Vector3 Pos;
            public float Radius;
            public float Weight;
        }

        private struct HeatZone
        {
            public Unit Anchor;
            public Vector3 Pos;
            public float Radius;
            public float Intensity;
        }

        private struct ResupplyMapSlot
        {
            public GameObject Root;
            public RectTransform Rt;
            public Image Icon;
            public TextMeshProUGUI Label;
            public string LastText;
            public int LastMode; // -1 = unset, 0 = minimap, 1 = maximized
        }
        private const int ResupplyMapPoolCap = 16;
        private readonly List<ResupplyMapSlot> _resupplyMapPool = new List<ResupplyMapSlot>(ResupplyMapPoolCap);
        private TMP_FontAsset _cachedMapFont;
        private static readonly string[] MapPctStrings = BuildMapPctStrings();

        private static string[] BuildMapPctStrings()
        {
            var arr = new string[101];
            for (int i = 0; i <= 100; i++) arr[i] = i + "%";
            return arr;
        }

        private readonly List<ThreatBubble> _bubbles = new List<ThreatBubble>(64);
        public IReadOnlyList<ThreatBubble> Bubbles => _bubbles;
        private readonly List<Image> _ringPool = new List<Image>(32);
        private readonly List<HeatSource> _heatSources = new List<HeatSource>(128);
        private readonly List<HeatZone> _heatZones = new List<HeatZone>(16);
        private readonly List<Image> _heatPool = new List<Image>(16);
        private float _nextScan;
        private float _nextHeatScan;
        private float _nextSync;
        private Sprite _ringSprite;
        private Sprite _heatSprite;
        private Transform _lastParent;
        private FactionHQ _lastHq;
        private bool _lastMapMaximized;
        private float _lastM2px = -1f;
        private AaRingsMode _ringsMode = AaRingsMode.AllWithHeat;
        private bool _visualHidden;

        // Hides every map visual immediately; scanning/Bubbles keep updating on the next Update().
        public void SetVisualHidden(bool hidden)
        {
            if (_visualHidden == hidden) return;
            _visualHidden = hidden;
            if (hidden)
            {
                HideAllRings();
                HideZoneRing();
                HideAllHeat();
                HideAllResupplyMap();
            }
        }

        private static readonly Color SamRingCol = new Color(1.0f, 0.22f, 0.22f, 0.22f);
        private static readonly Color AaRingCol  = new Color(1.0f, 0.60f, 0.18f, 0.18f);

        public void Update(Aircraft ac, bool showRings, AaRingsMode ringsMode = AaRingsMode.AllWithHeat,
            WsoResupply resupply = null, bool showResupply = false, bool ru = false)
        {
            _ringsMode = ringsMode;
            if (_visualHidden)
            {
                showRings = false;
                showResupply = false;
            }
            if (ac == null || ac.disabled || ac.NetworkHQ == null)
            {
                _bubbles.Clear();
                _heatZones.Clear();
                _lastHq = null;
                _nextScan = 0f;
                _nextHeatScan = 0f;
                _nextSync = 0f;
                _lastM2px = -1f;
                HideAllRings();
                HideZoneRing();
                HideAllHeat();
                HideAllResupplyMap();
                return;
            }

            if (_lastHq != ac.NetworkHQ)
            {
                _lastHq = ac.NetworkHQ;
                _bubbles.Clear();
                _heatZones.Clear();
                _nextScan = 0f;
                _nextHeatScan = 0f;
                _nextSync = 0f;
                _lastM2px = -1f;
            }

            // Always refresh enemy AA threat bubbles (1.25s) so WsoFireControl can compute exact
            // 2D corridor AA overlap even if visual rings are hidden!
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 1.25f;
                ScanEnemyAA(ac.NetworkHQ);
            }

            if (!showRings)
            {
                HideAllRings();
                HideZoneRing();
                HideAllHeat();
            }
            else if (Time.time >= _nextHeatScan)
            {
                _nextHeatScan = Time.time + 0.9f;
                ScanHeat(ac);
            }

            if (!showResupply || resupply == null)
                HideAllResupplyMap();

            if (!showRings && (!showResupply || resupply == null))
                return;

            var dm = DynamicMap.i;
            bool mapStateChanged = DynamicMap.mapMaximized != _lastMapMaximized ||
                (dm != null && Mathf.Abs(dm.MetersToPixels() - _lastM2px) > 0.0005f);

            // Throttle UI updates to 5 Hz on unscaledTime (or immediate on zoom/maximize) so paused zoomed maps stay crisp!
            if (mapStateChanged || Time.unscaledTime >= _nextSync)
            {
                _nextSync = Time.unscaledTime + 0.20f;
                _lastMapMaximized = DynamicMap.mapMaximized;
                SyncNativeMapOverlays(showRings, resupply, showResupply, ru);
            }
        }

        private void ScanEnemyAA(FactionHQ hq)
        {
            _bubbles.Clear();
            if (hq.trackingDatabase == null) return;

            foreach (var kv in hq.trackingDatabase)
            {
                var ti = kv.Value;
                if (ti == null || !ti.Observed() || !ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                if (u.NetworkHQ == null || u.NetworkHQ == hq) continue;
                if (u is Aircraft || u is Missile) continue;
                if (!WsoDoctrineStore.HasPointDefense(u)) continue;

                float maxAaRange = GetUnitAaRange(u, out bool isSam, out float interceptRange);
                if (maxAaRange < 500f) continue;

                _bubbles.Add(new ThreatBubble
                {
                    Unit = u,
                    RangeMeters = maxAaRange,
                    InterceptRangeMeters = interceptRange,
                    IsSam = isSam
                });
            }
        }

        private void SyncNativeMapOverlays(bool showRings, WsoResupply resupply, bool showResupply, bool ru)
        {
            var dm = DynamicMap.i;
            if (dm == null || dm.infoLayer == null)
            {
                HideAllRings();
                HideAllHeat();
                HideAllResupplyMap();
                return;
            }

            Transform parent = dm.infoLayer.transform;
            if (_lastParent != parent)
            {
                // Map regenerated / scene reloaded: destroy stale pooled objects before clearing
                for (int i = 0; i < _ringPool.Count; i++)
                    if (_ringPool[i] != null) UnityEngine.Object.Destroy(_ringPool[i].gameObject);
                _ringPool.Clear();
                for (int i = 0; i < _heatPool.Count; i++)
                    if (_heatPool[i] != null) UnityEngine.Object.Destroy(_heatPool[i].gameObject);
                _heatPool.Clear();
                for (int i = 0; i < _resupplyMapPool.Count; i++)
                    if (_resupplyMapPool[i].Root != null) UnityEngine.Object.Destroy(_resupplyMapPool[i].Root);
                _resupplyMapPool.Clear();
                if (_zoneRingImg != null)
                {
                    UnityEngine.Object.Destroy(_zoneRingImg.gameObject);
                    _zoneRingImg = null;
                }
                _lastParent = parent;
                _lastM2px = -1f;
            }

            float m2px = dm.MetersToPixels();
            _lastM2px = m2px;

            if (showRings)
            {
                if (_ringSprite == null) _ringSprite = BuildCrispRingSprite(512);
                if (m2px <= 0.0001f)
                {
                    HideAllRings();
                    HideAllHeat();
                }
                else
                {
                    int used = 0;
                    for (int i = 0; i < _bubbles.Count; i++)
                    {
                        var b = _bubbles[i];
                        if (b.Unit == null || b.Unit.disabled) continue;
                        if (_ringsMode == AaRingsMode.SamOnly && !b.IsSam) continue;
                        if (!dm.TryGetIcon(b.Unit, out UnitMapIcon icon) || icon == null || !icon.gameObject.activeInHierarchy)
                            continue;

                        Image img = GetOrCreateRing(used, parent);
                        if (img == null) continue;

                        if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                        RectTransform rt = img.rectTransform;

                        Vector3 targetPos = icon.transform.position;
                        if ((rt.position - targetPos).sqrMagnitude > 2.0f)
                            rt.position = targetPos;

                        // Convert meters to DynamicMap local units (only dirty RectTransform when size actually changed!)
                        float diam = b.RangeMeters * m2px * 2f;
                        if (Mathf.Abs(rt.sizeDelta.x - diam) > 1.0f)
                            rt.sizeDelta = new Vector2(diam, diam);

                        Color targetCol = b.IsSam ? SamRingCol : AaRingCol;
                        if (img.color != targetCol)
                            img.color = targetCol;

                        used++;
                    }

                    for (int i = used; i < _ringPool.Count; i++)
                    {
                        if (_ringPool[i] != null && _ringPool[i].gameObject.activeSelf)
                            _ringPool[i].gameObject.SetActive(false);
                    }

                    if (_ringsMode == AaRingsMode.AllWithHeat) SyncHeatZones(parent, m2px);
                    else HideAllHeat();

                    SyncZoneRing(parent, m2px);
                }
            }

            if (showResupply && resupply != null)
                SyncResupplyMapIcons(dm, parent, resupply, ru);
            else
                HideAllResupplyMap();
        }

        private void HideAllResupplyMap()
        {
            for (int i = 0; i < _resupplyMapPool.Count; i++)
            {
                if (_resupplyMapPool[i].Root != null && _resupplyMapPool[i].Root.activeSelf)
                    _resupplyMapPool[i].Root.SetActive(false);
            }
        }

        private ResupplyMapSlot GetOrCreateResupplyMapSlot(int index, Transform parent)
        {
            if (_cachedMapFont == null) _cachedMapFont = WsoTheme.FindNativeFont();
            while (_resupplyMapPool.Count <= index)
            {
                var go = new GameObject("SalvoMapResupply_" + _resupplyMapPool.Count, typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(44f, 14f);

                var ico = WsoTheme.CreateImage(go.transform, "Ico", WsoProceduralSprites.CatLogistics, WsoTheme.WorldBlue, false);
                ico.raycastTarget = false;
                ico.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                ico.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                ico.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                ico.rectTransform.anchoredPosition = Vector2.zero;
                ico.rectTransform.sizeDelta = new Vector2(11f, 11f);

                var lbl = WsoTheme.CreateText(go.transform, "Lbl", "", 9f, WsoTheme.WorldBlue, TextAlignmentOptions.MidlineLeft, _cachedMapFont);
                lbl.textWrappingMode = TextWrappingModes.NoWrap;
                lbl.fontStyle = FontStyles.Bold;
                lbl.raycastTarget = false;
                lbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.pivot = new Vector2(0f, 0.5f);
                lbl.rectTransform.anchoredPosition = new Vector2(-2f, 0f);
                lbl.rectTransform.sizeDelta = new Vector2(34f, 13f);
                lbl.gameObject.SetActive(false);

                go.SetActive(false);
                _resupplyMapPool.Add(new ResupplyMapSlot
                {
                    Root = go,
                    Rt = rt,
                    Icon = ico,
                    Label = lbl,
                    LastText = null,
                    LastMode = -1
                });
            }
            return _resupplyMapPool[index];
        }

        // Renders allied low-ammo icons cleanly above unit icons on BOTH the corner minimap and the maximized 2D map.
        // Zero Canvas hierarchy churn: never calls SetAsLastSibling() per tick, and only writes RectTransforms on actual change.
        private void SyncResupplyMapIcons(DynamicMap dm, Transform parent, WsoResupply resupply, bool ru)
        {
            var needList = resupply.UnitsNeedingSupply;
            if (needList == null || needList.Count == 0)
            {
                HideAllResupplyMap();
                return;
            }

            bool maxMap = DynamicMap.mapMaximized;
            int curMode = maxMap ? 1 : 0;
            float yOffset = maxMap ? 12f : 9f;
            float iconPx = maxMap ? 13f : 11f;
            float dedupSq = maxMap ? (22f * 22f) : (14f * 14f);
            int used = 0;

            for (int i = 0; i < needList.Count && used < ResupplyMapPoolCap; i++)
            {
                var info = needList[i];
                if (info.Unit == null || info.Unit.disabled) continue;
                if (!dm.TryGetIcon(info.Unit, out UnitMapIcon unitIcon) || unitIcon == null || !unitIcon.gameObject.activeInHierarchy)
                    continue;

                Vector3 targetPos = unitIcon.transform.position + new Vector3(0f, yOffset, 0f);
                bool crowded = false;
                for (int k = 0; k < used; k++)
                {
                    if ((_resupplyMapPool[k].Rt.position - targetPos).sqrMagnitude < dedupSq)
                    {
                        crowded = true;
                        break;
                    }
                }
                if (crowded) continue;

                var slot = GetOrCreateResupplyMapSlot(used, parent);
                if (slot.Root == null) continue;
                if (!slot.Root.activeSelf) slot.Root.SetActive(true);
                if ((slot.Rt.position - targetPos).sqrMagnitude > 2.0f)
                    slot.Rt.position = targetPos;

                bool slotDirty = false;
                if (slot.LastMode != curMode)
                {
                    slot.Icon.rectTransform.sizeDelta = new Vector2(iconPx, iconPx);
                    if (maxMap)
                    {
                        slot.Icon.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
                        if (!slot.Label.gameObject.activeSelf) slot.Label.gameObject.SetActive(true);
                    }
                    else
                    {
                        slot.Icon.rectTransform.anchoredPosition = Vector2.zero;
                        if (slot.Label.gameObject.activeSelf) slot.Label.gameObject.SetActive(false);
                    }
                    slot.LastMode = curMode;
                    slotDirty = true;
                }

                if (maxMap)
                {
                    string txt;
                    if (info.SupplyKind == 1) txt = ru ? "\u0422\u041E\u041F\u041B" : "FUEL";
                    else if (info.AmmoPercent < 0f) txt = ru ? "\u0411\u041A" : "AMMO";
                    else txt = MapPctStrings[Mathf.Clamp(Mathf.RoundToInt(info.AmmoPercent * 100f), 0, 100)];
                    if (slot.LastText != txt)
                    {
                        slot.Label.text = txt;
                        slot.LastText = txt;
                        slotDirty = true;
                    }
                }

                if (slotDirty)
                    _resupplyMapPool[used] = slot;

                used++;
            }

            for (int i = used; i < _resupplyMapPool.Count; i++)
            {
                if (_resupplyMapPool[i].Root != null && _resupplyMapPool[i].Root.activeSelf)
                    _resupplyMapPool[i].Root.SetActive(false);
            }
        }

        // Priority zone on the map plane: a dedicated amber ring at the zone centre with the real
        // radius, fed by SalvoPlugin from WsoFireControl each frame (SetPriorityZoneDisplay).
        private Image _zoneRingImg;
        private bool _zoneDisplayOn;
        private Vector3 _zoneDisplayPos;
        private float _zoneDisplayRadiusM;

        public void SetPriorityZoneDisplay(bool on, Vector3 localPos, float radiusM)
        {
            _zoneDisplayOn = on;
            _zoneDisplayPos = localPos;
            _zoneDisplayRadiusM = radiusM;
            if (!on) HideZoneRing();
        }

        public void Dispose()
        {
            for (int i = 0; i < _ringPool.Count; i++)
                if (_ringPool[i] != null) { try { UnityEngine.Object.Destroy(_ringPool[i].gameObject); } catch { } }
            _ringPool.Clear();
            for (int i = 0; i < _heatPool.Count; i++)
                if (_heatPool[i] != null) { try { UnityEngine.Object.Destroy(_heatPool[i].gameObject); } catch { } }
            _heatPool.Clear();
            for (int i = 0; i < _resupplyMapPool.Count; i++)
                if (_resupplyMapPool[i].Root != null) { try { UnityEngine.Object.Destroy(_resupplyMapPool[i].Root); } catch { } }
            _resupplyMapPool.Clear();
            if (_zoneRingImg != null)
            {
                try { UnityEngine.Object.Destroy(_zoneRingImg.gameObject); } catch { }
                _zoneRingImg = null;
            }
            DestroySprite(ref _ringSprite);
            DestroySprite(ref _heatSprite);
            _bubbles.Clear();
            _heatZones.Clear();
            _heatSources.Clear();
            _lastParent = null;
            _lastHq = null;
            _zoneDisplayOn = false;
            _visualHidden = false;
        }

        private static void DestroySprite(ref Sprite sp)
        {
            if (sp == null) return;
            try
            {
                var tex = sp.texture;
                UnityEngine.Object.Destroy(sp);
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
            catch { }
            sp = null;
        }

        private void HideZoneRing()
        {
            if (_zoneRingImg != null && _zoneRingImg.gameObject.activeSelf)
                _zoneRingImg.gameObject.SetActive(false);
        }

        private void SyncZoneRing(Transform parent, float m2px)
        {
            if (!_zoneDisplayOn || _zoneDisplayRadiusM <= 0f || _ringSprite == null)
            {
                HideZoneRing();
                return;
            }
            if (_zoneRingImg == null)
            {
                var go = new GameObject("SalvoPriorityZoneRing", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                go.transform.SetAsFirstSibling();
                var img = go.AddComponent<Image>();
                img.sprite = _ringSprite;
                img.raycastTarget = false;
                _zoneRingImg = img;
            }
            if (_zoneRingImg.sprite != _ringSprite) _zoneRingImg.sprite = _ringSprite;
            if (!_zoneRingImg.gameObject.activeSelf) _zoneRingImg.gameObject.SetActive(true);
            var rt = _zoneRingImg.rectTransform;
            // Pulse the ring alpha so the placed zone reads instantly on the plane.
            float a = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            var col = new Color(WsoTheme.WorldAmber.r, WsoTheme.WorldAmber.g, WsoTheme.WorldAmber.b, a);
            if (_zoneRingImg.color != col) _zoneRingImg.color = col;
            rt.position = _zoneDisplayPos;
            float diam = _zoneDisplayRadiusM * m2px * 2f;
            if (Mathf.Abs(rt.sizeDelta.x - diam) > 1f)
                rt.sizeDelta = new Vector2(diam, diam);
        }

        // Dynamic combat hot zones: merged AA overlap + active missiles + enemy concentrations.
        private void ScanHeat(Aircraft ac)
        {
            _heatSources.Clear();
            _heatZones.Clear();
            if (ac == null || ac.NetworkHQ == null) return;
            var hq = ac.NetworkHQ;

            // 1. Enemy AA coverage (already scanned with real weapon ranges).
            for (int i = 0; i < _bubbles.Count; i++)
            {
                var b = _bubbles[i];
                if (b.Unit == null || b.Unit.disabled) continue;
                AddHeatSource(b.Unit, b.Unit.transform.position,
                    Mathf.Clamp(Mathf.Max(120f, b.InterceptRangeMeters > 0f ? b.InterceptRangeMeters : b.RangeMeters) * 0.22f, 120f, 1800f),
                    1.2f);
            }

            // 2. Enemy concentrations (convoys, ships, bases, aircraft) and tracked missiles from the HQ picture.
            if (hq.trackingDatabase != null)
            {
                foreach (var kv in hq.trackingDatabase)
                {
                    var ti = kv.Value;
                    if (ti == null || !ti.Observed() || !ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                    if (u.NetworkHQ == null || u.NetworkHQ == hq) continue;

                    if (u is Missile mi)
                    {
                        if (mi.MissedTarget() || mi.LosingGround()) continue;
                        float mr = 250f;
                        var wi = mi.GetWeaponInfo();
                        if (wi != null && wi.targetRequirements.maxRange > 500f)
                            mr = wi.targetRequirements.maxRange * 0.05f;
                        mr = Mathf.Clamp(mr, 250f, 900f);
                        // Strictly anchor to the tracked missile itself (never an untracked mi.owner).
                        AddHeatSource(mi, mi.transform.position, mr, 2.0f);
                        continue;
                    }

                    float val = u.definition != null ? Mathf.Max(1f, u.definition.value) : 1f;
                    float r = Mathf.Clamp(u.maxRadius * 2.5f, 80f, 450f);
                    float w = 0.08f * val;
                    if (u is Aircraft) { r *= 2.8f; w *= 3f; }
                    else if (u is Ship) { r *= 2.0f; w *= 2f; }
                    else if (u is Building) { r *= 2.0f; w *= 1.5f; }
                    AddHeatSource(u, u.transform.position, r, w);
                }
            }

            // Merge overlapping sources into a handful of soft zones.
            for (int i = 0; i < _heatSources.Count; i++)
            {
                var src = _heatSources[i];
                int merged = -1;
                for (int z = 0; z < _heatZones.Count; z++)
                {
                    var zone = _heatZones[z];
                    float need = (zone.Radius + src.Radius) * 0.40f;
                    if ((zone.Pos - src.Pos).sqrMagnitude <= need * need) { merged = z; break; }
                }

                if (merged < 0)
                {
                    _heatZones.Add(new HeatZone
                    {
                        Anchor = src.Anchor,
                        Pos = src.Pos,
                        Radius = src.Radius,
                        Intensity = src.Weight
                    });
                }
                else
                {
                    var zone = _heatZones[merged];
                    float sep = Vector3.Distance(zone.Pos, src.Pos);
                    float wSum = zone.Intensity + src.Weight;
                    if (wSum > 0.001f)
                        zone.Pos = (zone.Pos * zone.Intensity + src.Pos * src.Weight) / wSum;
                    // Enclosing radius capped at 3.2 km so clusters stay compact.
                    zone.Radius = Mathf.Min(Mathf.Max(zone.Radius, sep * 0.5f + src.Radius), 3200f);
                    zone.Intensity = wSum;
                    _heatZones[merged] = zone;
                }
            }

            // Anchor each zone to the closest real source unit so it is drawn near its centroid
            // (TryGetIcon needs a unit that actually has a map icon).
            for (int z = 0; z < _heatZones.Count; z++)
            {
                var zone = _heatZones[z];
                float bestD = float.MaxValue;
                Unit bestAnchor = null;
                for (int s = 0; s < _heatSources.Count; s++)
                {
                    var src = _heatSources[s];
                    if (src.Anchor == null || src.Anchor.disabled) continue;
                    float d = (src.Pos - zone.Pos).sqrMagnitude;
                    if (d < bestD) { bestD = d; bestAnchor = src.Anchor; }
                }
                zone.Anchor = bestAnchor;
                _heatZones[z] = zone;
            }

            while (_heatZones.Count > 12)
            {
                int weakest = 0;
                for (int i = 1; i < _heatZones.Count; i++)
                    if (_heatZones[i].Intensity < _heatZones[weakest].Intensity) weakest = i;
                _heatZones.RemoveAt(weakest);
            }
        }

        private void AddHeatSource(Unit anchor, Vector3 pos, float radius, float weight)
        {
            if (anchor == null || anchor.disabled || weight <= 0f) return;
            _heatSources.Add(new HeatSource { Anchor = anchor, Pos = pos, Radius = radius, Weight = weight });
        }

        private void SyncHeatZones(Transform parent, float m2px)
        {
            var dm = DynamicMap.i;
            if (dm == null || _heatZones.Count == 0 || parent == null)
            {
                HideAllHeat();
                return;
            }
            if (_heatSprite == null) _heatSprite = BuildSoftGlowSprite(256);

            float maxI = 0.01f;
            for (int i = 0; i < _heatZones.Count; i++)
                if (_heatZones[i].Intensity > maxI) maxI = _heatZones[i].Intensity;

            int used = 0;
            for (int i = 0; i < _heatZones.Count; i++)
            {
                var z = _heatZones[i];
                if (z.Anchor == null || z.Anchor.disabled) continue;
                // Relative cutoff: weak noise disappears, hot active zones pop cleanly.
                if (z.Intensity < maxI * 0.42f) continue;
                if (!dm.TryGetIcon(z.Anchor, out UnitMapIcon icon) || icon == null || !icon.gameObject.activeInHierarchy)
                    continue;

                Image img = GetOrCreateHeat(used, parent);
                if (img == null) continue;
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);

                RectTransform rt = img.rectTransform;
                Vector3 targetPos = icon.transform.position;
                if ((rt.position - targetPos).sqrMagnitude > 2.0f) rt.position = targetPos;

                float diam = z.Radius * m2px * 2f;
                if (Mathf.Abs(rt.sizeDelta.x - diam) > 1.0f) rt.sizeDelta = new Vector2(diam, diam);

                float norm = Mathf.Clamp01(z.Intensity / maxI);
                float curve = Mathf.Pow(norm, 0.72f);
                Color targetCol = Color.Lerp(
                    new Color(1.0f, 0.56f, 0.14f, 0.14f),
                    new Color(1.0f, 0.14f, 0.16f, 0.52f),
                    curve);
                if (img.color != targetCol) img.color = targetCol;
                used++;
            }

            for (int i = used; i < _heatPool.Count; i++)
                if (_heatPool[i] != null && _heatPool[i].gameObject.activeSelf)
                    _heatPool[i].gameObject.SetActive(false);
        }

        private Image GetOrCreateHeat(int idx, Transform parent)
        {
            while (_heatPool.Count <= idx)
            {
                var go = new GameObject("SALVO_HotZone", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                go.transform.SetAsFirstSibling();
                var img = go.GetComponent<Image>();
                img.sprite = _heatSprite;
                img.raycastTarget = false;
                img.preserveAspect = true;
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                go.SetActive(false);
                _heatPool.Add(img);
            }
            return _heatPool[idx];
        }

        private void HideAllHeat()
        {
            for (int i = 0; i < _heatPool.Count; i++)
                if (_heatPool[i] != null) _heatPool[i].gameObject.SetActive(false);
        }

        private Image GetOrCreateRing(int idx, Transform parent)
        {
            while (_ringPool.Count <= idx)
            {
                var go = new GameObject("SALVO_AARing", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                go.transform.SetAsFirstSibling();
                var img = go.GetComponent<Image>();
                img.sprite = _ringSprite;
                img.raycastTarget = false; // Never block map clicks!
                img.preserveAspect = true;
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                go.SetActive(false);
                _ringPool.Add(img);
            }
            return _ringPool[idx];
        }

        private void HideAllRings()
        {
            for (int i = 0; i < _ringPool.Count; i++)
            {
                if (_ringPool[i] != null) _ringPool[i].gameObject.SetActive(false);
            }
        }

        public void DrawMapRings(bool showRings)
        {
            // Native Unity UI handles rendering & map-border clipping automatically!
        }

        // Exact 2D (XZ) missile flight-corridor vs enemy AA bubble intersection!
        // Uses the EXACT same spotted enemy AA/SAM/Ship bubbles drawn on the 2D map.
        // Also counts blockingBeforeTarget = OTHER live enemy AA bubbles strictly IN FRONT of target along A->B.
        public static void EvaluateCorridorThreat(
            IReadOnlyList<ThreatBubble> bubbles,
            Vector3 fromPos,
            Vector3 targetPos,
            Unit target,
            out int targetOverlaps,
            out int pathIntersects,
            out int blockingBeforeTarget,
            out float targetOwnAaRange)
        {
            targetOverlaps = 0;
            pathIntersects = 0;
            blockingBeforeTarget = 0;
            targetOwnAaRange = 0f;
            if (bubbles == null || bubbles.Count == 0) return;

            float ax = fromPos.x, az = fromPos.z;
            float bx = targetPos.x, bz = targetPos.z;
            float abx = bx - ax, abz = bz - az;
            float abLen2 = abx * abx + abz * abz;

            for (int i = 0; i < bubbles.Count; i++)
            {
                var b = bubbles[i];
                if (b.Unit == null || b.Unit.disabled) continue;

                if (b.Unit == target)
                    targetOwnAaRange = b.RangeMeters;

                // Real intercept envelope straight from the unit's anti-missile weapons
                // (no artificial 2.4 km floor / 16 km ceiling).
                float effR = b.InterceptRangeMeters;
                if (effR < 1f) continue;
                float effR2 = effR * effR;

                Vector3 bp = b.Unit.transform.position;
                float dxT = bp.x - bx;
                float dzT = bp.z - bz;
                if (dxT * dxT + dzT * dzT <= effR2)
                    targetOverlaps++;

                // Shortest 2D distance from AA bubble center to missile flight segment A -> B
                float distSeg2;
                float tProj = 1f;
                if (abLen2 < 1f)
                {
                    distSeg2 = dxT * dxT + dzT * dzT;
                }
                else
                {
                    tProj = Mathf.Clamp01(((bp.x - ax) * abx + (bp.z - az) * abz) / abLen2);
                    float cx = ax + tProj * abx;
                    float cz = az + tProj * abz;
                    float dx = bp.x - cx;
                    float dz = bp.z - cz;
                    distSeg2 = dx * dx + dz * dz;
                }

                if (distSeg2 <= effR2)
                {
                    pathIntersects++;
                    if (b.Unit != target && tProj > 0.06f && tProj < 0.88f)
                        blockingBeforeTarget++;
                }
            }
        }

        private static float GetUnitAaRange(Unit u, out bool isSam, out float interceptRange)
        {
            isSam = false;
            float bestAa = 0f;
            float bestIntercept = 0f;
            if (u.weaponStations != null)
            {
                for (int i = 0; i < u.weaponStations.Count; i++)
                {
                    var ws = u.weaponStations[i];
                    if (ws == null || ws.WeaponInfo == null || ws.Ammo <= 0) continue;
                    var info = ws.WeaponInfo;
                    float r = info.targetRequirements.maxRange;

                    if (info.effectiveness.antiAir > 0.2f && r > bestAa)
                        bestAa = r;
                    // Real missile-intercept envelope only from weapons that can actually
                    // engage missiles (effectiveness.antiMissile), not every AA gun.
                    if (info.effectiveness.antiMissile > 0.05f && r > bestIntercept)
                        bestIntercept = r;
                    // Track SAM capability independently so long-range AA guns never mask SAM status.
                    if (info.missile && (info.effectiveness.antiAir > 0.2f || info.effectiveness.antiMissile > 0.05f))
                        isSam = true;
                }
            }
            interceptRange = bestIntercept;
            return Mathf.Max(bestAa, bestIntercept);
        }

        private static Sprite BuildSoftGlowSprite(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                float dy = (y + 0.5f - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = d >= 1f ? (byte)0 : (byte)Mathf.RoundToInt(Mathf.Pow(1f - d, 2.2f) * 0.85f * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }
            t.SetPixels32(pixels);
            t.Apply(true, false);
            var sp = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        // High-res 512x512 smooth anti-aliased ring sprite (zero pixelation!)
        private static Sprite BuildCrispRingSprite(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var pixels = new Color32[size * size];

            float half = size * 0.5f;
            float outer = half - 3f;
            float borderW = 2.0f;

            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);

                    if (d > outer + 1.2f)
                    {
                        pixels[row + x] = new Color32(0, 0, 0, 0);
                    }
                    else
                    {
                        // Smooth 1.2px anti-aliased outer edge
                        float outerMask = Mathf.Clamp01((outer + 1.0f - d) / 1.5f);
                        float ringDist = Mathf.Abs(d - (outer - borderW * 0.5f));
                        float ringAlpha = Mathf.Clamp01((borderW * 0.5f + 0.8f - ringDist) / 1.2f);
                        float fillAlpha = d < outer - borderW ? 0.025f : 0f;
                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Max(ringAlpha * 0.95f, fillAlpha) * outerMask) * 255f);
                        pixels[row + x] = new Color32(255, 255, 255, a);
                    }
                }
            }
            t.SetPixels32(pixels);
            t.Apply(true, false);
            var sp = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }
    }
}
