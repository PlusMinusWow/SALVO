using System;
using UnityEngine;

namespace SALVO
{
    /// <summary>
    /// Cached analytical-SDF procedural sprite library for SALVO v4.0.
    /// Zero external textures; every sprite uses HideFlags.DontUnloadUnusedAsset.
    /// </summary>
    public static class WsoProceduralSprites
    {
        private const float InvSqrt2 = 0.70710678f;

        private static bool _loaded;

        // 9-slice chamfered geometry
        public static Sprite ChamferFill12 { get; private set; }
        public static Sprite ChamferBorder12 { get; private set; }
        public static Sprite ChamferFill6 { get; private set; }
        public static Sprite ChamferBorder6 { get; private set; }
        public static Sprite ChamferPill4 { get; private set; }
        public static Sprite ChamferPillBorder4 { get; private set; }

        // Procedural utility sprites
        public static Sprite Solid { get; private set; }
        public static Sprite Circle { get; private set; }
        public static Sprite GaugeDonut { get; private set; }
        public static Sprite RadarGrid { get; private set; }
        public static Sprite RadarSweep { get; private set; }
        public static Sprite ScanlineTile { get; private set; }
        public static Sprite HazardStripe { get; private set; }
        public static Sprite DisplayGlassVignette { get; private set; }
        public static Sprite TacticalMicroGrid { get; private set; }
        public static Sprite TacScopeGrid { get; private set; }
        public static Sprite BrushedMetalTile { get; private set; }
        public static Sprite FrostedGlassTile { get; private set; }
        public static Sprite EdgeGlowStrip { get; private set; }
        public static Sprite EdgeGlowStripV { get; private set; }

        // Combat HUD & Wheel overlays
        public static Sprite BracketCorner { get; private set; }
        public static Sprite SpotSeen { get; private set; }
        public static Sprite SpotHarmless { get; private set; }
        public static Sprite PreLockDiamond { get; private set; }
        public static Sprite NotchChevron { get; private set; }
        public static Sprite JamArc { get; private set; }
        public static Sprite RadialWedge5 { get; private set; }
        public static Sprite RadialWedge5Border { get; private set; }
        public static Sprite OctagonHub { get; private set; }
        public static Sprite OctagonHubBorder { get; private set; }

        // 8 Distinct Target Category Silhouettes (64x64)
        public static Sprite CatMissile { get; private set; }
        public static Sprite CatSamRadar { get; private set; }
        public static Sprite CatAircraft { get; private set; }
        public static Sprite CatShip { get; private set; }
        public static Sprite CatArmor { get; private set; }
        public static Sprite CatIfv { get; private set; }
        public static Sprite CatBuilding { get; private set; }
        public static Sprite CatLogistics { get; private set; }

        // 11 Crisp Vector UI Icons (48x48)
        public static Sprite IconCloseX { get; private set; }
        public static Sprite IconArrowUp { get; private set; }
        public static Sprite IconArrowDown { get; private set; }
        public static Sprite IconPlus { get; private set; }
        public static Sprite IconMinus { get; private set; }
        public static Sprite IconAudioOn { get; private set; }
        public static Sprite IconAudioOff { get; private set; }
        public static Sprite IconGripDots { get; private set; }
        public static Sprite IconLaser { get; private set; }
        public static Sprite IconJamWave { get; private set; }
        public static Sprite IconJetMini { get; private set; }
        public static Sprite IconAlert { get; private set; }
        public static Sprite IconGear { get; private set; }
        public static Sprite IconHelpQ { get; private set; }
        public static Sprite IconCheck { get; private set; }
        public static Sprite IconGun { get; private set; }

        // 8 Compact Tactical Intent Action Icons (48x48)
        public static Sprite IconActStandby { get; private set; }
        public static Sprite IconActFire { get; private set; }
        public static Sprite IconActRange { get; private set; }
        public static Sprite IconActAlign { get; private set; }
        public static Sprite IconActClimb { get; private set; }
        public static Sprite IconActHold { get; private set; }
        public static Sprite IconActRtb { get; private set; }
        public static Sprite IconActPassive { get; private set; }

        // Selectable Classic World Reticles (64x64)
        public static Sprite ReticleAceBox { get; private set; }
        public static Sprite ReticleTriangle { get; private set; }
        public static Sprite ReticleDiamond { get; private set; }

        public static void EnsureLoaded()
        {
            if (_loaded && Solid != null && RadialWedge5 != null && CatAircraft != null && ReticleAceBox != null && IconGear != null && IconActFire != null && BrushedMetalTile != null && FrostedGlassTile != null)
                return;

            // 9-slice chamfered geometry
            ChamferFill12 = MakeChamfer(64, 12f, false, false, 0f, new Vector4(14f, 14f, 14f, 14f));
            ChamferBorder12 = MakeChamfer(64, 12f, false, true, 1.5f, new Vector4(14f, 14f, 14f, 14f));
            ChamferFill6 = MakeChamfer(48, 6f, false, false, 0f, new Vector4(8f, 8f, 8f, 8f));
            ChamferBorder6 = MakeChamfer(48, 6f, false, true, 1.5f, new Vector4(8f, 8f, 8f, 8f));
            ChamferPill4 = MakeChamfer(32, 4f, true, false, 0f, new Vector4(6f, 6f, 6f, 6f));
            ChamferPillBorder4 = MakeChamfer(32, 4f, true, true, 1.5f, new Vector4(6f, 6f, 6f, 6f));

            // Utilities
            Solid = MakeSolid(4);
            Circle = MakeCircle(64);
            GaugeDonut = MakeGaugeDonut(96, 11f);
            RadarGrid = MakeRadarGrid(256, 128);
            RadarSweep = MakeRadarSweep(256);
            ScanlineTile = MakeScanlineTile(4);
            HazardStripe = MakeHazardStripe(16);
            DisplayGlassVignette = MakeDisplayGlassVignette(128);
            TacticalMicroGrid = MakeTacticalMicroGrid(64);
            TacScopeGrid = MakeTacScopeGrid(512);
            BrushedMetalTile = MakeBrushedMetalTile(256);
            FrostedGlassTile = MakeFrostedGlassTile(128);
            EdgeGlowStrip = MakeEdgeGlowStripH(64, 4);
            EdgeGlowStripV = MakeEdgeGlowStripV(4, 64);

            // HUD & Wheel overlays
            BracketCorner = MakeBracketCorner(64, 3.2f);
            SpotSeen = MakeSpotSeen(32);
            SpotHarmless = MakeSpotHarmless(32);
            PreLockDiamond = MakePreLockDiamond(48, 3.8f);
            NotchChevron = MakeNotchChevron(64);
            JamArc = MakeJamArc(64);
            RadialWedge5 = MakeRadialWedge5(512, false, 0f);
            RadialWedge5Border = MakeRadialWedge5(512, true, 3.0f);
            OctagonHub = MakeOctagon(192, false, 0f);
            OctagonHubBorder = MakeOctagon(192, true, 2.5f);

            // 8 Category Silhouettes
            CatMissile = MakeCatMissile(64);
            CatSamRadar = MakeCatSamRadar(64);
            CatAircraft = MakeCatAircraft(64);
            CatShip = MakeCatShip(64);
            CatArmor = MakeCatArmor(64);
            CatIfv = MakeCatIfv(64);
            CatBuilding = MakeCatBuilding(64);
            CatLogistics = MakeCatLogistics(64);

            // 11 Vector UI Icons
            IconCloseX = MakeIconCloseX(48);
            IconArrowUp = MakeIconArrow(48, true);
            IconArrowDown = MakeIconArrow(48, false);
            IconPlus = MakeIconPlusMinus(48, true);
            IconMinus = MakeIconPlusMinus(48, false);
            IconAudioOn = MakeIconAudio(48, true);
            IconAudioOff = MakeIconAudio(48, false);
            IconGripDots = MakeIconGripDots(48);
            IconLaser = MakeIconLaser(48);
            IconJamWave = MakeIconJamWave(48);
            IconJetMini = MakeCatAircraft(48);
            IconAlert = MakeIconAlert(48);
            IconGear = MakeIconGear(48);
            IconHelpQ = MakeIconHelpQ(48);
            IconCheck = MakeIconCheck(48);
            IconGun = MakeIconGun(48);

            // 8 Tactical Intent Action Icons
            IconActStandby = MakeIconActStandby(48);
            IconActFire = MakeIconActFire(48);
            IconActRange = MakeIconActRange(48);
            IconActAlign = MakeIconActAlign(48);
            IconActClimb = MakeIconActClimb(48);
            IconActHold = MakeIconActHold(48);
            IconActRtb = MakeIconActRtb(48);
            IconActPassive = MakeIconActPassive(48);

            // Classic World Reticles
            ReticleAceBox = MakeReticleAceBox(64);
            ReticleTriangle = MakeReticleTriangle(64);
            ReticleDiamond = MakeReticleDiamond(64);

            _loaded = true;
        }

