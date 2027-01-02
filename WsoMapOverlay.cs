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
        private Sprite _thinRingSprite;
        private Sprite _heatSprite;
        private Transform _lastParent;
        private FactionHQ _lastHq;
        private bool _lastMapMaximized;
        private float _lastM2px = -1f;
        private AaRingsMode _ringsMode = AaRingsMode.AllWithHeat;
        private bool _visualHidden;
        private bool _showOwnSensorRings;
        private Aircraft _sensorAc;
        private Image _sensorSmallImg, _sensorLargeImg;
        private TextMeshProUGUI _sensorSmallLbl, _sensorLargeLbl;
        private string _sensorSmallTxt = "", _sensorLargeTxt = "";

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
                HideOwnSensorRings();
            }
        }

        private static readonly Color SamRingCol = new Color(1.0f, 0.22f, 0.22f, 0.22f);
        private static readonly Color AaRingCol  = new Color(1.0f, 0.60f, 0.18f, 0.18f);

        public void Update(Aircraft ac, bool showRings, AaRingsMode ringsMode = AaRingsMode.AllWithHeat,
            WsoResupply resupply = null, bool showResupply = false, bool ru = false, bool showOwnSensorRings = false)
        {
            _ringsMode = ringsMode;
            _showOwnSensorRings = showOwnSensorRings && !_visualHidden;
            _sensorAc = ac;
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
                HideOwnSensorRings();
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
                HideAllHeat();
            }
            else if (Time.time >= _nextHeatScan)
            {
                _nextHeatScan = Time.time + 0.9f;
                ScanHeat(ac);
            }

            if (!showResupply || resupply == null)
                HideAllResupplyMap();

            if (!showRings && (!showResupply || resupply == null) && !_zoneDisplayOn && !_showOwnSensorRings)
            {
                HideZoneRing();
                HideOwnSensorRings();
                return;
            }

            var dm = DynamicMap.i;
            float curFactor = dm != null ? (dm.mapDisplayFactor > 0.0001f ? dm.mapDisplayFactor : dm.MetersToPixels()) : 0f;
            bool mapStateChanged = DynamicMap.mapMaximized != _lastMapMaximized ||
                (dm != null && Mathf.Abs(curFactor - _lastM2px) > 0.0005f);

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
                DestroyOwnSensorObjects();
                _lastParent = parent;
                _lastM2px = -1f;
            }

            // Native DynamicMap.mapDisplayFactor matches UnitMapIcon.UpdateIcon localPosition 1:1 on both minimap and 2D map.
            float m2px = dm.mapDisplayFactor > 0.0001f ? dm.mapDisplayFactor : dm.MetersToPixels();
            _lastM2px = m2px;
            if ((showRings || _zoneDisplayOn) && _ringSprite == null) _ringSprite = BuildCrispRingSprite(512);
            if (_showOwnSensorRings && _thinRingSprite == null) _thinRingSprite = BuildThinRingSprite(1024);

            if (showRings)
            {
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

                        // infoLayer local coordinates: exact on both rotated minimap and zoomed 2D map.
                        GlobalPosition gp = b.Unit.GlobalPosition();
                        Vector3 targetPos = new Vector3(gp.x * m2px, gp.z * m2px, 0f);
                        if ((rt.localPosition - targetPos).sqrMagnitude > 1.0f)
                            rt.localPosition = targetPos;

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
                }
            }

            // Priority zone and own-sensor rings stay live even when enemy AA rings are switched off.
            if (m2px > 0.0001f)
            {
                SyncZoneRing(parent, m2px);
                SyncOwnSensorRings(parent, m2px, ru);
            }
            else
            {
                HideZoneRing();
                HideOwnSensorRings();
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

        // Renders allied low-ammo icons AND allied supply providers (when player is out of ordnance)
        // cleanly above unit icons on BOTH the corner minimap and the maximized 2D map.
        // Zero Canvas hierarchy churn: never calls SetAsLastSibling() per tick, and only writes RectTransforms on actual change.
        private void SyncResupplyMapIcons(DynamicMap dm, Transform parent, WsoResupply resupply, bool ru)
        {
            var needList = resupply.UnitsNeedingSupply;
            var provList = resupply.Providers;
            int needCount = needList != null ? needList.Count : 0;
            int provCount = provList != null ? provList.Count : 0;
            if (needCount == 0 && provCount == 0)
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

            // Show supply providers first when player is Winchester so allied rearm/refuel trucks are never starved out.
            for (int pass = 0; pass < 2; pass++)
            {
                bool isProv = (pass == 0);
                int count = isProv ? provCount : needCount;
                for (int i = 0; i < count && used < ResupplyMapPoolCap; i++)
                {
                    var info = isProv ? provList[i] : needList[i];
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

                    Color col = isProv
                        ? ((info.SupplyKind & 2) != 0 ? WsoTheme.WorldPhosphor : WsoTheme.WorldAmber)
                        : (info.SupplyKind == 0 ? WsoTheme.WorldBlue : (info.SupplyKind == 1 ? WsoTheme.WorldAmber : WsoTheme.WorldPhosphor));
                    if (slot.Icon.color != col) slot.Icon.color = col;
                    if (slot.Label.color != col) slot.Label.color = col;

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
        private GlobalPosition _zoneDisplayGlobalPos;
        private float _zoneDisplayRadiusM;

        public void SetPriorityZoneDisplay(bool on, GlobalPosition gp, float radiusM)
        {
            _zoneDisplayOn = on;
            _zoneDisplayGlobalPos = gp;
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
            DestroySprite(ref _thinRingSprite);
            DestroySprite(ref _heatSprite);
            DestroyOwnSensorObjects();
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
            if (_visualHidden || !_zoneDisplayOn || _zoneDisplayRadiusM <= 0f || _ringSprite == null)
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
                img.preserveAspect = true;
                var rt0 = img.rectTransform;
                rt0.anchorMin = new Vector2(0.5f, 0.5f);
                rt0.anchorMax = new Vector2(0.5f, 0.5f);
                rt0.pivot = new Vector2(0.5f, 0.5f);
                _zoneRingImg = img;
            }
            if (_zoneRingImg.sprite != _ringSprite) _zoneRingImg.sprite = _ringSprite;
            if (!_zoneRingImg.gameObject.activeSelf) _zoneRingImg.gameObject.SetActive(true);
            var rt = _zoneRingImg.rectTransform;
            // Pulse the ring alpha so the placed zone reads instantly on the plane.
            float a = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            var col = new Color(WsoTheme.WorldAmber.r, WsoTheme.WorldAmber.g, WsoTheme.WorldAmber.b, a);
            if (_zoneRingImg.color != col) _zoneRingImg.color = col;
            // infoLayer-local coordinates derived directly from GlobalPosition (x, z).
            Vector3 localPos = new Vector3(_zoneDisplayGlobalPos.x * m2px, _zoneDisplayGlobalPos.z * m2px, 0f);
            if ((rt.localPosition - localPos).sqrMagnitude > 1.0f)
                rt.localPosition = localPos;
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
                // True centroid GlobalPosition -> infoLayer local coordinates (pixel-accurate).
                Vector3 gp = z.Pos - Datum.originPosition;
                Vector3 targetPos = new Vector3(gp.x * m2px, gp.z * m2px, 0f);
                if ((rt.localPosition - targetPos).sqrMagnitude > 1.0f) rt.localPosition = targetPos;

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

        // Own-aircraft detection radii:
        // - smallRangeM = visual/optical spotting radius for typical ground vehicles (~4-6 km on jets),
        //   derived from TargetDetector.GetVisualMagnification() & GetVisualRange().
        // - largeRangeM = active radar max range (or large-target optical reach when radar is off).
        public static void ComputeOwnSensorRanges(Aircraft ac, out float smallRangeM, out float largeRangeM, out bool radarActive)
        {
            smallRangeM = 0f;
            largeRangeM = 0f;
            radarActive = false;
            if (ac == null || ac.disabled) return;

            TargetDetector det = ac.radar;
            if (det == null)
            {
                try { det = ac.GetComponentInChildren<TargetDetector>(); } catch { }
            }
            if (det == null)
            {
                try { det = ac.GetComponentInChildren<Radar>(); } catch { }
            }
            if (det == null) return;

            float mag = 1f;
            float visCap = 0f;
            try { mag = Mathf.Max(1f, det.GetVisualMagnification()); } catch { }
            try { visCap = det.GetVisualRange(); } catch { }
            // Typical ground vehicle visibility in Nuclear Option (~2.2 km base * aircraft optical magnification).
            float visGround = 2200f * mag;
            float visLarge = 6000f * mag;
            if (visCap > 0f)
            {
                visGround = Mathf.Min(visGround, visCap);
                visLarge = Mathf.Min(visLarge, visCap);
            }
            smallRangeM = visGround;

            if (det is Radar rad && rad.enabled && rad.activated)
            {
                RadarParams rp = rad.RadarParameters;
                if (rp.maxRange > 100f)
                {
                    largeRangeM = Mathf.Max(rp.maxRange, visLarge);
                    radarActive = true;
                    return;
                }
            }
            largeRangeM = visLarge;
        }

        private void DestroyOwnSensorObjects()
        {
            if (_sensorSmallImg != null) { try { UnityEngine.Object.Destroy(_sensorSmallImg.gameObject); } catch { } _sensorSmallImg = null; }
            if (_sensorLargeImg != null) { try { UnityEngine.Object.Destroy(_sensorLargeImg.gameObject); } catch { } _sensorLargeImg = null; }
            if (_sensorSmallLbl != null) { try { UnityEngine.Object.Destroy(_sensorSmallLbl.gameObject); } catch { } _sensorSmallLbl = null; }
            if (_sensorLargeLbl != null) { try { UnityEngine.Object.Destroy(_sensorLargeLbl.gameObject); } catch { } _sensorLargeLbl = null; }
            _sensorSmallTxt = "";
            _sensorLargeTxt = "";
        }

        private void HideOwnSensorRings()
        {
            if (_sensorSmallImg != null && _sensorSmallImg.gameObject.activeSelf) _sensorSmallImg.gameObject.SetActive(false);
            if (_sensorLargeImg != null && _sensorLargeImg.gameObject.activeSelf) _sensorLargeImg.gameObject.SetActive(false);
            if (_sensorSmallLbl != null && _sensorSmallLbl.gameObject.activeSelf) _sensorSmallLbl.gameObject.SetActive(false);
            if (_sensorLargeLbl != null && _sensorLargeLbl.gameObject.activeSelf) _sensorLargeLbl.gameObject.SetActive(false);
        }

        private void EnsureSensorRing(ref Image img, ref TextMeshProUGUI lbl, string objName, Transform parent)
        {
            if (img != null && lbl != null) return;
            if (_cachedMapFont == null) _cachedMapFont = WsoTheme.FindNativeFont();
            var go = new GameObject(objName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.transform.SetAsFirstSibling();
            var ci = go.GetComponent<Image>();
            ci.sprite = _thinRingSprite;
            ci.raycastTarget = false;
            ci.preserveAspect = true;
            var irt = ci.rectTransform;
            irt.anchorMin = new Vector2(0.5f, 0.5f);
            irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            go.SetActive(false);
            img = ci;

            var txt = WsoTheme.CreateText(parent, objName + "_Lbl", "", 9f,
                new Color(WsoTheme.WorldBlue.r, WsoTheme.WorldBlue.g, WsoTheme.WorldBlue.b, 0.55f),
                TextAlignmentOptions.Center, _cachedMapFont);
            txt.fontStyle = FontStyles.Bold;
            txt.raycastTarget = false;
            var lrt = txt.rectTransform;
            lrt.anchorMin = new Vector2(0.5f, 0.5f);
            lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(74f, 14f);
            txt.gameObject.SetActive(false);
            lbl = txt;
        }

        // Two ultra-subtle thin sensor rings centered on the player's aircraft:
        // inner = small-target detection radius, outer = large-target / max detection radius.
        private void SyncOwnSensorRings(Transform parent, float m2px, bool ru)
        {
            if (_visualHidden || !_showOwnSensorRings || _sensorAc == null || _sensorAc.disabled ||
                _thinRingSprite == null || m2px <= 0.0001f)
            {
                HideOwnSensorRings();
                return;
            }
            ComputeOwnSensorRanges(_sensorAc, out float smallM, out float largeM, out bool radarActive);
            if (largeM <= 100f)
            {
                HideOwnSensorRings();
                return;
            }
            EnsureSensorRing(ref _sensorSmallImg, ref _sensorSmallLbl, "SalvoOwnSensorSmall", parent);
            EnsureSensorRing(ref _sensorLargeImg, ref _sensorLargeLbl, "SalvoOwnSensorLarge", parent);

            GlobalPosition gp = _sensorAc.GlobalPosition();
            Vector3 localPos = new Vector3(gp.x * m2px, gp.z * m2px, 0f);
            bool maxMap = DynamicMap.mapMaximized;
            bool smallVisible = smallM > 100f && smallM < largeM * 0.90f;

            float largeDiam = largeM * m2px * 2f;
            if (!_sensorLargeImg.gameObject.activeSelf) _sensorLargeImg.gameObject.SetActive(true);
            if (_sensorLargeImg.sprite != _thinRingSprite) _sensorLargeImg.sprite = _thinRingSprite;
            if ((_sensorLargeImg.rectTransform.localPosition - localPos).sqrMagnitude > 1.0f)
                _sensorLargeImg.rectTransform.localPosition = localPos;
            if (Mathf.Abs(_sensorLargeImg.rectTransform.sizeDelta.x - largeDiam) > 1.0f)
                _sensorLargeImg.rectTransform.sizeDelta = new Vector2(largeDiam, largeDiam);
            // Ultra-subtle outer radar ring so it whispers in the background instead of cutting across the map.
            Color largeCol = new Color(0.35f, 0.80f, 1.0f, maxMap ? 0.085f : 0.045f);
            if (_sensorLargeImg.color != largeCol) _sensorLargeImg.color = largeCol;

            if (_sensorSmallImg.sprite != _thinRingSprite) _sensorSmallImg.sprite = _thinRingSprite;
            if (smallVisible)
            {
                float smallDiam = smallM * m2px * 2f;
                if (!_sensorSmallImg.gameObject.activeSelf) _sensorSmallImg.gameObject.SetActive(true);
                if ((_sensorSmallImg.rectTransform.localPosition - localPos).sqrMagnitude > 1.0f)
                    _sensorSmallImg.rectTransform.localPosition = localPos;
                if (Mathf.Abs(_sensorSmallImg.rectTransform.sizeDelta.x - smallDiam) > 1.0f)
                    _sensorSmallImg.rectTransform.sizeDelta = new Vector2(smallDiam, smallDiam);
                // Subtle soft mint-green visual ground-spotting ring (~5 km).
                Color smallCol = new Color(0.34f, 0.94f, 0.68f, maxMap ? 0.16f : 0.09f);
                if (_sensorSmallImg.color != smallCol) _sensorSmallImg.color = smallCol;
            }
            else if (_sensorSmallImg.gameObject.activeSelf)
                _sensorSmallImg.gameObject.SetActive(false);

            // Tiny labels ONLY on the maximized 2D map (never on the corner minimap).
            string unit = ru ? "км" : "km";
            string largeTxt = (radarActive ? (ru ? "РАД " : "RAD ") : (ru ? "КРУП " : "OPT ")) + WsoTheme.FmtKm(largeM * 0.001f) + unit;
            if (_sensorLargeTxt != largeTxt)
            {
                _sensorLargeLbl.text = largeTxt;
                _sensorLargeTxt = largeTxt;
            }
            string smallTxt = (ru ? "ВИЗ " : "VIS ") + WsoTheme.FmtKm(smallM * 0.001f) + unit;
            if (_sensorSmallTxt != smallTxt)
            {
                _sensorSmallLbl.text = smallTxt;
                _sensorSmallTxt = smallTxt;
            }
            Vector3 largeLblPos = localPos + new Vector3(0f, largeDiam * 0.5f + 8f, 0f);
            if ((_sensorLargeLbl.rectTransform.localPosition - largeLblPos).sqrMagnitude > 1.0f)
                _sensorLargeLbl.rectTransform.localPosition = largeLblPos;
            if (maxMap)
            {
                if (!_sensorLargeLbl.gameObject.activeSelf) _sensorLargeLbl.gameObject.SetActive(true);
                if (smallVisible)
                {
                    float smallDiam = smallM * m2px * 2f;
                    Vector3 smallLblPos = localPos + new Vector3(0f, smallDiam * 0.5f + 8f, 0f);
                    if ((_sensorSmallLbl.rectTransform.localPosition - smallLblPos).sqrMagnitude > 1.0f)
                        _sensorSmallLbl.rectTransform.localPosition = smallLblPos;
                    if (!_sensorSmallLbl.gameObject.activeSelf) _sensorSmallLbl.gameObject.SetActive(true);
                }
                else if (_sensorSmallLbl.gameObject.activeSelf)
                    _sensorSmallLbl.gameObject.SetActive(false);
            }
            else
            {
                if (_sensorLargeLbl.gameObject.activeSelf) _sensorLargeLbl.gameObject.SetActive(false);
                if (_sensorSmallLbl.gameObject.activeSelf) _sensorSmallLbl.gameObject.SetActive(false);
            }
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

        // Ultra-thin ~1.1px stroke ring at 1024px so even 40 km radar circles stay razor-thin and subtle.
        private static Sprite BuildThinRingSprite(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float outer = half - 2f;
            const float stroke = 1.1f;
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
                        float outerMask = Mathf.Clamp01((outer + 0.8f - d) / 1.2f);
                        float ringDist = Mathf.Abs(d - (outer - stroke * 0.5f));
                        float ringAlpha = Mathf.Clamp01((stroke * 0.5f + 0.75f - ringDist) / 1.25f);
                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(ringAlpha * outerMask) * 255f);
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
