using System;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    public enum FlareProfile
    {
        Conservative = 0,
        Balanced = 1,
        Aggressive = 2
    }

    public enum LaserPriorityMode
    {
        SelfFirst = 0,
        AlliesFirst = 1,
        Balanced = 2
    }

    public enum AamInterceptMode
    {
        SelfOnly = 0,
        AlliesAndSelf = 1,
        Off = 2,
        // Auto: the assistant picks per threat — self always inside real reach, allies only for
        // heavy weapons or when spare AAMs above the reserve remain (appended: old cfg indices
        // 0/1/2 keep their meaning).
        Auto = 3
    }

    public enum EcmWindowProfile
    {
        Earlier = 0,
        Balanced = 1,
        Later = 2
    }

    public enum JamPodScope
    {
        SelfOnly = 0,
        AlliesAndSelf = 1,
        AllRadars = 2
    }

    public enum AaRingsMode
    {
        SamOnly = 0,
        SamAndAa = 1,
        AllWithHeat = 2
    }

    public enum NotchDisplayMode
    {
        ArrowAndBanner = 0,
        ArrowOnly = 1,
        BannerOnly = 2
    }

    public enum SelfLearnApplyMode
    {
        All = 0,
        SalvoOnly = 1,
        AngleOnly = 2,
        Observe = 3
    }

    public enum MarkerReticleStyle
    {
        Brackets = 0,
        AceBox = 1,
        Triangle = 2,
        Diamond = 3
    }

    public enum HudAccentPreset
    {
        Phosphor = 0,
        Amber = 1,
        IceBlue = 2,
        Crimson = 3,
        Violet = 4
    }

    public enum AudioSoundPack
    {
        Tactical = 0,
        AceCombat = 1,
        Analog = 2
    }

    public enum WsoIntentIcon
    {
        None = 0,
        Standby = 1,
        Firing = 2,
        ClosingRange = 3,
        AlignNose = 4,
        ClimbLoft = 5,
        HoldSalvo = 6,
        DefendEw = 7,
        RtbWinchester = 8,
        MpPassive = 9
    }

    /// <summary>
    /// Centralized SALVO v4.0 design system: branding, 3-hue locked palette,
    /// typography scale, motion timings, font discovery, formatting, and tiny UI builders.
    /// </summary>
    public static class WsoTheme
    {
        // =====================================================================
        // Centralized Branding (single flip point)
        // =====================================================================
        public const string BrandName = "SALVO+";
        public const string HudCallsign = "SALVO+";
        public const string AuthorTag = "by PlusMinus";
        public const string VersionTag = "v1.0.9";

        // =====================================================================
        // 5-Color Semantic Avionics Palette
        // (Original Green / Threat Red / Combat Orange / EW Purple / Tactical Blue)
        // =====================================================================

        // Surfaces (near-opaque smoked cockpit laminate: sky/behind-cockpit never bleeds through MFD)
        public static readonly Color CarbonVoid    = new Color(0.043f, 0.051f, 0.059f, 0.97f); // #0B0D0F (opaque inner wells)
        public static readonly Color ModalSolid    = new Color(0.043f, 0.051f, 0.059f, 0.98f); // #0B0D0F (opaque modal popup backing)
        public static readonly Color CarbonGlass   = new Color(0.055f, 0.067f, 0.078f, 0.97f); // #0E1114 (opaque MFD window glass)
        public static readonly Color HudGlass      = new Color(0.055f, 0.067f, 0.078f, 0.97f); // #0E1114
        public static readonly Color ScrimBackdrop = new Color(0.015f, 0.022f, 0.032f, 0.88f); // full-screen dark MFD scrim
        public static readonly Color GunmetalPanel = new Color(0.075f, 0.090f, 0.102f, 0.97f); // #13171A
        public static readonly Color GunmetalCard  = new Color(0.095f, 0.114f, 0.129f, 0.97f); // #181D21
        public static readonly Color GunmetalElev  = new Color(0.145f, 0.173f, 0.192f, 0.97f); // #252C31

        // Borders (restrained tactical steel hairlines)
        public static readonly Color Hairline   = new Color(0.730f, 0.776f, 0.761f, 0.14f);
        public static readonly Color FrameEdge  = new Color(0.322f, 0.929f, 0.510f, 0.42f); // accent edge
        public static readonly Color FrameMuted = new Color(0.730f, 0.776f, 0.761f, 0.24f);

        // Semantic Accent 1: Nuclear Option Original Green (Armed / ON / Active / Friendly / Laser PD)
        public static readonly Color Phosphor     = new Color(0.322f, 0.929f, 0.510f, 1.00f); // #52ED82
        public static readonly Color PhosphorDim  = new Color(0.165f, 0.600f, 0.325f, 1.00f); // #2A9953
        public static readonly Color PhosphorWash = new Color(0.322f, 0.929f, 0.510f, 0.14f);

        // Semantic Accent 2: Combat Orange (Caution / SAFE / Custom Override / Outbound Salvos / Priority)
        public static readonly Color CombatAmber = new Color(0.980f, 0.580f, 0.140f, 1.00f); // #FA9424
        public static readonly Color AmberBright = new Color(1.000f, 0.706f, 0.278f, 1.00f); // #FFB447
        public static readonly Color AmberWash   = new Color(0.980f, 0.580f, 0.140f, 0.16f);

        // Semantic Accent 3: Threat Red (Incoming Missiles / Break 90 / Nuke / Danger)
        public static readonly Color ThreatCrimson = new Color(0.949f, 0.278f, 0.278f, 1.00f); // #F24747
        public static readonly Color CrimsonBright = new Color(1.000f, 0.420f, 0.420f, 1.00f); // #FF6B6B
        public static readonly Color CrimsonWash   = new Color(0.949f, 0.278f, 0.278f, 0.16f);

        // Semantic Accent 4: EW Purple (Jamming Pods / ECM / Electronic Warfare / SEAD)
        public static readonly Color EwViolet     = new Color(0.690f, 0.420f, 0.980f, 1.00f); // #B06BFA
        public static readonly Color VioletBright = new Color(0.780f, 0.560f, 1.000f, 1.00f); // #C78FFF
        public static readonly Color VioletWash   = new Color(0.690f, 0.420f, 0.980f, 0.16f);

        // Semantic Accent 5: Tactical Blue (Telemetry / Info / Allied / Air-to-Air / Range Specs)
        public static readonly Color TacticalBlue = new Color(0.278f, 0.690f, 1.000f, 1.00f); // #47B0FF
        public static readonly Color BlueBright   = new Color(0.470f, 0.800f, 1.000f, 1.00f); // #78CCFF
        public static readonly Color BlueWash     = new Color(0.278f, 0.690f, 1.000f, 0.16f);

        // High-luminance pure neon world-space markers (cut cleanly through clouds & desert, zero outline)
        public static readonly Color WorldPhosphor = new Color(0.420f, 1.000f, 0.580f, 1.00f); // #6BFF94 — vivid neon green
        public static readonly Color WorldCrimson  = new Color(1.000f, 0.240f, 0.280f, 1.00f); // #FF3D47 — vivid neon threat red
        public static readonly Color WorldAmber    = new Color(1.000f, 0.720f, 0.100f, 1.00f); // #FFB81A — electric neon orange
        public static readonly Color WorldViolet   = new Color(0.880f, 0.540f, 1.000f, 1.00f); // #E08AFF — bright neon EW violet
        public static readonly Color WorldBlue     = new Color(0.320f, 0.900f, 1.000f, 1.00f); // #52E6FF — crisp neon cyan-blue

        // Typography Colors (>=4.6:1 contrast on dark surfaces)
        public static readonly Color TextPrimary = new Color(0.918f, 0.957f, 0.945f, 1.00f); // #EAF4F1
        public static readonly Color TextSub     = new Color(0.663f, 0.753f, 0.729f, 1.00f); // #A9C0BA
        public static readonly Color TextMuted   = new Color(0.490f, 0.588f, 0.565f, 1.00f); // #7D9690

        // =====================================================================
        // Typography Scale (hard floor: 12pt)
        // =====================================================================
        public const float FontCalloutHero = 24f;
        public const float FontTitleXL     = 22f;
        public const float FontTitleMD     = 15f;
        public const float FontBody        = 14f;
        public const float FontHudValue    = 14f;
        public const float FontMicro       = 12f;

        // =====================================================================
        // Motion Durations (seconds, unscaled)
        // =====================================================================
        public const float DurMfdBoot     = 0.34f;
        public const float DurMfdClose    = 0.18f;
        public const float DurMicroSnap   = 0.22f;
        public const float DurPress       = 0.10f;
        public const float DurCalloutIn   = 0.34f;
        public const float DurCalloutHold = 2.40f;
        public const float DurCalloutOut  = 0.45f;
        public const float DurLockSnap    = 0.36f;
        public const float DurWheelOpen   = 0.24f;

        private static TMP_FontAsset _cachedFont;
        private static bool _cachedHasBothScripts;
        private static float _nextFontScan;

        // =====================================================================
        // Font Discovery
        // =====================================================================
        public static TMP_FontAsset FindNativeFont()
        {
            if (_cachedFont != null && _cachedHasBothScripts)
                return _cachedFont;
            // Not both scripts yet: retry the (expensive) scan at most every 5 s instead of on
            // every CreateText call, while still picking up a better font if one loads later.
            if (_cachedFont != null && Time.unscaledTime < _nextFontScan)
                return _cachedFont;
            _nextFontScan = Time.unscaledTime + 5f;

            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                TMP_FontAsset bestBoth = null;
                int bestBothScore = -1;
                TMP_FontAsset bestAny = null;
                int bestAnyScore = -1;

                for (int i = 0; i < fonts.Length; i++)
                {
                    var f = fonts[i];
                    if (f == null) continue;

                    int score = ScoreFontName(f.name);
                    if (score > bestAnyScore)
                    {
                        bestAnyScore = score;
                        bestAny = f;
                    }

                    if (SupportsLatinAndCyrillic(f) && score > bestBothScore)
                    {
                        bestBothScore = score;
                        bestBoth = f;
                    }
                }

                if (bestBoth != null)
                {
                    _cachedFont = bestBoth;
                    _cachedHasBothScripts = true;
                    return _cachedFont;
                }

                if (bestAny != null)
                {
                    _cachedFont = bestAny;
                    return _cachedFont;
                }
            }
            catch
            {
                // Degrade silently to TMP default font.
            }

            return _cachedFont;
        }

        private static int ScoreFontName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            if (name.IndexOf("Liberation", StringComparison.OrdinalIgnoreCase) >= 0) return 50;
            if (name.IndexOf("Inter", StringComparison.OrdinalIgnoreCase) >= 0) return 45;
            if (name.IndexOf("Roboto", StringComparison.OrdinalIgnoreCase) >= 0) return 40;
            if (name.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0) return 35;
            if (name.IndexOf("Brass Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Brass", StringComparison.OrdinalIgnoreCase) >= 0) return 30;
            return 10;
        }

        private static bool SupportsLatinAndCyrillic(TMP_FontAsset font)
        {
            try
            {
                return font.HasCharacter('A') && font.HasCharacter('Z') &&
                       font.HasCharacter('\u0410') && font.HasCharacter('\u042F');
            }
            catch
            {
                return false;
            }
        }

        // =====================================================================
        // Pure Formatting & Tier Helpers
        // =====================================================================
        public static string FmtKm(float km)
        {
            if (float.IsNaN(km) || float.IsInfinity(km)) return "0.0";
            float v = km < 0f ? 0f : km;
            return v >= 100f
                ? v.ToString("0", CultureInfo.InvariantCulture)
                : v.ToString("0.0", CultureInfo.InvariantCulture);
        }

        public static string PowerTierLabel(float pK, bool ru)
        {
            if (pK < 1.0f) return ru ? "ЛЕГК" : "LIGHT";
            if (pK < 2.2f) return ru ? "СРЕД" : "MED";
            if (pK < 3.5f) return ru ? "ВЫСОК" : "HIGH";
            return ru ? "СМЕРТ" : "LETHAL";
        }

        public static string ThreatTierLabel(int aaBucket, bool ru)
        {
            if (aaBucket <= 0) return ru ? "НИЗК" : "LOW";
            if (aaBucket == 1) return ru ? "СРЕД" : "MED";
            return ru ? "ВЫСОК" : "HEAVY";
        }

        public static string SanitizeAscii(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\u2014': // em-dash
                    case '\u2013': // en-dash
                    case '\u2212': // minus sign
                        sb.Append('-');
                        break;
                    case '\u2026': // ellipsis
                        sb.Append("...");
                        break;
                    case '\u2018': // left single quote
                    case '\u2019': // right single quote
                        sb.Append('\'');
                        break;
                    case '\u201C': // left double quote
                    case '\u201D': // right double quote
                        sb.Append('"');
                        break;
                    case '\u2715': // multiplication X
                    case '\u00D7': // multiply
                        sb.Append('X');
                        break;
                    case '\u2192': // right arrow
                        sb.Append('>');
                        break;
                    case '\u2190': // left arrow
                        sb.Append('<');
                        break;
                    case '\u25CF': // black circle
                        sb.Append('O');
                        break;
                    case '\u25CB': // white circle
                        sb.Append('o');
                        break;
                    case '\u2605': // star
                        sb.Append('*');
                        break;
                    case '\u25C6': // diamond
                        sb.Append("<>");
                        break;
                    case '\u25A0': // square
                        sb.Append('#');
                        break;
                    case '\u25B2': // triangle up
                        sb.Append('^');
                        break;
                    case '\u25BC': // triangle down
                        sb.Append('v');
                        break;
                    case '\u26A1': // lightning
                        sb.Append('!');
                        break;
                    case '\u00A0': // nbsp
                        sb.Append(' ');
                        break;
                    case '\uD83D': // surrogate lead (e.g., speaker emoji)
                        if (i + 1 < s.Length && s[i + 1] == '\uDD0A')
                        {
                            sb.Append("SFX");
                            i++;
                        }
                        else
                        {
                            // Not the speaker emoji: keep the lead surrogate so the pair stays intact.
                            sb.Append(c);
                        }
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        // =====================================================================
        // Easing Curves
        // =====================================================================
        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static float EaseOutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv;
        }

        public static float EaseInQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t;
        }

        public static float EaseOutBack(float t, float c1 = 1.3f)
        {
            t = Mathf.Clamp01(t);
            float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        // =====================================================================
        // Shared Compact UI Helpers
        // =====================================================================
        public static Image CreateImage(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            bool raycast = false,
            Image.Type imageType = Image.Type.Simple)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = imageType;
            img.raycastTarget = raycast;
            return img;
        }

        public static TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            string text,
            float size,
            Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
            TMP_FontAsset font = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset useFont = font != null ? font : FindNativeFont();
            if (useFont != null) tmp.font = useFont;
            tmp.text = text ?? string.Empty;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.overflowMode = TextOverflowModes.Truncate;
            return tmp;
        }

        public static Shadow AttachShadow(GameObject go, Color color, Vector2 distance)
        {
            if (go == null) return null;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = color;
            sh.effectDistance = distance;
            sh.useGraphicAlpha = true;
            return sh;
        }

        public static Shadow AttachShadow(GameObject go, float alpha = 0.55f)
        {
            return AttachShadow(go, new Color(0f, 0f, 0f, alpha), new Vector2(0f, -2f));
        }

        public static void SetRect(RectTransform rt, float x, float yFromTop, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
            rt.sizeDelta = new Vector2(w, h);
        }

        // =====================================================================
        // Active HUD Accent Preset (reuses the locked 5-token palette only)
        // =====================================================================
        public static HudAccentPreset CurrentAccent = HudAccentPreset.Phosphor;

        // When true, swaps military jargon (SEAD, ECM, WINCHESTER, etc.) for plain words in EN/RU.
        public static bool PlainLabels;

        // When true, docks combat HUD strip near upper eye-line beneath game compass instead of bottom edge.
        public static bool HudAtTop = true;

        public static Color GetAccentPrimary(HudAccentPreset preset)
        {
            switch (preset)
            {
                case HudAccentPreset.Amber:   return CombatAmber;
                case HudAccentPreset.IceBlue: return TacticalBlue;
                case HudAccentPreset.Crimson: return ThreatCrimson;
                case HudAccentPreset.Violet:  return EwViolet;
                default:                      return Phosphor;
            }
        }

        public static Color GetAccentBright(HudAccentPreset preset)
        {
            switch (preset)
            {
                case HudAccentPreset.Amber:   return AmberBright;
                case HudAccentPreset.IceBlue: return BlueBright;
                case HudAccentPreset.Crimson: return CrimsonBright;
                case HudAccentPreset.Violet:  return VioletBright;
                default:                      return Phosphor;
            }
        }

        public static Color GetAccentWash(HudAccentPreset preset)
        {
            switch (preset)
            {
                case HudAccentPreset.Amber:   return AmberWash;
                case HudAccentPreset.IceBlue: return BlueWash;
                case HudAccentPreset.Crimson: return CrimsonWash;
                case HudAccentPreset.Violet:  return VioletWash;
                default:                      return PhosphorWash;
            }
        }

        public static Color GetAccentBorder(HudAccentPreset preset)
        {
            Color c = GetAccentPrimary(preset);
            return new Color(c.r, c.g, c.b, 0.50f);
        }

        public static Color GetAccentWorld(HudAccentPreset preset)
        {
            switch (preset)
            {
                case HudAccentPreset.Amber:   return WorldAmber;
                case HudAccentPreset.IceBlue: return WorldBlue;
                case HudAccentPreset.Crimson: return WorldCrimson;
                case HudAccentPreset.Violet:  return WorldViolet;
                default:                      return WorldPhosphor;
            }
        }

        public static Color GetIntentColor(WsoIntentIcon icon, HudAccentPreset accent)
        {
            switch (icon)
            {
                case WsoIntentIcon.Firing:        return GetAccentWorld(accent);
                case WsoIntentIcon.ClosingRange:  return WorldBlue;
                case WsoIntentIcon.AlignNose:
                case WsoIntentIcon.ClimbLoft:
                case WsoIntentIcon.HoldSalvo:     return WorldAmber;
                case WsoIntentIcon.DefendEw:      return WorldViolet;
                case WsoIntentIcon.RtbWinchester: return WorldCrimson;
                default:                          return TextSub;
            }
        }
    }
}
