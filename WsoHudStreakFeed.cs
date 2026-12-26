using System;
using System.Collections.Generic;
using System.Reflection;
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
        private const float FeedItemGap = 6f;
        private const float FeedIconSize = 16f;
        private const float FeedWpnW = 46f;
        private const float FeedWpnH = 18f;
        private const float StreakBaseDuration = 12.0f;
        private const float StreakDropDuration = 8.0f;
        private const float StreakPopDuration = 0.32f;
        private const float StreakBarW = 126f;
        private const int FeedMaxAttackerChars = 14;
        private const int FeedMaxTargetChars = 20;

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
        public bool HideVanillaKillFeed { get; set; }

        private static readonly FieldInfo FieldVanillaKfText =
            typeof(MessageUI).GetField("killFeedText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo FieldVanillaKf =
            typeof(MessageUI).GetField("killFeed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly MethodInfo MethodVanillaFeedClear =
            typeof(MessageFeed).GetMethod("Clear", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private bool _vanillaKfHiddenApplied;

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

        // Kill-Feed (borderless, shifted right of minimap, native icons + transparent weapon silhouettes)
        private GameObject _feedRoot;
        private Dictionary<string, Sprite> _weaponSilhouettes;
        private Sprite _gunSilhouette;
        private Sprite _laserSilhouette;

        private static readonly Color NeonGold = new Color(1.000f, 0.850f, 0.180f, 1.00f);

        private struct FeedEntry
        {
            public bool Active;
            public float Age;
            public TargetCategory Cat;
            public string AttackerName;
            public Sprite AttackerIcon;
            public string WeaponCode;
            public Sprite WeaponIcon;
            public string TargetName;
            public Sprite TargetIcon;
            public int Points;
            public bool IsGun;
            public bool IsSelf;
            public WsoPilotStats.KillFeedStyle Style;
        }

        private struct FeedRowViews
        {
            public GameObject Root;
            public RectTransform Rt;
            public CanvasGroup Group;
            public Image AttackerIcon;
            public TMP_Text AttackerText;
            public Image WeaponIcon;
            public TMP_Text WeaponFallbackText;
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

            // 2. Kill-Feed (shifted cleanly right of angled minimap border, compact, vertically centered)
            _feedRoot = new GameObject("SALVO_KillFeed", typeof(RectTransform));
            _feedRoot.transform.SetParent(canvasRoot, false);
            var fRt = _feedRoot.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(0f, 0f);
            fRt.pivot = new Vector2(0f, 0f);
            fRt.anchoredPosition = new Vector2(376f, 26f);
            fRt.sizeDelta = new Vector2(490f, FeedPoolSize * (FeedRowH + FeedRowGap));

            for (int i = 0; i < FeedPoolSize; i++)
            {
                var rowGo = new GameObject("FeedRow_" + i, typeof(RectTransform), typeof(CanvasGroup));
                rowGo.transform.SetParent(_feedRoot.transform, false);
                var rRt = rowGo.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0f, 0f);
                rRt.anchorMax = new Vector2(0f, 0f);
                rRt.pivot = new Vector2(0f, 0f);
                rRt.anchoredPosition = new Vector2(0f, i * (FeedRowH + FeedRowGap));
                rRt.sizeDelta = new Vector2(490f, FeedRowH);

                var cg = rowGo.GetComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;

                var aIcon = WsoTheme.CreateImage(rowGo.transform, "AIcon", WsoProceduralSprites.CatAircraft, WsoTheme.WorldPhosphor);
                aIcon.preserveAspect = true;
                aIcon.raycastTarget = false;
                CenterLeft(aIcon.rectTransform, FeedIconSize, FeedIconSize);

                var aTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Atk", "", 10.5f, WsoTheme.WorldPhosphor, TextAlignmentOptions.MidlineLeft, _font));
                aTxt.fontStyle = FontStyles.Bold;
                aTxt.textWrappingMode = TextWrappingModes.NoWrap;
                aTxt.overflowMode = TextOverflowModes.Overflow;
                CenterLeft(aTxt.rectTransform, 110f, FeedRowH);

                var wIcon = WsoTheme.CreateImage(rowGo.transform, "WIcon", null, Color.white);
                wIcon.preserveAspect = true;
                wIcon.raycastTarget = false;
                var wiRt = wIcon.rectTransform;
                wiRt.anchorMin = new Vector2(0f, 0.5f);
                wiRt.anchorMax = new Vector2(0f, 0.5f);
                wiRt.pivot = new Vector2(0.5f, 0.5f);
                wiRt.anchoredPosition = Vector2.zero;
                wiRt.sizeDelta = new Vector2(FeedWpnW, FeedWpnH);
                // Nuclear Option's weapon icons face left; mirror horizontally so they fly Attacker -> Victim.
                wiRt.localScale = new Vector3(-1f, 1f, 1f);

                var wFallback = TrackText(WsoTheme.CreateText(rowGo.transform, "WpnTxt", "", 9.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, _font));
                wFallback.fontStyle = FontStyles.Bold;
                wFallback.textWrappingMode = TextWrappingModes.NoWrap;
                wFallback.overflowMode = TextOverflowModes.Overflow;
                CenterLeft(wFallback.rectTransform, 54f, FeedRowH);
                wFallback.gameObject.SetActive(false);

                var tIcon = WsoTheme.CreateImage(rowGo.transform, "TIcon", WsoProceduralSprites.CatArmor, WsoTheme.WorldCrimson);
                tIcon.preserveAspect = true;
                tIcon.raycastTarget = false;
                CenterLeft(tIcon.rectTransform, FeedIconSize, FeedIconSize);

                var tTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Tgt", "", 10.5f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
                tTxt.fontStyle = FontStyles.Bold;
                tTxt.textWrappingMode = TextWrappingModes.NoWrap;
                tTxt.overflowMode = TextOverflowModes.Overflow;
                CenterLeft(tTxt.rectTransform, 150f, FeedRowH);

                var ptsTxt = TrackText(WsoTheme.CreateText(rowGo.transform, "Pts", "", 10f, WsoTheme.WorldPhosphor, TextAlignmentOptions.MidlineRight, _font));
                ptsTxt.fontStyle = FontStyles.Bold;
                ptsTxt.textWrappingMode = TextWrappingModes.NoWrap;
                ptsTxt.overflowMode = TextOverflowModes.Overflow;
                CenterLeft(ptsTxt.rectTransform, 32f, FeedRowH);

                rowGo.SetActive(false);
                _feedRows[i] = new FeedRowViews
                {
                    Root = rowGo,
                    Rt = rRt,
                    Group = cg,
                    AttackerIcon = aIcon,
                    AttackerText = aTxt,
                    WeaponIcon = wIcon,
                    WeaponFallbackText = wFallback,
                    TargetIcon = tIcon,
                    TargetText = tTxt,
                    PointsText = ptsTxt
                };
            }

            _feedRoot.SetActive(false);
        }

        private static void CenterLeft(RectTransform rt, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
        }

        public void NotifyKill(WsoPilotStats.KillFeedEvent ev, WsoDoctrineStore store)
        {
            int pts = ComputeKillPoints(ev.Category, ev.IsGun);
            string wpn = FormatShortWeapon(ev.WeaponCode, ev.IsGun);
            string atkName = TruncateFeedName(!string.IsNullOrEmpty(ev.AttackerName) ? ev.AttackerName : "SALVO+", FeedMaxAttackerChars);
            string tgtName = TruncateFeedName(!string.IsNullOrEmpty(ev.TargetName) ? ev.TargetName : ev.Category.ToString(), FeedMaxTargetChars);

            Sprite atkIcon = ev.AttackerIcon != null
                ? ev.AttackerIcon
                : (store != null ? store.GetCategorySprite(TargetCategory.Aircraft) : null) ?? WsoProceduralSprites.CatAircraft;
            Sprite tgtIcon = ev.TargetIcon != null
                ? ev.TargetIcon
                : (store != null ? store.GetCategorySprite(ev.Category) : null) ?? WsoProceduralSprites.GetCategorySprite(ev.Category);
            Sprite wpnIcon = ev.Style == WsoPilotStats.KillFeedStyle.Assist
                ? null
                : ResolveWeaponSilhouette(ev.WeaponCode, ev.IsGun);
            if (ev.Style == WsoPilotStats.KillFeedStyle.Assist)
                wpn = "ASSIST";

            // Advance Combat Streak ONLY for player's own kills.
            if (ev.Style == WsoPilotStats.KillFeedStyle.Self)
            {
                int prevTier = _streakTier;
                _streakCount++;
                _streakPts += pts;
                _streakTier = TierFromPoints(_streakPts);
                if (_streakTier < 0) _streakTier = 0;
                _streakTimer = StreakBaseDuration;
                _streakMaxDur = StreakBaseDuration;
                if (_streakTier > prevTier)
                    _streakPopTimer = StreakPopDuration;
            }

            // Push newest kill-feed entry to index 0 (bottom-most slot), shifting older entries up
            for (int i = FeedPoolSize - 1; i > 0; i--)
                _feedEntries[i] = _feedEntries[i - 1];

            _feedEntries[0] = new FeedEntry
            {
                Active = true,
                Age = 0f,
                Cat = ev.Category,
                AttackerName = atkName,
                AttackerIcon = atkIcon,
                WeaponCode = wpn,
                WeaponIcon = wpnIcon,
                TargetName = tgtName,
                TargetIcon = tgtIcon,
                Points = pts,
                IsGun = ev.IsGun,
                IsSelf = ev.Style == WsoPilotStats.KillFeedStyle.Self,
                Style = ev.Style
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

        private void SyncVanillaKillFeed(bool hide)
        {
            if (!hide && !_vanillaKfHiddenApplied) return;
            try
            {
                var mui = MessageUI.i;
                if (mui == null) return;
                if (FieldVanillaKfText != null && FieldVanillaKfText.GetValue(mui) is TMP_Text kfTxt && kfTxt != null)
                {
                    if (hide)
                    {
                        if (kfTxt.enabled) kfTxt.enabled = false;
                        if (FieldVanillaKf != null && MethodVanillaFeedClear != null)
                        {
                            var kf = FieldVanillaKf.GetValue(mui);
                            if (kf != null) MethodVanillaFeedClear.Invoke(kf, null);
                        }
                        _vanillaKfHiddenApplied = true;
                    }
                    else
                    {
                        if (!kfTxt.enabled) kfTxt.enabled = true;
                        _vanillaKfHiddenApplied = false;
                    }
                }
            }
            catch { }
        }

        private void UpdateStreakAndKillFeed(bool allow, bool ru)
        {
            SyncVanillaKillFeed(HideVanillaKillFeed);
            float dt = Time.unscaledDeltaTime;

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

                float x = 0f;

                // Style palette: Self=green, Human=blue, PlayerKilled=crimson, EpicUpset=gold/violet, BaseOrNuke=gold/violet
                Color atkCol;
                Color tgtIconCol;
                Color tgtTextCol;
                switch (e.Style)
                {
                    case WsoPilotStats.KillFeedStyle.PlayerKilled:
                        atkCol = WsoTheme.WorldCrimson;
                        tgtIconCol = WsoTheme.WorldCrimson;
                        tgtTextCol = WsoTheme.WorldCrimson;
                        break;
                    case WsoPilotStats.KillFeedStyle.EpicUpset:
                        atkCol = NeonGold;
                        tgtIconCol = WsoTheme.WorldViolet;
                        tgtTextCol = WsoTheme.WorldViolet;
                        break;
                    case WsoPilotStats.KillFeedStyle.BaseOrNuke:
                        atkCol = NeonGold;
                        tgtIconCol = WsoTheme.WorldCrimson;
                        tgtTextCol = NeonGold;
                        break;
                    case WsoPilotStats.KillFeedStyle.HumanPlayer:
                        atkCol = WsoTheme.WorldBlue;
                        tgtIconCol = KillTargetColor(e.Cat);
                        tgtTextCol = WsoTheme.TextPrimary;
                        break;
                    case WsoPilotStats.KillFeedStyle.Assist:
                        atkCol = new Color(0.58f, 0.86f, 0.98f, 0.92f);
                        tgtIconCol = KillTargetColor(e.Cat);
                        tgtTextCol = new Color(0.84f, 0.90f, 0.95f, 0.92f);
                        break;
                    default:
                        atkCol = WsoTheme.WorldPhosphor;
                        tgtIconCol = KillTargetColor(e.Cat);
                        tgtTextCol = WsoTheme.TextPrimary;
                        break;
                }

                // 1. Native Attacker Icon
                view.AttackerIcon.sprite = e.AttackerIcon;
                view.AttackerIcon.color = atkCol;
                view.AttackerIcon.rectTransform.anchoredPosition = new Vector2(x, 0f);
                x += FeedIconSize + FeedItemGap;

                // 2. Attacker Name
                view.AttackerText.text = e.AttackerName;
                view.AttackerText.color = atkCol;
                float atkW = Mathf.Ceil(view.AttackerText.GetPreferredValues(e.AttackerName).x);
                view.AttackerText.rectTransform.sizeDelta = new Vector2(atkW, FeedRowH);
                view.AttackerText.rectTransform.anchoredPosition = new Vector2(x, 0f);
                x += atkW + FeedItemGap;

                // 3. Transparent Weapon Silhouette (fallback text ONLY if weapon has no native icon)
                if (e.WeaponIcon != null)
                {
                    view.WeaponIcon.gameObject.SetActive(true);
                    view.WeaponFallbackText.gameObject.SetActive(false);
                    view.WeaponIcon.sprite = e.WeaponIcon;
                    view.WeaponIcon.color = e.Style == WsoPilotStats.KillFeedStyle.PlayerKilled
                        ? WsoTheme.WorldCrimson
                        : (e.Style == WsoPilotStats.KillFeedStyle.BaseOrNuke || e.Style == WsoPilotStats.KillFeedStyle.EpicUpset
                            ? NeonGold
                            : (e.IsGun ? WsoTheme.WorldAmber : Color.white));
                    view.WeaponIcon.rectTransform.anchoredPosition = new Vector2(x + FeedWpnW * 0.5f, 0f);
                    x += FeedWpnW + FeedItemGap;
                }
                else
                {
                    view.WeaponIcon.gameObject.SetActive(false);
                    view.WeaponFallbackText.gameObject.SetActive(true);
                    bool isAssist = e.Style == WsoPilotStats.KillFeedStyle.Assist;
                    string fbText = isAssist ? (_lastRu ? "\u0410\u0421\u0421\u0418\u0421\u0422" : "ASSIST") : e.WeaponCode;
                    view.WeaponFallbackText.text = fbText;
                    view.WeaponFallbackText.color = isAssist
                        ? WsoTheme.WorldBlue
                        : (e.Style == WsoPilotStats.KillFeedStyle.PlayerKilled
                            ? WsoTheme.WorldCrimson
                            : (e.Style == WsoPilotStats.KillFeedStyle.EpicUpset || e.Style == WsoPilotStats.KillFeedStyle.BaseOrNuke
                                ? NeonGold
                                : (e.IsGun ? WsoTheme.WorldAmber : WsoTheme.TextSub)));
                    float wfW = Mathf.Ceil(view.WeaponFallbackText.GetPreferredValues(fbText).x);
                    view.WeaponFallbackText.rectTransform.sizeDelta = new Vector2(wfW, FeedRowH);
                    view.WeaponFallbackText.rectTransform.anchoredPosition = new Vector2(x, 0f);
                    x += wfW + FeedItemGap;
                }

                // 4. Native Target Icon
                view.TargetIcon.sprite = e.TargetIcon;
                view.TargetIcon.color = tgtIconCol;
                view.TargetIcon.rectTransform.anchoredPosition = new Vector2(x, 0f);
                x += FeedIconSize + FeedItemGap;

                // 5. Target Name (localized formatting for BaseOrNuke tokens)
                string displayTgt = FormatFeedTargetDisplay(e.TargetName, e.Style, _lastRu);
                view.TargetText.text = displayTgt;
                view.TargetText.color = tgtTextCol;
                float tgtW = Mathf.Ceil(view.TargetText.GetPreferredValues(displayTgt).x);
                view.TargetText.rectTransform.sizeDelta = new Vector2(tgtW, FeedRowH);
                view.TargetText.rectTransform.anchoredPosition = new Vector2(x, 0f);
                x += tgtW + FeedItemGap + 2f;

                // 6. Points Tag (self kills only)
                if (e.IsSelf)
                {
                    view.PointsText.gameObject.SetActive(true);
                    string ptsStr = $"+{e.Points}";
                    view.PointsText.text = ptsStr;
                    view.PointsText.color = e.IsGun ? WsoTheme.WorldAmber : WsoTheme.WorldPhosphor;
                    float ptsW = Mathf.Ceil(view.PointsText.GetPreferredValues(ptsStr).x);
                    view.PointsText.rectTransform.sizeDelta = new Vector2(ptsW, FeedRowH);
                    view.PointsText.rectTransform.anchoredPosition = new Vector2(x, 0f);
                }
                else
                {
                    view.PointsText.gameObject.SetActive(false);
                }

                view.Group.alpha = 1f;
            }
        }

        private Sprite ResolveWeaponSilhouette(string weaponCode, bool isGun)
        {
            EnsureWeaponSilhouettes();
            if (isGun)
                return _gunSilhouette != null ? _gunSilhouette : WsoProceduralSprites.IconGun;
            if (string.Equals(weaponCode, "LASER", StringComparison.OrdinalIgnoreCase))
                return _laserSilhouette != null ? _laserSilhouette : WsoProceduralSprites.IconLaser;
            if (string.IsNullOrEmpty(weaponCode) || _weaponSilhouettes == null) return null;

            string key = NormalizeWeaponKey(weaponCode);
            if (_weaponSilhouettes.TryGetValue(key, out Sprite exact) && exact != null)
                return exact;

            // Prefix/contains fallback (e.g. "AGR-18" -> "AGR-18 Lynchpin")
            foreach (var kv in _weaponSilhouettes)
            {
                if (kv.Key.StartsWith(key, StringComparison.Ordinal) || key.StartsWith(kv.Key, StringComparison.Ordinal))
                    return kv.Value;
            }
            return null;
        }

        private void EnsureWeaponSilhouettes()
        {
            if (_weaponSilhouettes != null && _weaponSilhouettes.Count > 0) return;
            var enc = Encyclopedia.i;
            if (enc == null || enc.weaponMounts == null || enc.weaponMounts.Count == 0) return;

            var map = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            Sprite gunFallback = null;
            Sprite laserFallback = null;
            for (int i = 0; i < enc.weaponMounts.Count; i++)
            {
                var mount = enc.weaponMounts[i];
                var info = mount != null ? mount.info : null;
                if (info == null || info.weaponIcon == null) continue;

                Sprite clean = WsoMfdConsole.GetCleanWeaponSprite(info.weaponIcon);
                if (clean == null) continue;

                if (info.gun && gunFallback == null)
                    gunFallback = clean;
                if (laserFallback == null &&
                    ((!string.IsNullOrEmpty(info.weaponName) && info.weaponName.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0) ||
                     (!string.IsNullOrEmpty(info.shortName) && info.shortName.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0)))
                    laserFallback = clean;

                if (!string.IsNullOrEmpty(info.shortName))
                {
                    string nk = NormalizeWeaponKey(info.shortName);
                    if (!string.IsNullOrEmpty(nk) && !map.ContainsKey(nk))
                        map[nk] = clean;
                }
                if (!string.IsNullOrEmpty(info.weaponName))
                {
                    string nk = NormalizeWeaponKey(info.weaponName);
                    if (!string.IsNullOrEmpty(nk) && !map.ContainsKey(nk))
                        map[nk] = clean;
                }
            }
            if (map.Count > 0)
            {
                _weaponSilhouettes = map;
                _gunSilhouette = gunFallback;
                _laserSilhouette = laserFallback;
            }
        }

        private static string NormalizeWeaponKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var chars = new char[s.Length];
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c))
                    chars[n++] = char.ToUpperInvariant(c);
            }
            return new string(chars, 0, n);
        }

        private static int ComputeKillPoints(TargetCategory cat, bool isGun)
        {
            int basePts;
            switch (cat)
            {
                case TargetCategory.Ship:              basePts = 65; break;
                case TargetCategory.Aircraft:          basePts = 40; break;
                case TargetCategory.IncomingMissile:   basePts = 30; break;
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

        private static string FormatFeedTargetDisplay(string raw, WsoPilotStats.KillFeedStyle style, bool ru)
        {
            if (style == WsoPilotStats.KillFeedStyle.BaseOrNuke && !string.IsNullOrEmpty(raw))
            {
                if (raw.StartsWith("[BASE:", StringComparison.Ordinal) && raw.EndsWith("]", StringComparison.Ordinal))
                {
                    string b = raw.Substring(6, raw.Length - 7);
                    return ru ? $"{b} \u0423\u041D\u0418\u0427\u0422." : $"{b} DESTROYED";
                }
                if (raw.StartsWith("[NUKE:", StringComparison.Ordinal) && raw.EndsWith("]", StringComparison.Ordinal))
                {
                    string c = raw.Substring(6, raw.Length - 7);
                    return ru ? $"\u042F\u0414\u0415\u0420\u041D. \u0423\u0414\u0410\u0420 x{c}" : $"NUKE x{c}";
                }
            }
            return raw;
        }

        private static string TruncateFeedName(string name, int maxChars)
        {
            if (string.IsNullOrEmpty(name)) return "TARGET";
            string s = name.Trim();
            if (s.StartsWith("[BASE:", StringComparison.Ordinal) || s.StartsWith("[NUKE:", StringComparison.Ordinal))
                return s;
            if (s.Length <= maxChars) return s;
            return s.Substring(0, maxChars - 3) + "...";
        }
    }
}