        public static Sprite GetIntentIcon(WsoIntentIcon icon)
        {
            EnsureLoaded();
            switch (icon)
            {
                case WsoIntentIcon.Standby:       return IconActStandby;
                case WsoIntentIcon.Firing:        return IconActFire;
                case WsoIntentIcon.ClosingRange:  return IconActRange;
                case WsoIntentIcon.AlignNose:     return IconActAlign;
                case WsoIntentIcon.ClimbLoft:     return IconActClimb;
                case WsoIntentIcon.HoldSalvo:     return IconActHold;
                case WsoIntentIcon.DefendEw:      return IconJamWave;
                case WsoIntentIcon.RtbWinchester: return IconActRtb;
                case WsoIntentIcon.MpPassive:     return IconActPassive;
                default:                          return Solid;
            }
        }

        public static Sprite GetCategorySprite(TargetCategory cat)
        {
            EnsureLoaded();
            switch (cat)
            {
                case TargetCategory.IncomingMissile:    return CatMissile;
                case TargetCategory.SamRadarAA:         return CatSamRadar;
                case TargetCategory.Aircraft:           return CatAircraft;
                case TargetCategory.Ship:               return CatShip;
                case TargetCategory.HeavyArmor:         return CatArmor;
                case TargetCategory.LightArtillery:     return CatIfv;
                case TargetCategory.ProductionBuilding: return CatBuilding;
                case TargetCategory.LogisticsOther:     return CatLogistics;
                default:                                return CatLogistics;
            }
        }

        // =====================================================================
        // Texture & SDF Helpers
        // =====================================================================
        private static Sprite FinalizeSprite(
            int w, int h, Color32[] pixels, bool mipChain,
            TextureWrapMode wrap, Vector4 border)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = wrap,
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };
            tex.SetPixels32(pixels);
            tex.Apply(mipChain, false);

            var sp = Sprite.Create(
                tex,
                new Rect(0f, 0f, w, h),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                border);
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        private static Color32 WhiteA(float a)
        {
            byte ab = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
            return new Color32(255, 255, 255, ab);
        }

        private static float FillAA(float sdfPx, float aa = 0.7f)
        {
            return Mathf.Clamp01((aa - sdfPx) / (aa * 2f));
        }

        private static float StrokeAA(float absDistPx, float halfWidth, float aa = 0.65f)
        {
            return Mathf.Clamp01((halfWidth + aa - absDistPx) / (aa * 2f));
        }

        // Native phosphor neon: crisp analytic stroke core + same-hue gaussian bloom.
        // Pure white RGB (255,255,255,a) so Unity tinting yields the native HUD glow with ZERO black outline.
        private static float GlowStroke(float absDistPx, float halfWidth, float sigma, float glowStrength = 0.36f, float aa = 0.65f)
        {
            float core = StrokeAA(absDistPx, halfWidth, aa);
            float glow = Mathf.Exp(-absDistPx * absDistPx / (sigma * sigma)) * glowStrength;
            return Mathf.Clamp01(Mathf.Max(core, glow));
        }

        private static float GlowFill(float sdfPx, float sigma, float glowStrength = 0.32f, float aa = 0.7f)
        {
            float core = FillAA(sdfPx, aa);
            float dOut = Mathf.Max(0f, sdfPx);
            float glow = Mathf.Exp(-dOut * dOut / (sigma * sigma)) * glowStrength;
            return Mathf.Max(core, glow);
        }

