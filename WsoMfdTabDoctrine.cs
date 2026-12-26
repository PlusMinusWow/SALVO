using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SALVO
{
    public sealed partial class WsoMfdConsole
    {
        // =====================================================================
        // TAB 1: DOCTRINE / ДОКТРИНА
        // =====================================================================
        private GameObject _doctrineOrderCard;
        private void AttachHelpBadgesTab1()
        {
            if (_overlays == null || _doctrineOrderCard == null) return;
            _overlays.AttachHelpBadge(_doctrineOrderCard.transform, 10f, 8f,
                () => IsRu() ? "ПОРЯДОК ПРИОРИТЕТА ЦЕЛЕЙ" : "TARGET PRIORITY ORDER",
                () => IsRu()
                    ? "Перетаскивайте строки за точки слева или жмите стрелки. Кнопка ВКЛ/ПРОПУСК отключает категорию. Кнопка >> открывает подприоритет по конкретным моделям техники."
                    : "Drag rows by the grip dots or use the arrows. ENABLED/SKIP toggles a category on or off. The >> button opens second-level priority by specific unit model.");
        }

        private void BuildTab1Doctrine(Transform root)
        {
            TargetCategory[] cardIcons =
            {
                TargetCategory.Aircraft,
                TargetCategory.SamRadarAA,
                TargetCategory.HeavyArmor,
                TargetCategory.LightArtillery,
                TargetCategory.ProductionBuilding
            };

            const float CardW = 224f;
            const float CardGap = 13f;
            for (int i = 0; i < 5; i++)
            {
                Doctrine doc = AllDoctrines[i];
                var card = CreateChamferCard(root, "MissionCard_" + i, WsoTheme.GunmetalCard, WsoTheme.Hairline, out Image bg, out Image bd);
                WsoTheme.SetRect(card.GetComponent<RectTransform>(), i * (CardW + CardGap), 0f, CardW, 98f);
                AttachClick(card, () =>
                {
                    SetDoctrine?.Invoke(doc);
                    _audio?.PlayClickSoft();
                    _dirty = true;
                });

                var topBar = CreateSolidPanel(card.transform, "TopGlow", WsoTheme.Phosphor);
                WsoTheme.SetRect(topBar.GetComponent<RectTransform>(), 7f, 0f, CardW - 14f, 3f);

                var ic = WsoTheme.CreateImage(card.transform, "Icon", WsoProceduralSprites.GetCategorySprite(cardIcons[i]), WsoTheme.TextSub);
                ic.preserveAspect = true;
                WsoTheme.SetRect(ic.rectTransform, 14f, 14f, 34f, 34f);

                var ttl = MakeText(card.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(ttl.rectTransform, 58f, 16f, CardW - 68f, 28f);

                var sub = MakeText(card.transform, "Sub", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
                sub.textWrappingMode = TextWrappingModes.Normal;
                WsoTheme.SetRect(sub.rectTransform, 14f, 56f, CardW - 24f, 34f);

                _missionCardBgs[i] = bg;
                _missionCardBorders[i] = bd;
                _missionTopBars[i] = topBar.GetComponent<Image>();
                _missionIcons[i] = ic;
                _missionTitles[i] = ttl;
                _missionSubs[i] = sub;
            }

            // Split body: Left 340px scope list, Right 812px priority rows
            const float BodyY = 114f;
            const float BodyH = 502f;
            const float LeftW = 340f;
            const float Rx = LeftW + 20f;
            const float RightW = ContentW - Rx; // 812

            _scopeHdrTxt = MakeText(root, "ScopeHdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_scopeHdrTxt.rectTransform, 0f, BodyY, LeftW - 136f, 22f);
            _scopeHdrTxt.overflowMode = TextOverflowModes.Ellipsis;

            _presetResetBtn = CreateChamferCard(root, "PresetReset", WsoTheme.GunmetalCard, WsoTheme.ThreatCrimson, out _, out _);
            WsoTheme.SetRect(_presetResetBtn.GetComponent<RectTransform>(), LeftW - 128f, BodyY - 2f, 128f, 26f);
            AttachClick(_presetResetBtn, () =>
            {
                var store = GetStore?.Invoke();
                if (store == null) return;
                bool ru = IsRu();
                string pid = GetSafePresetId(store);
                Action doReset = () => { store.ResetPreset(pid); _dirty = true; };
                if (_overlays != null)
                    _overlays.ShowConfirm(
                        ru ? "СБРОСИТЬ ПРЕСЕТ?" : "RESET PRESET?",
                        ru ? $"Сбросить все настройки пресета «{pid}» к значениям по умолчанию? Порядок, пропуски, дальность, залп и вкл/выкл оружия. Другие пресеты не тронутся." : $"Reset every setting of preset \"{pid}\" to defaults? Orders, skips, range, salvo and weapon on/off. Other presets stay untouched.",
                        ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.ThreatCrimson, doReset);
                else doReset();
            });
            _presetResetTxt = MakeText(_presetResetBtn.transform, "Lbl", "", 11.5f, WsoTheme.CrimsonBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_presetResetTxt.rectTransform, 3f, 0f, -3f, 0f);

            var scopeFrame = CreateChamferCard(root, "ScopeFrame", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(scopeFrame.GetComponent<RectTransform>(), 0f, BodyY + 28f, LeftW, BodyH - 28f);
            CreateScrollList(scopeFrame.transform, out _scopeContentRt, 8, 6f);

            var orderHdrBar = new GameObject("OrderHdrWrap", typeof(RectTransform));
            orderHdrBar.transform.SetParent(root, false);
            WsoTheme.SetRect(orderHdrBar.GetComponent<RectTransform>(), Rx, BodyY - 2f, RightW, 28f);
            _doctrineOrderCard = orderHdrBar;

            _orderHdrTxt = MakeText(root, "OrderHdr", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_orderHdrTxt.rectTransform, Rx, BodyY, RightW - 134f, 24f);

            _orderResetBtn = CreateChamferCard(root, "OrderReset", WsoTheme.GunmetalCard, WsoTheme.CombatAmber, out _, out _);
            WsoTheme.SetRect(_orderResetBtn.GetComponent<RectTransform>(), Rx + RightW - 122f, BodyY - 2f, 92f, 28f);
            AttachClick(_orderResetBtn, () =>
            {
                if (!string.IsNullOrEmpty(_doctrineWeaponKey))
                {
                    bool ru = IsRu();
                    string wk = _doctrineWeaponKey;
                    var store = GetStore?.Invoke();
                    if (store == null) return;
                    string pid = GetSafePresetId(store);
                    Action doReset = () =>
                    {
                        store.ResetWeaponOrder(pid, wk);
                        _dirty = true;
                    };
                    if (_overlays != null)
                        _overlays.ShowConfirm(
                            ru ? "СБРОСИТЬ ПРИОРИТЕТ?" : "RESET TARGET ORDER?",
                            ru ? $"Вернуть порядок целей для {wk} в этом пресете к значению по умолчанию?" : $"Reset custom target priority for {wk} in this preset back to default?",
                            ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.CombatAmber, doReset);
                    else doReset();
                }
            });
            _orderResetTxt = MakeText(_orderResetBtn.transform, "Lbl", "", 12f, WsoTheme.CombatAmber, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_orderResetTxt.rectTransform, 4f, 0f, -4f, 0f);
            _orderResetBtn.SetActive(false);

            var rowsGo = new GameObject("PriorityRows", typeof(RectTransform));
            rowsGo.transform.SetParent(root, false);
            _priorityRowsRt = rowsGo.GetComponent<RectTransform>();
            WsoTheme.SetRect(_priorityRowsRt, Rx, BodyY + 32f, RightW, 470f);

            const float RowH = 52f;
            const float RowGap = 6f;
            const float RowPitch = RowH + RowGap;
            for (int i = 0; i < 8; i++)
            {
                int slot = i;
                var row = CreateChamferCard(_priorityRowsRt, "PrioRow_" + i, WsoTheme.GunmetalCard, WsoTheme.Hairline, out Image rBg, out Image rBd);
                WsoTheme.SetRect(row.GetComponent<RectTransform>(), 0f, i * RowPitch, RightW, RowH);

                // Drag grip
                var gripGo = new GameObject("Grip", typeof(RectTransform), typeof(Image));
                gripGo.transform.SetParent(row.transform, false);
                WsoTheme.SetRect(gripGo.GetComponent<RectTransform>(), 8f, 8f, 28f, 36f);
                var gripBg = gripGo.GetComponent<Image>();
                gripBg.sprite = WsoProceduralSprites.Solid;
                gripBg.color = new Color(0f, 0f, 0f, 0.001f);
                gripBg.raycastTarget = true;

                var gripIc = WsoTheme.CreateImage(gripGo.transform, "Dots", WsoProceduralSprites.IconGripDots, WsoTheme.TextMuted);
                gripIc.preserveAspect = true;
                gripIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                gripIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                gripIc.rectTransform.sizeDelta = new Vector2(20f, 20f);

                var dh = gripGo.AddComponent<PriorityRowDragHandler>();
                dh.SlotIndex = slot;
                dh.RowContainer = _priorityRowsRt;
                dh.RowPitch = RowPitch;
                dh.RowCount = 8;
                dh.OnDragState = OnPriorityRowDragState;
                dh.OnReorder = OnPriorityRowReorder;

                // Rank square
                var rankGo = CreateChamferPill(row.transform, "Rank", WsoTheme.PhosphorWash, WsoTheme.FrameEdge, out _);
                WsoTheme.SetRect(rankGo.GetComponent<RectTransform>(), 42f, 11f, 30f, 30f);
                var rankTxt = MakeText(rankGo.transform, "Num", (i + 1).ToString(), 14f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(rankTxt.rectTransform, 0f, 0f, 0f, 0f);

                // Category silhouette (32x32)
                var iconBox = CreateChamferCard(row.transform, "CatBox", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(iconBox.GetComponent<RectTransform>(), 82f, 7f, 38f, 38f);
                var catIc = WsoTheme.CreateImage(iconBox.transform, "Ic", null, WsoTheme.TextPrimary);
                catIc.preserveAspect = true;
                catIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                catIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                catIc.rectTransform.sizeDelta = new Vector2(30f, 30f);

                var titleTxt = MakeText(row.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(titleTxt.rectTransform, 132f, 6f, RightW - 392f, 22f);

                var exTxt = MakeText(row.transform, "Ex", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                WsoTheme.SetRect(exTxt.rectTransform, 132f, 27f, RightW - 392f, 19f);

                var subBtn = CreateChamferCard(row.transform, "SubOrder", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
                SetTopRight(subBtn.GetComponent<RectTransform>(), 196f, 8f, 48f, 36f);
                var subLbl = MakeText(subBtn.transform, "Lbl", ">>", 13f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(subLbl.rectTransform, 0f, 0f, 0f, 0f);
                AttachClick(subBtn, () => OpenUnitSubOrder(slot));

                // UP / DOWN / ENABLED-SKIP
                var upBtn = CreateChamferCard(row.transform, "Up", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out Image upBg, out _);
                SetTopRight(upBtn.GetComponent<RectTransform>(), 152f, 8f, 36f, 36f);
                var upIc = WsoTheme.CreateImage(upBtn.transform, "Ic", WsoProceduralSprites.IconArrowUp, WsoTheme.TextPrimary);
                upIc.preserveAspect = true;
                upIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                upIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                upIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
                AttachClick(upBtn, () => MovePrioritySlot(slot, -1));

                var dnBtn = CreateChamferCard(row.transform, "Dn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out Image dnBg, out _);
                SetTopRight(dnBtn.GetComponent<RectTransform>(), 110f, 8f, 36f, 36f);
                var dnIc = WsoTheme.CreateImage(dnBtn.transform, "Ic", WsoProceduralSprites.IconArrowDown, WsoTheme.TextPrimary);
                dnIc.preserveAspect = true;
                dnIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                dnIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                dnIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
                AttachClick(dnBtn, () => MovePrioritySlot(slot, 1));

                var tgBtn = CreateChamferCard(row.transform, "Tog", WsoTheme.PhosphorWash, WsoTheme.FrameMuted, out Image tgBg, out Image tgBd);
                SetTopRight(tgBtn.GetComponent<RectTransform>(), 10f, 8f, 92f, 36f);
                var tgTxt = MakeText(tgBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(tgTxt.rectTransform, 4f, 0f, -4f, 0f);
                AttachClick(tgBtn, () => TogglePrioritySlot(slot));

                _priorityRows[i] = new PriorityRowView
                {
                    SlotIndex = slot,
                    Root = row,
                    Bg = rBg,
                    Border = rBd,
                    RankBg = rankGo.GetComponent<Image>(),
                    RankTxt = rankTxt,
                    CatIcon = catIc,
                    TitleTxt = titleTxt,
                    ExampleTxt = exTxt,
                    UpBg = upBg,
                    DownBg = dnBg,
                    ToggleBg = tgBg,
                    ToggleBorder = tgBd,
                    ToggleTxt = tgTxt,
                    SubBtn = subBtn,
                    DragHandler = dh
                };
            }
        }

        // =====================================================================
        // Tab 1 Refresh (Doctrine & Target Priority)
        // =====================================================================
        private void RefreshTab1Doctrine(bool ru, Aircraft ac, WsoDoctrineStore store)
        {
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string[] enSub =
            {
                "Clear enemy jets first",
                "Hunt SAMs & radars",
                "Crack tanks & ships",
                "Save expensive missiles",
                "Your manual order"
            };
            string[] ruSub =
            {
                "Сначала вражеская авиация",
                "Охота на ПВО и радары",
                "Танки и корабли первыми",
                "Беречь дорогие ракеты",
                "Твой ручной порядок"
            };

            for (int i = 0; i < 5; i++)
            {
                bool active = curDoc == AllDoctrines[i];
                Color docCol = DoctrineColor(AllDoctrines[i]);
                _missionCardBgs[i].color = active ? WsoTheme.GunmetalElev : WsoTheme.GunmetalCard;
                _missionCardBorders[i].color = active ? docCol : WsoTheme.Hairline;
                _missionTopBars[i].enabled = active;
                _missionTopBars[i].color = docCol;
                _missionIcons[i].color = active ? docCol : new Color(docCol.r, docCol.g, docCol.b, 0.58f);
                _missionTitles[i].text = DoctrineShort(AllDoctrines[i], ru);
                _missionTitles[i].color = active ? docCol : WsoTheme.TextPrimary;
                _missionSubs[i].text = ru ? ruSub[i] : enSub[i];
            }

            bool plain = IsPlain();
            string presetId = GetSafePresetId(store);
            _scopeHdrTxt.text = (ru ? (plain ? "РЕЖИМ // " : "ПРЕСЕТ // ") : (plain ? "MODE // " : "PRESET // ")) + WsoTheme.SanitizeAscii(PresetShortLabel(presetId, ru));
            _presetResetTxt.text = ru ? (plain ? "СБРОСИТЬ" : "СБРОС ПРЕСЕТА") : (plain ? "RESET MODE" : "RESET PRESET");

            _allWeapons = CollectWeapons(ac);
            string scopeSig = (ru ? "R|" : "E|") + BuildWeaponSig(_allWeapons);
            if (scopeSig != _lastScopeSig)
            {
                _lastScopeSig = scopeSig;
                RebuildScopeList(ru);
            }

            for (int i = 0; i < _scopeRows.Count; i++)
            {
                var sr = _scopeRows[i];
                bool sel = string.Equals(sr.WeaponKey, _doctrineWeaponKey ?? "", StringComparison.OrdinalIgnoreCase);
                bool hasCust = !string.IsNullOrEmpty(sr.WeaponKey) && store.HasCustomWeaponOrder(presetId, sr.WeaponKey);
                sr.Bg.color = sel ? WsoTheme.GunmetalElev : WsoTheme.GunmetalCard;
                sr.Border.color = sel ? WsoTheme.Phosphor : WsoTheme.Hairline;
                sr.NameTxt.color = sel ? WsoTheme.Phosphor : (hasCust ? WsoTheme.AmberBright : WsoTheme.TextPrimary);
                if (sr.OverrideDot != null) sr.OverrideDot.enabled = hasCust;
            }

            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            WeaponInfo selScopeInfo = null;
            if (!isGlobal)
            {
                for (int i = 0; i < _allWeapons.Count; i++)
                {
                    if (string.Equals(_allWeapons[i].Key, _doctrineWeaponKey, StringComparison.OrdinalIgnoreCase))
                    {
                        selScopeInfo = _allWeapons[i].Info;
                        break;
                    }
                }
                if (selScopeInfo == null)
                {
                    // Stale weapon key no longer present on aircraft/list: reset cleanly to global.
                    _doctrineWeaponKey = "";
                    isGlobal = true;
                }
            }
            bool showReset = !isGlobal && store.HasCustomWeaponOrder(presetId, _doctrineWeaponKey);
            _orderHdrTxt.text = isGlobal
                ? (ru ? (plain ? "ЦЕЛИ // ВСЕ ОРУЖИЕ" : "ПОРЯДОК ЦЕЛЕЙ // ОБЩИЙ") : (plain ? "TARGETS // ALL WEAPONS" : "TARGET ORDER // GLOBAL"))
                : (showReset
                    ? (ru ? $"ПОРЯДОК // {WsoTheme.SanitizeAscii(_doctrineWeaponKey)} (СВОЙ)" : $"ORDER // {WsoTheme.SanitizeAscii(_doctrineWeaponKey)} (CUSTOM)")
                    : (ru ? $"ПОРЯДОК // {WsoTheme.SanitizeAscii(_doctrineWeaponKey)} (АВТО)" : $"ORDER // {WsoTheme.SanitizeAscii(_doctrineWeaponKey)} (SMART)"));
            _orderResetBtn.SetActive(showReset);
            _orderResetTxt.text = ru ? "СБРОС" : "RESET";

            // READ-ONLY effective order: clicking a weapon NEVER pollutes WeaponOrders!
            var list = isGlobal ? store.CustomOrder : store.GetEffectiveWeaponOrder(presetId, curDoc, selScopeInfo);
            int displayRank = 0;
            for (int i = 0; i < 8; i++)
            {
                var rv = _priorityRows[i];
                if (i >= list.Count)
                {
                    rv.Root.SetActive(false);
                    continue;
                }
                rv.Root.SetActive(true);
                TargetCategory cat = list[i];
                rv.Category = cat;
                bool validForWeapon = isGlobal || selScopeInfo == null || WsoDoctrineStore.IsCategoryValidForWeapon(selScopeInfo, cat);
                bool enabled = validForWeapon && (isGlobal
                    ? !store.IsBaseCategoryDisabled(presetId, cat)
                    : (selScopeInfo != null ? store.IsCategoryEnabled(presetId, selScopeInfo, cat) : !store.IsBaseCategoryDisabled(presetId, cat)));
                if (rv.SubBtn != null)
                    rv.SubBtn.SetActive(!isGlobal && validForWeapon && selScopeInfo != null);

                rv.Bg.color = enabled ? WsoTheme.GunmetalCard : WsoTheme.CarbonVoid;
                rv.Border.color = enabled ? WsoTheme.Hairline : WsoTheme.FrameMuted;
                if (validForWeapon)
                {
                    displayRank++;
                    rv.RankTxt.text = displayRank.ToString();
                }
                else
                {
                    rv.RankTxt.text = "--";
                }
                rv.RankTxt.color = enabled ? WsoTheme.Phosphor : WsoTheme.TextMuted;
                rv.CatIcon.sprite = WsoProceduralSprites.GetCategorySprite(cat);
                rv.CatIcon.color = enabled ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
                rv.TitleTxt.text = WsoTheme.SanitizeAscii(WsoDoctrineStore.CategoryLabel(cat, ru));
                rv.TitleTxt.color = enabled ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
                rv.ExampleTxt.text = validForWeapon
                    ? CategoryExample(cat, ru)
                    : (ru ? "Несовместимо с этим типом оружия" : "Incompatible with this weapon type");

                if (!validForWeapon)
                {
                    rv.ToggleBg.color = WsoTheme.CarbonVoid;
                    rv.ToggleBorder.color = WsoTheme.FrameMuted;
                    rv.ToggleTxt.color = WsoTheme.TextMuted;
                    rv.ToggleTxt.text = ru ? "Н/Д" : "N/A";
                }
                else
                {
                    // Calm dark ON pills; amber SKIP pops immediately when a category is disabled.
                    Color acc = WsoTheme.GetAccentPrimary(GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor);
                    rv.ToggleBg.color = enabled ? WsoTheme.CarbonVoid : WsoTheme.AmberWash;
                    rv.ToggleBorder.color = enabled ? new Color(acc.r, acc.g, acc.b, 0.35f) : WsoTheme.CombatAmber;
                    rv.ToggleTxt.color = enabled ? acc : WsoTheme.AmberBright;
                    rv.ToggleTxt.text = enabled ? (ru ? "ВКЛ" : "ON") : (ru ? "ПРОПУСК" : "SKIP");
                }
            }
        }

        private void RebuildScopeList(bool ru)
        {
            for (int i = _scopeContentRt.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_scopeContentRt.GetChild(i).gameObject);
            _scopeRows.Clear();

            // Global row
            var gRow = CreateChamferCard(_scopeContentRt, "ScopeGlobal", WsoTheme.GunmetalCard, WsoTheme.Hairline, out Image gBg, out Image gBd);
            gRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 40f);
            gRow.AddComponent<LayoutElement>().preferredHeight = 40f;
            AttachClick(gRow, () =>
            {
                _doctrineWeaponKey = "";
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            var gTxt = MakeText(gRow.transform, "Lbl", ru ? "ОБЩИЙ ПОРЯДОК (ВСЕ)" : "GLOBAL ORDER (ALL)", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            StretchFill(gTxt.rectTransform, 14f, 0f, -14f, 0f);
            _scopeRows.Add(new ScopeRowView { WeaponKey = "", Root = gRow, Bg = gBg, Border = gBd, NameTxt = gTxt });

            for (int i = 0; i < _allWeapons.Count; i++)
            {
                var w = _allWeapons[i];
                string capKey = w.Key;
                var row = CreateChamferCard(_scopeContentRt, "Scope_" + i, WsoTheme.GunmetalCard, WsoTheme.Hairline, out Image bg, out Image bd);
                row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 38f);
                row.AddComponent<LayoutElement>().preferredHeight = 38f;
                AttachClick(row, () =>
                {
                    _doctrineWeaponKey = capKey;
                    _audio?.PlayClickSoft();
                    _dirty = true;
                });

                var sil = WsoTheme.CreateImage(row.transform, "Sil", GetCleanWeaponSprite(w.Info.weaponIcon), WsoTheme.TextPrimary);
                sil.preserveAspect = true;
                WsoTheme.SetRect(sil.rectTransform, 10f, 10f, 58f, 18f);
                sil.enabled = w.Info.weaponIcon != null;

                string wn = WsoTheme.SanitizeAscii(string.IsNullOrEmpty(w.Info.shortName) ? w.Info.weaponName : w.Info.shortName);
                var txt = MakeText(row.transform, "Lbl", w.OnBoard ? "* " + wn : wn, 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                WsoTheme.SetRect(txt.rectTransform, 76f, 0f, 220f, 38f);

                var dot = WsoTheme.CreateImage(row.transform, "Dot", WsoProceduralSprites.Circle, WsoTheme.CombatAmber);
                SetTopRight(dot.rectTransform, 12f, 15f, 8f, 8f);
                dot.enabled = false;

                _scopeRows.Add(new ScopeRowView { WeaponKey = capKey, Root = row, Bg = bg, Border = bd, Sil = sil, NameTxt = txt, OverrideDot = dot });
            }
        }

        private void OnPriorityRowDragState(int slot, bool dragging)
        {
            if (slot < 0 || slot >= _priorityRows.Length) return;
            var rv = _priorityRows[slot];
            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            WeaponInfo wInfo = isGlobal ? null : FindScopeWeaponInfo();
            bool valid = isGlobal || wInfo == null || WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, rv.Category);
            if (dragging)
            {
                if (!valid) return;
                rv.Border.color = WsoTheme.CombatAmber;
                rv.Bg.color = WsoTheme.GunmetalElev;
                return;
            }
            var store = GetStore?.Invoke();
            bool enabled = valid && (store == null || (isGlobal
                ? !store.IsBaseCategoryDisabled(GetSafePresetId(store), rv.Category)
                : (wInfo == null || store.IsCategoryEnabled(GetSafePresetId(store), wInfo, rv.Category))));
            rv.Border.color = enabled ? WsoTheme.Hairline : WsoTheme.FrameMuted;
            rv.Bg.color = enabled ? WsoTheme.GunmetalCard : WsoTheme.CarbonVoid;
        }

        private WeaponInfo FindScopeWeaponInfo()
        {
            if (string.IsNullOrEmpty(_doctrineWeaponKey)) return null;
            for (int i = 0; i < _allWeapons.Count; i++)
                if (string.Equals(_allWeapons[i].Key, _doctrineWeaponKey, StringComparison.OrdinalIgnoreCase))
                    return _allWeapons[i].Info;
            return null;
        }

        private void OnPriorityRowReorder(int fromSlot, int toSlot)
        {
            var store = GetStore?.Invoke();
            if (store == null || fromSlot == toSlot) return;
            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string presetId = GetSafePresetId(store);
            WeaponInfo wInfo = isGlobal ? null : FindScopeWeaponInfo();
            if (!isGlobal && wInfo == null) return;
            var checkList = isGlobal ? store.CustomOrder : store.GetEffectiveWeaponOrder(presetId, curDoc, wInfo);
            if (fromSlot < 0 || fromSlot >= checkList.Count || toSlot < 0 || toSlot >= checkList.Count) return;
            if (!isGlobal && wInfo != null &&
                (!WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, checkList[fromSlot]) ||
                 !WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, checkList[toSlot])))
                return;

            var list = isGlobal ? store.CustomOrder : store.GetOrCreateWeaponOrder(presetId, _doctrineWeaponKey, curDoc, wInfo);
            var item = list[fromSlot];
            list.RemoveAt(fromSlot);
            list.Insert(toSlot, item);
            if (isGlobal) SetDoctrine?.Invoke(Doctrine.Custom);
            store.Save();
            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private void MovePrioritySlot(int slot, int delta)
        {
            var store = GetStore?.Invoke();
            if (store == null) return;
            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string presetId = GetSafePresetId(store);
            WeaponInfo wInfo = isGlobal ? null : FindScopeWeaponInfo();
            if (!isGlobal && wInfo == null) return;
            var list = isGlobal ? store.CustomOrder : store.GetEffectiveWeaponOrder(presetId, curDoc, wInfo);
            if (slot < 0 || slot >= list.Count) return;
            TargetCategory cat = list[slot];
            int nextSlot = Mathf.Clamp(slot + delta, 0, list.Count - 1);
            if (!isGlobal && wInfo != null &&
                (!WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, cat) ||
                 !WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, list[nextSlot])))
                return;
            if (isGlobal)
            {
                SetDoctrine?.Invoke(Doctrine.Custom);
                store.MoveCategory(cat, delta);
            }
            else
            {
                store.MoveWeaponCategory(presetId, _doctrineWeaponKey, cat, delta, curDoc, wInfo);
            }
            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private void TogglePrioritySlot(int slot)
        {
            var store = GetStore?.Invoke();
            if (store == null) return;
            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string presetId = GetSafePresetId(store);
            WeaponInfo wInfo = isGlobal ? null : FindScopeWeaponInfo();
            if (!isGlobal && wInfo == null) return;
            var list = isGlobal ? store.CustomOrder : store.GetEffectiveWeaponOrder(presetId, curDoc, wInfo);
            if (slot < 0 || slot >= list.Count) return;
            TargetCategory cat = list[slot];
            if (!isGlobal && wInfo != null && !WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, cat))
                return;
            if (isGlobal)
                store.ToggleBaseCategory(presetId, cat);
            else if (wInfo != null)
                store.ToggleWeaponCategory(presetId, wInfo, cat);
            bool enabledNow = isGlobal
                ? !store.IsBaseCategoryDisabled(presetId, cat)
                : (wInfo == null || store.IsCategoryEnabled(presetId, wInfo, cat));
            _audio?.PlayToggle(enabledNow);
            _dirty = true;
        }

        private List<WsoDoctrineStore.UnitTypeOption> BuildUnitOrderOptions(WsoDoctrineStore store, string presetId, string weaponKey, TargetCategory cat, bool ru)
        {
            var result = new List<WsoDoctrineStore.UnitTypeOption>(16);
            var keys = store.GetEffectiveUnitOrder(presetId, weaponKey, cat);
            var defs = store.GetUnitTypesForCategory(cat);
            for (int i = 0; i < keys.Count; i++)
            {
                string k = keys[i];
                UnitDefinition def = null;
                for (int j = 0; j < defs.Count; j++)
                    if (string.Equals(defs[j].Key, k, StringComparison.OrdinalIgnoreCase)) { def = defs[j].Def; break; }
                string name = def != null ? WsoDoctrineStore.UnitModelName(def, ru) : store.GetUnitDisplayName(k);
                if (string.IsNullOrEmpty(name)) name = k;
                result.Add(new WsoDoctrineStore.UnitTypeOption
                {
                    Key = k,
                    Name = name,
                    Badge = def != null ? WsoDoctrineStore.UnitRoleBadge(def, ru) : "",
                    Def = def
                });
            }
            return result;
        }

        private void OpenUnitSubOrder(int slot)
        {
            var store = GetStore?.Invoke();
            if (store == null || _overlays == null) return;
            bool isGlobal = string.IsNullOrEmpty(_doctrineWeaponKey);
            if (isGlobal) return;
            WeaponInfo wInfo = FindScopeWeaponInfo();
            if (wInfo == null) return;
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string presetId = GetSafePresetId(store);
            var list = store.GetEffectiveWeaponOrder(presetId, curDoc, wInfo);
            if (slot < 0 || slot >= list.Count) return;
            TargetCategory cat = list[slot];
            if (!WsoDoctrineStore.IsCategoryValidForWeapon(wInfo, cat)) return;
            string weaponKey = _doctrineWeaponKey;
            bool ru = IsRu();
            _overlays.ShowUnitOrder(
                (ru ? "ВТОРОЙ ПРИОРИТЕТ // " : "SECOND PRIORITY // ") + WsoDoctrineStore.CategoryLabel(cat, ru),
                WsoDoctrineStore.WeaponKey(wInfo) + "  //  " + (ru ? "верх - важнее, низ - позже" : "top = higher priority, bottom = later"),
                () => BuildUnitOrderOptions(store, presetId, weaponKey, cat, ru),
                (idx, delta) =>
                {
                    var cur = BuildUnitOrderOptions(store, presetId, weaponKey, cat, ru);
                    if (idx >= 0 && idx < cur.Count)
                        store.MoveUnitInOrder(presetId, weaponKey, cat, cur[idx].Key, delta);
                },
                () => store.ResetUnitOrder(presetId, weaponKey, cat));
            _audio?.PlayClickSoft();
            _dirty = true;
        }
    }
}
