using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    public sealed partial class WsoCombatHud
    {
        private const int FeedPoolSize = 4;
        private const float FeedLifetime = 7.5f;
        private const float FeedFadeOut = 1.5f;
        private const float FeedRowH = 22f;
        private const float FeedRowGap = 2f;
        private const float StreakBaseDuration = 12.0f;
        private const float StreakDropDuration = 8.0f;
        private const float StreakPopDuration = 0.32f;
        private const float StreakBarW = 126f;
        private const int FeedMaxNameChars = 22;

        private static readonly int[] RankThresholds = { 10, 35, 70, 120, 190, 280, 400 };
        private static readonly string[] RankLetters = { "D", "C", "B", "A", "S", "SS", "SSS" };
        private static readonly string[] RankTitlesEn = { "CONTACT", "CLEAN", "BRUTAL", "ACE", "STRIKE", "REAPER", "OVERLORD" };
        private static readonly string[] RankTitlesRu =
        {
            "\u041A\u041E\u041D\u0422\u0410\u041A\u0422",
            "\u0427\u0418\u0421\u0422\u041E",
            "\u0416\u0401\u0421\u0422\u041A\u041E",
            "\u0410\u0421",
            "\u0428\u0422\u0423\u0420\u041C",
            "\u0416\u041D\u0415\u0426",
            "\u0414\u041E\u041C\u0418\u041D\u0410\u0422\u041E\u0420"
        };

        public bool ShowCombatStreak { get; set; } = true;
        public bool ShowKillFeed { get; set; } = true;

        // Combat Streak (Variant A - sleek borderless top-right under CAPACITOR)
        private GameObject _streakRoot;
        private RectTransform _streakLetterRt;
        private TMP_Text _streakLetter;
        private TMP_Text _streakSub;
        private RectTransform _streakBarFillRt;
        private Image _streakBarFill;
        private int _streakPts;
        private int _streakCount;
        private int _streakTier = -1; // -1 = hidden, 0..6 = D..SSS
        private float _streakTimer;
        private float _streakMaxDur = StreakBaseDuration;
        private float _streakPopTimer;
        private int _streakLastTier = -2;
        private int _streakLastCount = -1;
        private bool _streakLastRu;

        // WoT-style Kill-Feed (Variant 2 - borderless right of minimap)
        private GameObject _feedRoot;
        private struct FeedEntry
        {
            public bool Active;
            public float Age;
            public TargetCategory Cat;
            public string WeaponCode;
            public string TargetName;
            public int Points;
            public bool IsGun;
        }
        private struct FeedRowViews
        {
            public GameObject Root;
            public RectTransform Rt;
            public CanvasGroup Group;
            public Image PlayerIcon;
            public TMP_Text WeaponText;
            public Image TargetIcon;
            public TMP_Text TargetText;
            public TMP_Text PointsText;
        }
        private readonly FeedEntry[] _feedEntries = new FeedEntry[FeedPoolSize];
        private readonly FeedRowViews[] _feedRows = new FeedRowViews[FeedPoolSize];
        private int _feedCount;

        private void BuildStreakAndKillFeed(Transform canvasRoot)
        {
            // 1. Combat Streak (docked top-right under CAPACITOR, borderless, zero box)
            _streakRoot = new GameObject("SALVO_CombatStreak", typeof(RectTransform));
            _streakRoot.transform.SetParent(canvasRoot, false);
            var sRt = _streakRoot.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(1f, 1f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.pivot = new Vector2(1f, 1f);
            sRt.anchoredPosition = new Vector2(-18f, -156f);
            sRt.sizeDelta = new Vector2(140f, 68f);

            _streakLetter = TrackText(WsoTheme.CreateText(_streakRoot.transform, "Rank", "", 30f, WsoTheme.WorldPhosphor, TextAlignmentOptions.MidlineRight, _font));
            _streakLetter.fontStyle = FontStyles.Bold;
            _streakLetter.textWrappingMode = TextWrappingModes.NoWrap;
            _streakLetterRt = _streakLetter.rectTransform;
            _streakLetterRt.anchorMin = new Vector2(1f, 1f);
            _streakLetterRt.anchorMax = new Vector2(1f, 1f);
            _streakLetterRt.pivot = new Vector2(1f, 1f);
            _streakLetterRt.anchoredPosition = new Vector2(0f, 0f);
            _streakLetterRt.sizeDelta = new Vector2(140f, 36f);

            _streakSub = TrackText(WsoTheme.CreateText(_streakRoot.transform, "Sub", "", 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineRight, _font));
            _streakSub.fontStyle = FontStyles.Bold;
            _streakSub.textWrappingMode = TextWrappingModes.NoWrap;
            var subRt = _streakSub.rectTransform;
            subRt.anchorMin = new Vector2(1f, 1f);
            subRt.anchorMax = new Vector2(1f, 1f);
            subRt.pivot = new Vector2(1f, 1f);
            subRt.anchoredPosition = new Vector2(0f, -35f);
            subRt.sizeDelta = new Vector2(140f, 16f);

            var barBg = WsoTheme.CreateImage(_streakRoot.transform, "BarBg", WsoProceduralSprites.Solid, new Color(1f, 1f, 1f, 0.18f));
            barBg.raycastTarget = false;
            var bgRt = barBg.rectTransform;
            bgRt.anchorMin = new Vector2(1f, 1f);
            bgRt.anchorMax = new Vector2(1f, 1f);
            bgRt.pivot = new Vector2(1f, 1f);
            bgRt.anchoredPosition = new Vector2(0f, -55f);
            bgRt.sizeDelta = new Vector2(StreakBarW, 3f);

            _streakBarFill = WsoTheme.CreateImage(barBg.transform, "BarFill", WsoProceduralSprites.Solid, WsoTheme.WorldPhosphor);
            _streakBarFill.raycastTarget = false;
            _streakBarFillRt = _streakBarFill.rectTransform;
            _streakBarFillRt.anchorMin = new Vector2(1f, 0f);
            _streakBarFillRt.anchorMax = new Vector2(1f, 1f);
            _streakBarFillRt.pivot = new Vector2(1f, 0.5f);
            _streakBarFillRt.anchoredPosition = Vector2.zero;
            _streakBarFillRt.sizeDelta = new Vector2(StreakBarW, 0f);

            _streakRoot.SetActive(false);

            // 2. WoT-Style Kill-Feed (bottom-left right of angled minimap edge, borderless)
            _feedRoot = new GameObject("SALVO_KillFeed", typeof(RectTransform));
            _feedRoot.transform.SetParent(canvasRoot, false);
            var fRt = _feedRoot.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(0f, 0f);
            fRt.pivot = new Vector2(0f, 0f);
            fRt.anchoredPosition = new Vector2(336f, 26f);
            fRt.sizeDelta = new Vector2(380f, FeedPoolSize * (FeedRowH + FeedRowGap));

            for (int i = 0; i < FeedPoolSize; i++)
            {
                var rowGo = new GameObject("FeedRow_" + i, typeof(RectTransform), typeof(CanvasGroup));
                rowGo.transform.SetParent(_feedRoot.transform, false);
                var rRt = rowGo.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0f, 0f);
                rRt.anchorMax = new Vector2(0f, 0f);
                rRt.pivot = new Vector2(0f, 0f);
                rRt.anchoredPosition = new Vector2(0f, i * (FeedRowH + FeedRowGap));
                rRt.sizeDelta = new Vector2(380f, FeedRowH);

                var cg = rowGo.GetComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;

                var pIcon = WsoTheme.CreateImage(rowGo.transform, "PIcon", WsoProceduralSprites.CatAircraft, WsoTheme.WorldPhosphor);
                pIcon.preserveAspect = true;
                pIcon.raycastTarget = false;
                var piRt = pIcon.rectTransform;
                piRt.anchorMin = new Vector2(0f, 0.5f);
                piRt.anchorMax = new Vector2(0f, 0.5f);
                piRt.pivot = new Vector2(0f, 0.5f);
                piRt.anchoredPosition = new Vector2(0f, 0f);
                piRt.sizeDelta = new Vector2(16f, 16f);

                var wTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Wpn", "", 11.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, _font));
                wTxt.fontStyle = FontStyles.Bold;
                wTxt.textWrappingMode = TextWrappingModes.NoWrap;
                var wRt = wTxt.rectTransform;
                wRt.anchorMin = new Vector2(0f, 0.5f);
                wRt.anchorMax = new Vector2(0f, 0.5f);
                wRt.pivot = new Vector2(0f, 0.5f);
                wRt.anchoredPosition = new Vector2(21f, 0f);
                wRt.sizeDelta = new Vector2(88f, FeedRowH);

                var tIcon = WsoTheme.CreateImage(rowGo.transform, "TIcon", WsoProceduralSprites.CatArmor, WsoTheme.WorldCrimson);
                tIcon.preserveAspect = true;
                tIcon.raycastTarget = false;
                var tiRt = tIcon.rectTransform;
                tiRt.anchorMin = new Vector2(0f, 0.5f);
                tiRt.anchorMax = new Vector2(0f, 0.5f);
                tiRt.pivot = new Vector2(0f, 0.5f);
                tiRt.anchoredPosition = new Vector2(111f, 0f);
                tiRt.sizeDelta = new Vector2(16f, 16f);

                var tTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Tgt", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
                tTxt.fontStyle = FontStyles.Bold;
                tTxt.textWrappingMode = TextWrappingModes.NoWrap;
                var tRt = tTxt.rectTransform;
                tRt.anchorMin = new Vector2(0f, 0.5f);
                tRt.anchorMax = new Vector2(0f, 0.5f);
                tRt.pivot = new Vector2(0f, 0.5f);
                tRt.anchoredPosition = new Vector2(132f, 0f);
                tRt.sizeDelta = new Vector2(194f, FeedRowH);

                var ptsTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Pts", "", 11f, WsoTheme.WorldPhosphor, TextAlignmentOptions.MidlineRight, _font));
                ptsTxt.fontStyle = FontStyles.Bold;
                ptsTxt.textWrappingMode = TextWrappingModes.NoWrap;
                var ptsRt = ptsTxt.rectTransform;
                ptsRt.anchorMin = new Vector2(0f, 0.5f);
                ptsRt.anchorMax = new Vector2(0f, 0.5f);
                ptsRt.pivot = new Vector2(0f, 0.5f);
                ptsRt.anchoredPosition = new Vector2(328f, 0f);
                ptsRt.sizeDelta = new Vector2(44f, FeedRowH);

                rowGo.SetActive(false);
                _feedRows[i] = new FeedRowViews
                {
                    Root = rowGo,
                    Rt = rRt,
                    Group = cg,
                    PlayerIcon = pIcon,
                    WeaponText = wTxt,
                    TargetIcon = tIcon,
                    TargetText = tTxt,
                    PointsText = ptsTxt
                };
            }

            _feedRoot.SetActive(false);
        }

        public void NotifyKill(TargetCategory cat, string weaponCode, string targetName, bool isGun)
        {
            int pts = ComputeKillPoints(cat, isGun);
            string wpn = FormatShortWeapon(weaponCode, isGun);
            string name = TruncateFeedName(!string.IsNullOrEmpty(targetName) ? targetName : cat.ToString(), FeedMaxNameChars);

            // Advance Combat Streak
            int prevTier = _streakTier;
            _streakCount++;
            _streakPts += pts;
            _streakTier = TierFromPoints(_streakPts);
            if (_streakTier < 0) _streakTier = 0;
            _streakTimer = StreakBaseDuration;
            _streakMaxDur = StreakBaseDuration;
            if (_streakTier > prevTier)
                _streakPopTimer = StreakPopDuration;

            // Push newest kill-feed entry to index 0 (bottom-most slot), shifting older entries up
            for (int i = FeedPoolSize - 1; i > 0; i--)
                _feedEntries[i] = _feedEntries[i - 1];

            _feedEntries[0] = new FeedEntry
            {
                Active = true,
                Age = 0f,
                Cat = cat,
                WeaponCode = wpn,
                TargetName = name,
                Points = pts,
                IsGun = isGun
            };
            if (_feedCount < FeedPoolSize) _feedCount++;
            RefreshFeedRows();
        }

        public void ResetSortieOverlays()
        {
            _streakPts = 0;
            _streakCount = 0;
            _streakTier = -1;
            _streakTimer = 0f;
            _streakMaxDur = StreakBaseDuration;
            _streakPopTimer = 0f;
            _streakLastTier = -2;
            _streakLastCount = -1;

            _feedCount = 0;
            for (int i = 0; i < FeedPoolSize; i++)
            {
                _feedEntries[i] = default;
                if (_feedRows[i].Root != null && _feedRows[i].Root.activeSelf)
                    _feedRows[i].Root.SetActive(false);
            }

            if (_streakRoot != null && _streakRoot.activeSelf) _streakRoot.SetActive(false);
            if (_feedRoot != null && _feedRoot.activeSelf) _feedRoot.SetActive(false);
        }

        private void UpdateStreakAndKillFeed(bool allow, bool ru)
        {
            float dt = Time.unscaledDeltaTime;

            // Tick Combat Streak decay even while paused/mapOpen? Use dt only when timer active.
            if (_streakTier >= 0)
            {
                _streakTimer -= dt;
                if (_streakTimer <= 0f)
                {
                    _streakTier--;
                    if (_streakTier < 0)
                    {
                        _streakPts = 0;
                        _streakCount = 0;
                        _streakTimer = 0f;
                    }
                    else
                    {
                        _streakPts = RankThresholds[_streakTier];
                        _streakTimer = StreakDropDuration;
                        _streakMaxDur = StreakDropDuration;
                    }
                }
            }

            if (_streakRoot != null)
            {
                bool showStreak = allow && ShowCombatStreak && _streakTier >= 0;
                if (_streakRoot.activeSelf != showStreak)
                    _streakRoot.SetActive(showStreak);

                if (showStreak)
                {
                    if (_streakLastTier != _streakTier || _streakLastCount != _streakCount || _streakLastRu != ru)
                    {
                        _streakLastTier = _streakTier;
                        _streakLastCount = _streakCount;
                        _streakLastRu = ru;

                        Color tc = RankColor(_streakTier);
                        _streakLetter.text = RankLetters[_streakTier];
                        _streakLetter.color = tc;
                        string title = ru ? RankTitlesRu[_streakTier] : RankTitlesEn[_streakTier];
                        _streakSub.text = $"{title} \u00B7 x{_streakCount}";
                        _streakSub.color = new Color(tc.r, tc.g, tc.b, 0.92f);
                        _streakBarFill.color = tc;
                    }

                    float frac = Mathf.Clamp01(_streakMaxDur > 0.01f ? _streakTimer / _streakMaxDur : 0f);
                    _streakBarFillRt.sizeDelta = new Vector2(StreakBarW * frac, 0f);

                    if (_streakPopTimer > 0f)
                    {
                        _streakPopTimer = Mathf.Max(0f, _streakPopTimer - dt);
                        float t = _streakPopTimer / StreakPopDuration;
                        float s = 1f + 0.22f * t * t;
                        _streakLetterRt.localScale = new Vector3(s, s, 1f);
                    }
                    else if (_streakLetterRt.localScale.x != 1f)
                    {
                        _streakLetterRt.localScale = Vector3.one;
                    }
                }
            }

            // Tick Kill-Feed lifetimes
            bool anyActive = false;
            for (int i = 0; i < FeedPoolSize; i++)
            {
                if (!_feedEntries[i].Active) continue;
                _feedEntries[i].Age += dt;
                if (_feedEntries[i].Age >= FeedLifetime)
                {
                    _feedEntries[i].Active = false;
                    if (_feedRows[i].Root != null && _feedRows[i].Root.activeSelf)
                        _feedRows[i].Root.SetActive(false);
                }
                else
                {
                    anyActive = true;
                }
            }

            if (_feedRoot != null)
            {
                bool showFeed = allow && ShowKillFeed && anyActive;
                if (_feedRoot.activeSelf != showFeed)
                    _feedRoot.SetActive(showFeed);

                if (showFeed)
                {
                    for (int i = 0; i < FeedPoolSize; i++)
                    {
                        if (!_feedEntries[i].Active || _feedRows[i].Group == null) continue;
                        float rem = FeedLifetime - _feedEntries[i].Age;
                        float alpha = rem < FeedFadeOut ? Mathf.Clamp01(rem / FeedFadeOut) : 1f;
                        _feedRows[i].Group.alpha = alpha;
                    }
                }
            }
        }

        private void RefreshFeedRows()
        {
            for (int i = 0; i < FeedPoolSize; i++)
            {
                var view = _feedRows[i];
                if (view.Root == null) continue;
                var e = _feedEntries[i];
                if (!e.Active)
                {
                    if (view.Root.activeSelf) view.Root.SetActive(false);
                    continue;
                }

                if (!view.Root.activeSelf) view.Root.SetActive(true);
                view.WeaponText.text = $"{e.WeaponCode} ->";
                view.WeaponText.color = e.IsGun ? WsoTheme.WorldAmber : WsoTheme.TextSub;
                view.TargetIcon.sprite = WsoProceduralSprites.GetCategorySprite(e.Cat);
                view.TargetIcon.color = KillTargetColor(e.Cat);
                view.TargetText.text = e.TargetName;
                view.PointsText.text = $"+{e.Points}";
                view.PointsText.color = e.IsGun ? WsoTheme.WorldAmber : WsoTheme.WorldPhosphor;
                view.Group.alpha = 1f;
            }
        }

        private static int ComputeKillPoints(TargetCategory cat, bool isGun)
        {
            int basePts;
            switch (cat)
            {
                case TargetCategory.Ship:              basePts = 65; break;
                case TargetCategory.Aircraft:          basePts = 40; break;
                case TargetCategory.SamRadarAA:        basePts = 25; break;
                case TargetCategory.HeavyArmor:
                case TargetCategory.LightArtillery:    basePts = 18; break;
                default:                               basePts = 10; break;
            }
            return isGun ? Mathf.RoundToInt(basePts * 1.5f) : basePts;
        }

        private static int TierFromPoints(int pts)
        {
            for (int i = RankThresholds.Length - 1; i >= 0; i--)
                if (pts >= RankThresholds[i]) return i;
            return -1;
        }

        private static Color RankColor(int tier)
        {
            if (tier <= 1) return WsoTheme.WorldPhosphor;
            if (tier == 2) return WsoTheme.WorldBlue;
            if (tier <= 4) return WsoTheme.WorldAmber;
            return WsoTheme.WorldCrimson;
        }

        private static Color KillTargetColor(TargetCategory cat)
        {
            switch (cat)
            {
                case TargetCategory.Aircraft:
                case TargetCategory.SamRadarAA:
                    return WsoTheme.WorldCrimson;
                case TargetCategory.Ship:
                    return WsoTheme.WorldBlue;
                case TargetCategory.HeavyArmor:
                case TargetCategory.LightArtillery:
                    return WsoTheme.WorldAmber;
                default:
                    return WsoTheme.TextSub;
            }
        }

        private static string FormatShortWeapon(string code, bool isGun)
        {
            if (isGun) return "GUN";
            if (string.IsNullOrEmpty(code)) return "MSL";
            string s = WsoTheme.SanitizeAscii(code.Trim());
            if (s.Length > 8) s = s.Substring(0, 8);
            return s;
        }

        private static string TruncateFeedName(string name, int maxChars)
        {
            if (string.IsNullOrEmpty(name)) return "TARGET";
            string s = name.Trim();
            if (s.Length <= maxChars) return s;
            return s.Substring(0, maxChars - 3) + "...";
        }
    }
}