        private static float SdBox(Vector2 p, Vector2 center, Vector2 halfSize)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - center.x) - halfSize.x,
                                    Mathf.Abs(p.y - center.y) - halfSize.y);
            float outLen = Mathf.Sqrt(Mathf.Max(d.x, 0f) * Mathf.Max(d.x, 0f) +
                                      Mathf.Max(d.y, 0f) * Mathf.Max(d.y, 0f));
            return outLen + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        private static float SdCircle(Vector2 p, Vector2 c, float r)
        {
            return Vector2.Distance(p, c) - r;
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float SdCapsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            return SdSegment(p, a, b) - r;
        }

        private static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
            Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
            Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
            Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));
            float minSq = Mathf.Min(d0.x, Mathf.Min(d1.x, d2.x));
            float minSgn = Mathf.Min(d0.y, Mathf.Min(d1.y, d2.y));
            return -Mathf.Sqrt(minSq) * Mathf.Sign(minSgn);
        }

        private static float SdChamferRect(float px, float py, float w, float h, float pad, float cut, bool allFour)
        {
            float left = pad;
            float right = w - pad;
            float bot = pad;
            float top = h - pad;

            float d = Mathf.Max(Mathf.Max(left - px, px - right), Mathf.Max(bot - py, py - top));

            // Top-Left diagonal (x + (h - y) >= 2*pad + cut)
            float dTL = ((pad - px) + (py - (h - pad)) + cut) * InvSqrt2;
            d = Mathf.Max(d, dTL);

            // Bottom-Right diagonal ((w - x) + y >= 2*pad + cut)
            float dBR = ((px - (w - pad)) + (pad - py) + cut) * InvSqrt2;
            d = Mathf.Max(d, dBR);

            if (allFour)
            {
                float dTR = ((px - (w - pad)) + (py - (h - pad)) + cut) * InvSqrt2;
                float dBL = ((pad - px) + (pad - py) + cut) * InvSqrt2;
                d = Mathf.Max(d, Mathf.Max(dTR, dBL));
            }
            return d;
        }

        // =====================================================================
        // 9-Slice Chamfers
        // =====================================================================
        private static Sprite MakeChamfer(int size, float cut, bool allFour, bool borderOnly, float stroke, Vector4 sliceBorder)
        {
            var pixels = new Color32[size * size];
            float pad = 0.5f;
            float half = stroke * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = SdChamferRect(x + 0.5f, y + 0.5f, size, size, pad, cut, allFour);
                    float a = borderOnly
                        ? StrokeAA(Mathf.Abs(sdf + half), half, 0.6f)
                        : FillAA(sdf, 0.65f);
                    pixels[y * size + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(size, size, pixels, false, TextureWrapMode.Clamp, sliceBorder);
        }

        // =====================================================================
        // Utility Sprites
        // =====================================================================
        private static Sprite MakeSolid(int size)
        {
            var pixels = new Color32[size * size];
            var white = new Color32(255, 255, 255, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = white;
            return FinalizeSprite(size, size, pixels, false, TextureWrapMode.Clamp, Vector4.zero);
        }

        // Smooth quadratic edge-glow falloff: opaque at x=0 -> transparent at x=w-1
        private static Sprite MakeEdgeGlowStripH(int w, int h)
        {
            var pixels = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float t = 1f - (float)x / Mathf.Max(1, w - 1);
                Color32 c = WhiteA(t * t);
                for (int y = 0; y < h; y++)
                    pixels[y * w + x] = c;
            }
            return FinalizeSprite(w, h, pixels, false, TextureWrapMode.Clamp, Vector4.zero);
        }

        // Smooth quadratic edge-glow falloff: opaque at top (y=h-1) -> transparent at bottom (y=0)
        private static Sprite MakeEdgeGlowStripV(int w, int h)
        {
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / Mathf.Max(1, h - 1);
                Color32 c = WhiteA(t * t);
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = c;
            }
            return FinalizeSprite(w, h, pixels, false, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCircle(int size)
        {
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) +
                                         (y + 0.5f - half) * (y + 0.5f - half));
                    pixels[y * size + x] = WhiteA(FillAA(d - r, 0.75f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeDisplayGlassVignette(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size; // 0 bottom .. 1 top
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size; // 0 left .. 1 right
                    // Smooth recessed dark edge vignette only (zero discontinuous sheen halo).
                    float dx = (nx - 0.5f) * 2f;
                    float dy = (ny - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float vig = Mathf.Clamp01((r - 0.48f) / 0.92f);
                    float a = vig * vig * 0.44f;
                    pixels[y * size + x] = a <= 0.002f
                        ? new Color32(0, 0, 0, 0)
                        : new Color32(3, 5, 7, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeBrushedMetalTile(int size)
        {
            var pixels = new Color32[size * size];
            // Deterministic hash-driven horizontal brushed anodized metal streaks (210..255).
            for (int y = 0; y < size; y++)
            {
                uint rowSeed = (uint)(y * 747796405u + 2891336453u);
                rowSeed ^= rowSeed >> 16;
                rowSeed *= 2246822519u;
                float rowBase = 224f + (rowSeed & 255u) / 255f * 20f;
                for (int x = 0; x < size; x++)
                {
                    uint h = (uint)((x >> 3) * 374761393u + y * 668265263u);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    float streak = ((h & 255u) / 255f - 0.5f) * 24f;

                    uint h2 = (uint)(x * 2654435761u ^ (uint)(y * 1597334677u));
                    h2 ^= h2 >> 15;
                    float micro = ((h2 & 63u) / 63f - 0.5f) * 8f;

                    byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(rowBase + streak + micro), 210, 255);
                    pixels[y * size + x] = new Color32(v, v, (byte)Mathf.Min(255, v + 2), 255);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Repeat, Vector4.zero);
        }

        private static Sprite MakeFrostedGlassTile(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    uint h = (uint)(x * 374761393u + y * 668265263u + 1442695041u);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    h ^= h >> 16;
                    byte a = (byte)(14 + (h % 21u)); // 14..34 subtle optical grain
                    byte lum = (byte)(215 + ((h >> 8) % 41u)); // soft white/cool-gray
                    byte blue = (byte)Mathf.Min(255, lum + 8);
                    pixels[y * size + x] = new Color32(lum, (byte)Mathf.Min(255, lum + 4), blue, a);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Repeat, Vector4.zero);
        }

        private static Sprite MakeTacticalMicroGrid(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool onLine = x == 0 || y == 0;
                    bool onTick = (x == 0 && (y <= 2 || y >= size - 2)) || (y == 0 && (x <= 2 || x >= size - 2));
                    byte a = onTick ? (byte)110 : (onLine ? (byte)48 : (byte)0);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Repeat, Vector4.zero);
        }

        private static Sprite MakeTacScopeGrid(int size)
        {
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float rOuter = half - 3f;
            float rMid = rOuter * (18f / 36f);
            float rClose = rOuter * (6f / 36f);
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > rOuter + 1.5f) { pixels[y * size + x] = new Color32(0, 0, 0, 0); continue; }

                    float a = 0f;
                    // Subtle recessed dark phosphor fill inside outer ring only
                    if (d < rOuter) a = Mathf.Max(a, 0.04f);

                    // 3 razor-sharp concentric range-band rings (CLOSE 6k, MID 18k, FAR 36k)
                    a = Mathf.Max(a, StrokeAA(Mathf.Abs(d - rClose), 0.75f, 0.75f) * 0.78f);
                    a = Mathf.Max(a, StrokeAA(Mathf.Abs(d - rMid), 0.80f, 0.75f) * 0.82f);
                    a = Mathf.Max(a, StrokeAA(Mathf.Abs(d - rOuter), 1.15f, 0.80f) * 0.95f);

                    // Thin 1px cardinal crosshairs clipped strictly inside outer ring
                    if (d <= rOuter)
                    {
                        if (Mathf.Abs(dx) < 0.7f || Mathf.Abs(dy) < 0.7f)
                            a = Mathf.Max(a, 0.24f);
                        // 12 crisp outer compass tick marks every 30 deg
                        if (d >= rOuter - 9f && d <= rOuter)
                        {
                            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                            float mod = Mathf.Abs(Mathf.Repeat(ang + 15f, 30f) - 15f);
                            float arcDist = mod * Mathf.Deg2Rad * d;
                            if (arcDist < 0.9f) a = Mathf.Max(a, 0.70f);
                        }
                    }

                    pixels[y * size + x] = WhiteA(Mathf.Clamp01(a));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeGaugeDonut(int size, float thickness)
        {
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float outer = half - 2f;
            float mid = outer - thickness * 0.5f;
            float halfThick = thickness * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) +
                                         (y + 0.5f - half) * (y + 0.5f - half));
                    pixels[y * size + x] = WhiteA(StrokeAA(Mathf.Abs(d - mid), halfThick, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeRadarGrid(int w, int h)
        {
            var pixels = new Color32[w * h];
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;

                    // Concentric range rings
                    if (Mathf.Abs(d - 24f) < 0.85f || Mathf.Abs(d - 46f) < 0.85f || Mathf.Abs(d - 80f) < 0.85f || Mathf.Abs(d - 114f) < 0.85f)
                        a = Mathf.Max(a, 0.24f);

                    // Subtle crosshair axes
                    if (Mathf.Abs(dx) < 0.65f || Mathf.Abs(dy) < 0.65f)
                        a = Mathf.Max(a, 0.18f);

                    // Fine tactical grid dots
                    if (x % 32 == 0 || y % 32 == 0)
                        a = Mathf.Max(a, 0.06f);

                    // Corner L-ticks
                    bool nearL = x < 10 || x >= w - 10;
                    bool nearV = y < 10 || y >= h - 10;
                    bool edgeH = y == 1 || y == h - 2;
                    bool edgeV = x == 1 || x == w - 2;
                    if ((nearL && edgeH) || (nearV && edgeV))
                        a = Mathf.Max(a, 0.42f);

                    pixels[y * w + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(w, h, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeRadarSweep(int size)
        {
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float maxR = half - 2f;
            const float sweepDeg = 56f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > maxR || r < 4f)
                    {
                        pixels[y * size + x] = WhiteA(0f);
                        continue;
                    }
                    // Leading edge at +Y (angle 0), trailing clockwise into -X/+Y quadrant.
                    float angDeg = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                    if (angDeg < 0f) angDeg += 360f;
                    // Trailing arc lies in [360 - sweepDeg, 360] (counter-clockwise behind leading edge).
                    float behind = 360f - angDeg;
                    float a = 0f;
                    if (angDeg <= 1.2f)
                    {
                        a = 0.85f * (1f - angDeg / 1.2f) * (1f - 0.15f * (r / maxR));
                    }
                    else if (behind >= 0f && behind <= sweepDeg)
                    {
                        float t = 1f - (behind / sweepDeg);
                        float radialFade = 0.55f + 0.45f * (r / maxR);
                        a = t * t * 0.36f * radialFade;
                    }
                    pixels[y * size + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeScanlineTile(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float a = (y == 0) ? 0.025f : 0f;
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = WhiteA(a);
            }
            return FinalizeSprite(size, size, pixels, false, TextureWrapMode.Repeat, Vector4.zero);
        }

        private static Sprite MakeHazardStripe(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int mod = (x + y) % size;
                    float a = (mod < 7) ? 0.90f : 0f;
                    // Soft 1px bevel on transitions
                    if (mod == 0 || mod == 7) a = 0.45f;
                    pixels[y * size + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(size, size, pixels, false, TextureWrapMode.Repeat, Vector4.zero);
        }

        // =====================================================================
        // Combat HUD & Radial Wheel Overlays
        // =====================================================================
        private static Sprite MakeBracketCorner(int size, float thickness)
        {
            var pixels = new Color32[size * size];
            // Inset the L by a padding margin so the neon bloom fades out inside the texture
            // instead of being cut flat at the sprite edges (made markers look clipped).
            float pad = size * 0.24f;
            float armLen = size * 0.46f;
            float half = thickness * 0.5f;
            float cornerX = pad + half;
            float cornerY = size - pad - half;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    // Top-left L-bracket: horizontal arm along the top, vertical arm down the left.
                    float dTop = SdBox(p, new Vector2(cornerX + armLen * 0.5f, cornerY), new Vector2(armLen * 0.5f, half));
                    float dLeft = SdBox(p, new Vector2(cornerX, cornerY - armLen * 0.5f), new Vector2(half, armLen * 0.5f));
                    pixels[y * size + x] = WhiteA(GlowFill(Mathf.Min(dTop, dLeft), 3.2f, 0.52f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        // Crisp hollow avionics diamond tick ("WSO sees this enemy"), 32x32 with generous padding.
        private static Sprite MakeSpotSeen(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 t = new Vector2(0.50f, 0.84f);
            Vector2 b = new Vector2(0.50f, 0.16f);
            Vector2 l = new Vector2(0.16f, 0.50f);
            Vector2 r = new Vector2(0.84f, 0.50f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float d = Mathf.Min(Mathf.Min(SdSegment(p, t, r), SdSegment(p, r, b)),
                                        Mathf.Min(SdSegment(p, b, l), SdSegment(p, l, t))) - 0.042f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 1.6f, 0.16f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        // Crisp hollow circle with diagonal slash ("harmless / unarmed or ignored"), 32x32 padded.
        private static Sprite MakeSpotHarmless(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.50f, 0.50f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float ring = Mathf.Abs(Vector2.Distance(p, c) - 0.32f) - 0.042f;
                    float slash = SdSegment(p, new Vector2(0.23f, 0.23f), new Vector2(0.77f, 0.77f)) - 0.042f;
                    float d = Mathf.Min(ring, slash);
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 1.6f, 0.16f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakePreLockDiamond(int size, float strokePx)
        {
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float pad = 3.5f;
            Vector2 top = new Vector2(half, size - pad);
            Vector2 right = new Vector2(size - pad, half);
            Vector2 bot = new Vector2(half, pad);
            Vector2 left = new Vector2(pad, half);
            float strokeHalf = strokePx * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d1 = SdSegment(p, top, right);
                    float d2 = SdSegment(p, right, bot);
                    float d3 = SdSegment(p, bot, left);
                    float d4 = SdSegment(p, left, top);
                    float d = Mathf.Min(Mathf.Min(d1, d2), Mathf.Min(d3, d4));
                    pixels[y * size + x] = WhiteA(GlowStroke(d, strokeHalf, 4.6f, 0.54f, 0.6f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeNotchChevron(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Bold double chevron pointing right
                    float c1Top = SdSegment(p, new Vector2(0.46f, 0.80f), new Vector2(0.84f, 0.50f));
                    float c1Bot = SdSegment(p, new Vector2(0.46f, 0.20f), new Vector2(0.84f, 0.50f));
                    float c2Top = SdSegment(p, new Vector2(0.16f, 0.80f), new Vector2(0.54f, 0.50f));
                    float c2Bot = SdSegment(p, new Vector2(0.16f, 0.20f), new Vector2(0.54f, 0.50f));
                    float d = Mathf.Min(Mathf.Min(c1Top, c1Bot), Mathf.Min(c2Top, c2Bot)) - 0.068f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 4.2f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeJamArc(int size)
        {
            var pixels = new Color32[size * size];
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - c) / c;
                    float dy = (y + 0.5f - c) / c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Abs(Mathf.Atan2(dy, dx)); // 0 = right

                    float arc1 = Mathf.Abs(r - 0.44f) - 0.055f;
                    float arc2 = Mathf.Abs(r - 0.74f) - 0.055f;
                    float aArc = 0f;
                    if (ang < 1.05f)
                    {
                        float d = Mathf.Min(arc1, arc2) * c;
                        float angFade = Mathf.Clamp01((1.05f - ang) * 8f);
                        aArc = FillAA(d, 0.7f) * angFade;
                    }
                    float dot = FillAA((r - 0.16f) * c, 0.7f);
                    pixels[y * size + x] = WhiteA(Mathf.Max(aArc, dot));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeRadialWedge5(int size, bool borderOnly, float strokePx)
        {
            var pixels = new Color32[size * size];
            float c = size * 0.5f;
            const float innerR = 0.36f;
            const float outerR = 0.94f;
            const float halfSectorRad = 36f * Mathf.Deg2Rad;
            float cosH = Mathf.Cos(halfSectorRad);
            float sinH = Mathf.Sin(halfSectorRad);
            const float gapHalf = 0.014f; // parallel gap yielding ~3.5° visual separation across the band
            float strokeHalf = strokePx * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float py = (y + 0.5f - c) / c;
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f - c) / c;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float dOuter = r - outerR;
                    float dInner = innerR - r;
                    float dSide = (Mathf.Abs(px) * cosH - py * sinH) + gapHalf;

                    float sdfPx = Mathf.Max(Mathf.Max(dOuter, dInner), dSide) * c;
                    float a = borderOnly
                        ? StrokeAA(Mathf.Abs(sdfPx + strokeHalf), strokeHalf, 0.85f)
                        : FillAA(sdfPx, 0.85f);
                    pixels[y * size + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeOctagon(int size, bool borderOnly, float strokePx)
        {
            var pixels = new Color32[size * size];
            float cut = size * 0.27f;
            float pad = 4f;
            float strokeHalf = strokePx * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = SdChamferRect(x + 0.5f, y + 0.5f, size, size, pad, cut, true);
                    float a = borderOnly
                        ? StrokeAA(Mathf.Abs(sdf + strokeHalf), strokeHalf, 0.75f)
                        : FillAA(sdf, 0.75f);
                    pixels[y * size + x] = WhiteA(a);
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        // =====================================================================
        // 8 Distinct Target Category Silhouettes (normalized 0..1 space)
        // =====================================================================
        private static Sprite MakeCatMissile(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Rotate -45 deg around center so missile climbs bottom-left -> top-right
                    Vector2 q = p - new Vector2(0.5f, 0.5f);
                    float u = (q.x + q.y) * InvSqrt2;  // along body (-tail .. +nose)
                    float v = (-q.x + q.y) * InvSqrt2; // across body
                    var r = new Vector2(u, v);

                    float body = SdCapsule(r, new Vector2(-0.34f, 0f), new Vector2(0.24f, 0f), 0.068f);
                    float nose = SdTriangle(r, new Vector2(0.46f, 0f), new Vector2(0.20f, 0.072f), new Vector2(0.20f, -0.072f));
                    float tailU = SdTriangle(r, new Vector2(-0.18f, 0f), new Vector2(-0.42f, 0.20f), new Vector2(-0.38f, 0.02f));
                    float tailD = SdTriangle(r, new Vector2(-0.18f, 0f), new Vector2(-0.38f, -0.02f), new Vector2(-0.42f, -0.20f));
                    float finU = SdTriangle(r, new Vector2(0.10f, 0f), new Vector2(-0.04f, 0.13f), new Vector2(-0.06f, 0.02f));
                    float finD = SdTriangle(r, new Vector2(0.10f, 0f), new Vector2(-0.06f, -0.02f), new Vector2(-0.04f, -0.13f));
                    float d = Mathf.Min(Mathf.Min(body, nose), Mathf.Min(Mathf.Min(tailU, tailD), Mathf.Min(finU, finD)));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.8f, 0.30f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatSamRadar(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Parabolic dish tilted up-right
                    Vector2 dc = new Vector2(0.36f, 0.50f);
                    float distDish = Vector2.Distance(p, dc);
                    float dishAngle = Mathf.Atan2(p.y - dc.y, p.x - dc.x);
                    float dish = (dishAngle > 0.35f && dishAngle < 2.15f) ? Mathf.Abs(distDish - 0.16f) - 0.042f : 1f;
                    // Feed horn arm + tip
                    float arm = SdSegment(p, new Vector2(0.36f, 0.50f), new Vector2(0.49f, 0.64f)) - 0.024f;
                    float horn = SdCircle(p, new Vector2(0.49f, 0.64f), 0.036f);
                    // Tripod base
                    float legL = SdSegment(p, new Vector2(0.32f, 0.36f), new Vector2(0.18f, 0.14f)) - 0.032f;
                    float legR = SdSegment(p, new Vector2(0.32f, 0.36f), new Vector2(0.48f, 0.14f)) - 0.032f;
                    float baseBar = SdBox(p, new Vector2(0.33f, 0.15f), new Vector2(0.20f, 0.032f));
                    float post = SdBox(p, new Vector2(0.32f, 0.38f), new Vector2(0.055f, 0.055f));

                    // Two subtle radio wave arcs emitting up-right
                    Vector2 wc = new Vector2(0.49f, 0.64f);
                    float wr = Vector2.Distance(p, wc);
                    float wa = Mathf.Atan2(p.y - wc.y, p.x - wc.x);
                    float waves = 1f;
                    if (wa > -0.15f && wa < 1.35f)
                    {
                        float w1 = Mathf.Abs(wr - 0.17f) - 0.026f;
                        float w2 = Mathf.Abs(wr - 0.31f) - 0.026f;
                        waves = Mathf.Min(w1, w2);
                    }

                    float d = Mathf.Min(Mathf.Min(dish, Mathf.Min(arm, horn)),
                              Mathf.Min(Mathf.Min(legL, legR), Mathf.Min(baseBar, Mathf.Min(post, waves))));
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatAircraft(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Mirror symmetrically around x = 0.5
                    var m = new Vector2(0.5f + Mathf.Abs(p.x - 0.5f), p.y);
                    float fuselage = SdCapsule(m, new Vector2(0.5f, 0.12f), new Vector2(0.5f, 0.74f), 0.068f);
                    float nose = SdTriangle(m, new Vector2(0.5f, 0.90f), new Vector2(0.57f, 0.66f), new Vector2(0.49f, 0.66f));
                    float mainWing = SdTriangle(m, new Vector2(0.54f, 0.62f), new Vector2(0.92f, 0.30f), new Vector2(0.54f, 0.30f));
                    float wingCut = SdTriangle(m, new Vector2(0.56f, 0.28f), new Vector2(0.92f, 0.26f), new Vector2(0.56f, 0.34f));
                    float tailPlane = SdTriangle(m, new Vector2(0.55f, 0.28f), new Vector2(0.76f, 0.12f), new Vector2(0.55f, 0.11f));
                    float nozzle = SdBox(m, new Vector2(0.56f, 0.11f), new Vector2(0.032f, 0.05f));

                    float d = Mathf.Min(Mathf.Min(fuselage, nose), Mathf.Min(mainWing, Mathf.Min(tailPlane, nozzle)));
                    d = Mathf.Max(d, -wingCut);
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatShip(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Warship side profile
                    float hullMid = SdBox(p, new Vector2(0.44f, 0.30f), new Vector2(0.32f, 0.085f));
                    float bow = SdTriangle(p, new Vector2(0.92f, 0.42f), new Vector2(0.73f, 0.385f), new Vector2(0.73f, 0.215f));
                    float stern = SdTriangle(p, new Vector2(0.09f, 0.385f), new Vector2(0.14f, 0.215f), new Vector2(0.14f, 0.385f));
                    float bridge = SdBox(p, new Vector2(0.48f, 0.46f), new Vector2(0.15f, 0.085f));
                    float bridgeTop = SdBox(p, new Vector2(0.44f, 0.56f), new Vector2(0.08f, 0.045f));
                    float mast = SdSegment(p, new Vector2(0.44f, 0.60f), new Vector2(0.44f, 0.76f)) - 0.022f;
                    float mastBar = SdBox(p, new Vector2(0.44f, 0.70f), new Vector2(0.075f, 0.018f));
                    float turret = SdBox(p, new Vector2(0.68f, 0.42f), new Vector2(0.055f, 0.036f));
                    float gun = SdSegment(p, new Vector2(0.72f, 0.43f), new Vector2(0.83f, 0.46f)) - 0.014f;

                    float d = Mathf.Min(Mathf.Min(hullMid, Mathf.Min(bow, stern)),
                              Mathf.Min(Mathf.Min(bridge, bridgeTop), Mathf.Min(Mathf.Min(mast, mastBar), Mathf.Min(turret, gun))));
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatArmor(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // MBT side profile: tracks + sloped hull + low rounded turret + long barrel
                    float tracks = SdCapsule(p, new Vector2(0.18f, 0.30f), new Vector2(0.72f, 0.30f), 0.115f);
                    float trackCut = SdCapsule(p, new Vector2(0.21f, 0.30f), new Vector2(0.69f, 0.30f), 0.045f);
                    float hull = SdBox(p, new Vector2(0.45f, 0.42f), new Vector2(0.32f, 0.07f));
                    float glacis = SdTriangle(p, new Vector2(0.83f, 0.35f), new Vector2(0.75f, 0.49f), new Vector2(0.70f, 0.35f));
                    float turret = SdCapsule(p, new Vector2(0.32f, 0.54f), new Vector2(0.56f, 0.54f), 0.088f);
                    float cupola = SdBox(p, new Vector2(0.40f, 0.64f), new Vector2(0.055f, 0.025f));
                    float barrel = SdSegment(p, new Vector2(0.58f, 0.55f), new Vector2(0.92f, 0.57f)) - 0.026f;

                    float trackFinal = Mathf.Max(tracks, -trackCut);
                    float wheels = 1f;
                    for (int i = 0; i < 5; i++)
                    {
                        float wx = 0.20f + i * 0.125f;
                        wheels = Mathf.Min(wheels, SdCircle(p, new Vector2(wx, 0.30f), 0.046f));
                    }

                    float d = Mathf.Min(Mathf.Min(trackFinal, wheels),
                              Mathf.Min(Mathf.Min(hull, glacis), Mathf.Min(turret, Mathf.Min(cupola, barrel))));
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatIfv(int size)
        {
            var pixels = new Color32[size * size];
            float[] wxs = { 0.22f, 0.44f, 0.66f }; // hoisted out of the pixel loop (was allocated per pixel)
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Wheeled APC/IFV side profile + compact turret + autocannon
                    float hull = SdBox(p, new Vector2(0.42f, 0.43f), new Vector2(0.28f, 0.11f));
                    float nose = SdTriangle(p, new Vector2(0.80f, 0.36f), new Vector2(0.68f, 0.54f), new Vector2(0.64f, 0.32f));
                    float turret = SdBox(p, new Vector2(0.44f, 0.59f), new Vector2(0.11f, 0.06f));
                    float autocannon = SdSegment(p, new Vector2(0.54f, 0.60f), new Vector2(0.84f, 0.62f)) - 0.018f;

                    float wheels = 1f;
                    for (int i = 0; i < wxs.Length; i++)
                        wheels = Mathf.Min(wheels, SdCircle(p, new Vector2(wxs[i], 0.27f), 0.095f));

                    float d = Mathf.Min(Mathf.Min(hull, nose), Mathf.Min(turret, Mathf.Min(autocannon, wheels)));
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatBuilding(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Tactical factory / bunker with sawtooth industrial roof + twin chimney
                    float baseHall = SdBox(p, new Vector2(0.50f, 0.34f), new Vector2(0.36f, 0.18f));
                    float roof1 = SdTriangle(p, new Vector2(0.14f, 0.52f), new Vector2(0.38f, 0.52f), new Vector2(0.14f, 0.66f));
                    float roof2 = SdTriangle(p, new Vector2(0.38f, 0.52f), new Vector2(0.62f, 0.52f), new Vector2(0.38f, 0.66f));
                    float stack1 = SdBox(p, new Vector2(0.72f, 0.66f), new Vector2(0.048f, 0.18f));
                    float stack2 = SdBox(p, new Vector2(0.83f, 0.60f), new Vector2(0.036f, 0.12f));
                    // Cut out doorway bay for architectural silhouette clarity
                    float door = SdBox(p, new Vector2(0.34f, 0.26f), new Vector2(0.075f, 0.095f));
                    float win1 = SdBox(p, new Vector2(0.56f, 0.36f), new Vector2(0.045f, 0.045f));
                    float win2 = SdBox(p, new Vector2(0.71f, 0.36f), new Vector2(0.045f, 0.045f));

                    float d = Mathf.Min(Mathf.Min(baseHall, Mathf.Min(roof1, roof2)), Mathf.Min(stack1, stack2));
                    d = Mathf.Max(d, -door);
                    d = Mathf.Max(d, -win1);
                    d = Mathf.Max(d, -win2);
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeCatLogistics(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Military cargo truck side profile: covered bed + cab + windshield cutout + wheels
                    float cargo = SdBox(p, new Vector2(0.36f, 0.51f), new Vector2(0.24f, 0.17f));
                    float chassis = SdBox(p, new Vector2(0.49f, 0.32f), new Vector2(0.37f, 0.045f));
                    float cabBody = SdBox(p, new Vector2(0.73f, 0.45f), new Vector2(0.11f, 0.13f));
                    float hood = SdBox(p, new Vector2(0.84f, 0.40f), new Vector2(0.055f, 0.08f));
                    float window = SdBox(p, new Vector2(0.76f, 0.49f), new Vector2(0.05f, 0.048f));
                    float w1 = SdCircle(p, new Vector2(0.24f, 0.25f), 0.095f);
                    float w2 = SdCircle(p, new Vector2(0.44f, 0.25f), 0.095f);
                    float w3 = SdCircle(p, new Vector2(0.77f, 0.25f), 0.095f);

                    float body = Mathf.Min(Mathf.Min(cargo, chassis), Mathf.Min(cabBody, hood));
                    body = Mathf.Max(body, -window);
                    float d = Mathf.Min(body, Mathf.Min(w1, Mathf.Min(w2, w3)));
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.7f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        // =====================================================================
        // 11 Crisp Vector UI Icons (48x48)
        // =====================================================================
        private static Sprite MakeIconCloseX(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float d1 = SdSegment(p, new Vector2(0.24f, 0.24f), new Vector2(0.76f, 0.76f));
                    float d2 = SdSegment(p, new Vector2(0.24f, 0.76f), new Vector2(0.76f, 0.24f));
                    pixels[y * size + x] = WhiteA(FillAA((Mathf.Min(d1, d2) - 0.068f) * size, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconArrow(int size, bool up)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float py = (y + 0.5f) / size;
                    if (!up) py = 1f - py;
                    var p = new Vector2((x + 0.5f) / size, py);
                    float l = SdSegment(p, new Vector2(0.20f, 0.34f), new Vector2(0.50f, 0.68f));
                    float r = SdSegment(p, new Vector2(0.80f, 0.34f), new Vector2(0.50f, 0.68f));
                    pixels[y * size + x] = WhiteA(FillAA((Mathf.Min(l, r) - 0.072f) * size, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconPlusMinus(int size, bool isPlus)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float hBar = SdCapsule(p, new Vector2(0.20f, 0.50f), new Vector2(0.80f, 0.50f), 0.072f);
                    float d = hBar;
                    if (isPlus)
                    {
                        float vBar = SdCapsule(p, new Vector2(0.50f, 0.20f), new Vector2(0.50f, 0.80f), 0.072f);
                        d = Mathf.Min(d, vBar);
                    }
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconAudio(int size, bool on)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float spkBox = SdBox(p, new Vector2(0.23f, 0.50f), new Vector2(0.10f, 0.13f));
                    float spkCone = SdTriangle(p, new Vector2(0.26f, 0.50f), new Vector2(0.50f, 0.78f), new Vector2(0.50f, 0.22f));
                    float d = Mathf.Min(spkBox, spkCone);

                    if (on)
                    {
                        float r = Vector2.Distance(p, new Vector2(0.46f, 0.50f));
                        float a = Mathf.Abs(Mathf.Atan2(p.y - 0.50f, p.x - 0.46f));
                        if (a < 0.90f)
                        {
                            float w1 = Mathf.Abs(r - 0.20f) - 0.038f;
                            float w2 = Mathf.Abs(r - 0.36f) - 0.038f;
                            d = Mathf.Min(d, Mathf.Min(w1, w2));
                        }
                    }
                    else
                    {
                        float x1 = SdSegment(p, new Vector2(0.60f, 0.34f), new Vector2(0.86f, 0.66f)) - 0.048f;
                        float x2 = SdSegment(p, new Vector2(0.60f, 0.66f), new Vector2(0.86f, 0.34f)) - 0.048f;
                        d = Mathf.Min(d, Mathf.Min(x1, x2));
                    }

                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconGripDots(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float d = 1f;
                    for (int row = 0; row < 3; row++)
                    {
                        float ry = 0.24f + row * 0.26f;
                        d = Mathf.Min(d, SdCircle(p, new Vector2(0.35f, ry), 0.072f));
                        d = Mathf.Min(d, SdCircle(p, new Vector2(0.65f, ry), 0.072f));
                    }
                    pixels[y * size + x] = WhiteA(FillAA(d * size, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconLaser(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Clean tactical beam + emitter starburst
                    float beam = SdCapsule(p, new Vector2(0.14f, 0.14f), new Vector2(0.68f, 0.68f), 0.055f);
                    Vector2 star = new Vector2(0.70f, 0.70f);
                    float core = SdCircle(p, star, 0.105f);
                    float rayH = SdCapsule(p, star - new Vector2(0.20f, 0f), star + new Vector2(0.20f, 0f), 0.032f);
                    float rayV = SdCapsule(p, star - new Vector2(0f, 0.20f), star + new Vector2(0f, 0.20f), 0.032f);
                    float d = Mathf.Min(Mathf.Min(beam, core), Mathf.Min(rayH, rayV));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.4f, 0.30f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconJamWave(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    Vector2 q = p - new Vector2(0.5f, 0.5f);
                    float r = q.magnitude;
                    float ang = Mathf.Abs(Mathf.Atan2(q.y, q.x)); // 0 = right, PI = left
                    float sideAng = Mathf.Min(ang, Mathf.PI - ang); // mirror left & right waves

                    float d = SdCircle(p, new Vector2(0.5f, 0.5f), 0.095f);
                    if (sideAng < 0.95f)
                    {
                        float w1 = Mathf.Abs(r - 0.25f) - 0.038f;
                        float w2 = Mathf.Abs(r - 0.40f) - 0.038f;
                        d = Mathf.Min(d, Mathf.Min(w1, w2));
                    }
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.6f, 0.28f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconAlert(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 top = new Vector2(0.50f, 0.90f);
            Vector2 bl  = new Vector2(0.10f, 0.14f);
            Vector2 br  = new Vector2(0.90f, 0.14f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Crisp hollow warning triangle + exclamation mark
                    float e1 = SdSegment(p, top, bl);
                    float e2 = SdSegment(p, top, br);
                    float e3 = SdSegment(p, bl, br);
                    float ring = Mathf.Min(e1, Mathf.Min(e2, e3)) - 0.052f;
                    float bar = SdCapsule(p, new Vector2(0.50f, 0.66f), new Vector2(0.50f, 0.39f), 0.052f);
                    float dot = SdCircle(p, new Vector2(0.50f, 0.25f), 0.054f);
                    float d = Mathf.Min(ring, Mathf.Min(bar, dot));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.2f, 0.32f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconGear(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.5f, 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    Vector2 q = p - c;
                    float r = q.magnitude;
                    float a = Mathf.Atan2(q.y, q.x);
                    float tooth = 0.065f * Mathf.Clamp(Mathf.Cos(a * 8f) * 2.2f, -1f, 1f);
                    float outer = r - (0.355f + tooth);
                    float inner = 0.145f - r;
                    float d = Mathf.Max(outer, inner);
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.2f, 0.22f, 0.55f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconHelpQ(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.5f, 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Outer thin circle
                    float ring = Mathf.Abs(Vector2.Distance(p, c) - 0.415f) - 0.036f;
                    // Question mark hook (upper arc right-facing)
                    Vector2 hq = p - new Vector2(0.50f, 0.61f);
                    float hookR = Mathf.Abs(hq.magnitude - 0.125f) - 0.044f;
                    bool hookMask = hq.y >= -0.02f || hq.x >= 0.0f;
                    float hook = hookMask ? hookR : 1f;
                    // Short stem downward
                    float stem = SdCapsule(p, new Vector2(0.50f, 0.485f), new Vector2(0.50f, 0.39f), 0.044f);
                    // Dot
                    float dot = SdCircle(p, new Vector2(0.50f, 0.255f), 0.048f);
                    float d = Mathf.Min(Mathf.Min(ring, hook), Mathf.Min(stem, dot));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.0f, 0.18f, 0.55f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconCheck(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Crisp inbound-confirmation checkmark (missile already en route).
                    float s1 = SdCapsule(p, new Vector2(0.16f, 0.52f), new Vector2(0.40f, 0.26f), 0.072f);
                    float s2 = SdCapsule(p, new Vector2(0.40f, 0.26f), new Vector2(0.86f, 0.78f), 0.078f);
                    float d = Mathf.Min(s1, s2);
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.2f, 0.30f, 0.65f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconGun(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.5f, 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Compact gun crosshair: hollow ring + four cardinal ticks + center dot.
                    float ring = Mathf.Abs(Vector2.Distance(p, c) - 0.30f) - 0.050f;
                    float tTop = SdCapsule(p, new Vector2(0.50f, 0.86f), new Vector2(0.50f, 0.66f), 0.046f);
                    float tBot = SdCapsule(p, new Vector2(0.50f, 0.14f), new Vector2(0.50f, 0.34f), 0.046f);
                    float tL = SdCapsule(p, new Vector2(0.14f, 0.50f), new Vector2(0.34f, 0.50f), 0.046f);
                    float tR = SdCapsule(p, new Vector2(0.86f, 0.50f), new Vector2(0.66f, 0.50f), 0.046f);
                    float dot = SdCircle(p, c, 0.072f);
                    float d = Mathf.Min(Mathf.Min(ring, Mathf.Min(tTop, tBot)), Mathf.Min(Mathf.Min(tL, tR), dot));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.8f, 0.26f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        // =====================================================================
        // 8 Compact Tactical Intent Action Icons (48x48 analytical SDF)
        // =====================================================================
        private static Sprite MakeIconActStandby(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.5f, 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float ring = Mathf.Abs(Vector2.Distance(p, c) - 0.36f) - 0.052f;
                    float dot = SdCircle(p, c, 0.115f);
                    float d = Mathf.Min(ring, dot);
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.8f, 0.24f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActFire(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Sharp twin launch chevrons pointing up-right + short thrust tail
                    float c1a = SdSegment(p, new Vector2(0.48f, 0.80f), new Vector2(0.80f, 0.80f));
                    float c1b = SdSegment(p, new Vector2(0.80f, 0.48f), new Vector2(0.80f, 0.80f));
                    float c2a = SdSegment(p, new Vector2(0.24f, 0.56f), new Vector2(0.56f, 0.56f));
                    float c2b = SdSegment(p, new Vector2(0.56f, 0.24f), new Vector2(0.56f, 0.56f));
                    float tail = SdSegment(p, new Vector2(0.16f, 0.16f), new Vector2(0.42f, 0.42f));
                    float d = Mathf.Min(Mathf.Min(c1a, c1b), Mathf.Min(Mathf.Min(c2a, c2b), tail)) - 0.056f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.2f, 0.30f, 0.62f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActRange(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Converging closing-range bracket: >|<
                    float lTop = SdSegment(p, new Vector2(0.15f, 0.74f), new Vector2(0.37f, 0.50f));
                    float lBot = SdSegment(p, new Vector2(0.15f, 0.26f), new Vector2(0.37f, 0.50f));
                    float mid  = SdSegment(p, new Vector2(0.50f, 0.18f), new Vector2(0.50f, 0.82f));
                    float rTop = SdSegment(p, new Vector2(0.85f, 0.74f), new Vector2(0.63f, 0.50f));
                    float rBot = SdSegment(p, new Vector2(0.85f, 0.26f), new Vector2(0.63f, 0.50f));
                    float d = Mathf.Min(Mathf.Min(lTop, lBot), Mathf.Min(mid, Mathf.Min(rTop, rBot))) - 0.052f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.8f, 0.24f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActAlign(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.42f, 0.50f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Minimalist nose-alignment reticle + forward right-pointing chevron
                    float ring = Mathf.Abs(Vector2.Distance(p, c) - 0.27f) - 0.042f;
                    float tickT = SdSegment(p, new Vector2(0.42f, 0.84f), new Vector2(0.42f, 0.70f)) - 0.040f;
                    float tickB = SdSegment(p, new Vector2(0.42f, 0.16f), new Vector2(0.42f, 0.30f)) - 0.040f;
                    float tickL = SdSegment(p, new Vector2(0.08f, 0.50f), new Vector2(0.22f, 0.50f)) - 0.040f;
                    float chevT = SdSegment(p, new Vector2(0.68f, 0.70f), new Vector2(0.88f, 0.50f)) - 0.052f;
                    float chevB = SdSegment(p, new Vector2(0.68f, 0.30f), new Vector2(0.88f, 0.50f)) - 0.052f;
                    float nose  = SdSegment(p, new Vector2(0.42f, 0.50f), new Vector2(0.84f, 0.50f)) - 0.044f;
                    float d = Mathf.Min(Mathf.Min(ring, nose), Mathf.Min(Mathf.Min(tickT, tickB), Mathf.Min(tickL, Mathf.Min(chevT, chevB))));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.8f, 0.24f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActClimb(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Crisp upward pitch/climb chevron over horizon tick
                    float horizon = SdCapsule(p, new Vector2(0.16f, 0.24f), new Vector2(0.84f, 0.24f), 0.050f);
                    float cL = SdSegment(p, new Vector2(0.20f, 0.48f), new Vector2(0.50f, 0.80f)) - 0.062f;
                    float cR = SdSegment(p, new Vector2(0.80f, 0.48f), new Vector2(0.50f, 0.80f)) - 0.062f;
                    float stem = SdCapsule(p, new Vector2(0.50f, 0.36f), new Vector2(0.50f, 0.72f), 0.046f);
                    float d = Mathf.Min(Mathf.Min(horizon, stem), Mathf.Min(cL, cR));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.8f, 0.26f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActHold(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Twin vertical pause/salvo hold bars with top-bottom bracket
                    float barL = SdCapsule(p, new Vector2(0.36f, 0.32f), new Vector2(0.36f, 0.68f), 0.068f);
                    float barR = SdCapsule(p, new Vector2(0.64f, 0.32f), new Vector2(0.64f, 0.68f), 0.068f);
                    float topB = SdCapsule(p, new Vector2(0.22f, 0.84f), new Vector2(0.78f, 0.84f), 0.038f);
                    float botB = SdCapsule(p, new Vector2(0.22f, 0.16f), new Vector2(0.78f, 0.16f), 0.038f);
                    float d = Mathf.Min(Mathf.Min(barL, barR), Mathf.Min(topB, botB));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.6f, 0.22f, 0.60f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActRtb(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Return-to-base arrow pointing left/down into home chevron + runway tick
                    float shaft = SdSegment(p, new Vector2(0.80f, 0.78f), new Vector2(0.32f, 0.30f)) - 0.056f;
                    float headA = SdSegment(p, new Vector2(0.26f, 0.26f), new Vector2(0.26f, 0.56f)) - 0.056f;
                    float headB = SdSegment(p, new Vector2(0.26f, 0.26f), new Vector2(0.56f, 0.26f)) - 0.056f;
                    float rwy   = SdCapsule(p, new Vector2(0.16f, 0.14f), new Vector2(0.52f, 0.14f), 0.038f);
                    float d = Mathf.Min(Mathf.Min(shaft, rwy), Mathf.Min(headA, headB));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 3.0f, 0.28f, 0.62f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeIconActPassive(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 c = new Vector2(0.50f, 0.50f);
            Vector2 upC = new Vector2(0.50f, 0.14f);
            Vector2 loC = new Vector2(0.50f, 0.86f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // Clean eye outline representing read-only passive mode
                    float dUp = Vector2.Distance(p, upC) - 0.54f;
                    float dLo = Vector2.Distance(p, loC) - 0.54f;
                    float lens = Mathf.Max(dUp, dLo);
                    float eyeOutline = Mathf.Abs(lens) - 0.048f;
                    float pupilRing = Mathf.Abs(Vector2.Distance(p, c) - 0.135f) - 0.042f;
                    float d = Mathf.Min(eyeOutline, pupilRing);
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 2.4f, 0.20f, 0.58f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeReticleAceBox(int size)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float dx = Mathf.Abs(p.x - 0.5f);
                    float dy = Mathf.Abs(p.y - 0.5f);
                    float boxDist = Mathf.Abs(Mathf.Max(dx, dy) - 0.37f) - 0.032f;
                    // Classic Ace Combat subtle inward mid-edge crosshair ticks
                    float tTop = SdSegment(p, new Vector2(0.5f, 0.87f), new Vector2(0.5f, 0.76f)) - 0.026f;
                    float tBot = SdSegment(p, new Vector2(0.5f, 0.13f), new Vector2(0.5f, 0.24f)) - 0.026f;
                    float tLft = SdSegment(p, new Vector2(0.13f, 0.5f), new Vector2(0.24f, 0.5f)) - 0.026f;
                    float tRgt = SdSegment(p, new Vector2(0.87f, 0.5f), new Vector2(0.76f, 0.5f)) - 0.026f;
                    float d = Mathf.Min(boxDist, Mathf.Min(Mathf.Min(tTop, tBot), Mathf.Min(tLft, tRgt)));
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 4.4f, 0.56f, 0.72f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeReticleTriangle(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 top = new Vector2(0.50f, 0.90f);
            Vector2 bl = new Vector2(0.11f, 0.16f);
            Vector2 br = new Vector2(0.89f, 0.16f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float e1 = SdSegment(p, top, bl);
                    float e2 = SdSegment(p, top, br);
                    float e3 = SdSegment(p, bl, br);
                    float d = Mathf.Min(e1, Mathf.Min(e2, e3)) - 0.032f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 4.4f, 0.56f, 0.72f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }

        private static Sprite MakeReticleDiamond(int size)
        {
            var pixels = new Color32[size * size];
            Vector2 t = new Vector2(0.50f, 0.90f);
            Vector2 b = new Vector2(0.50f, 0.10f);
            Vector2 l = new Vector2(0.10f, 0.50f);
            Vector2 r = new Vector2(0.90f, 0.50f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float e1 = SdSegment(p, t, r);
                    float e2 = SdSegment(p, r, b);
                    float e3 = SdSegment(p, b, l);
                    float e4 = SdSegment(p, l, t);
                    float d = Mathf.Min(Mathf.Min(e1, e2), Mathf.Min(e3, e4)) - 0.032f;
                    pixels[y * size + x] = WhiteA(GlowFill(d * size, 4.4f, 0.56f, 0.72f));
                }
            }
            return FinalizeSprite(size, size, pixels, true, TextureWrapMode.Clamp, Vector4.zero);
        }
    }
}
