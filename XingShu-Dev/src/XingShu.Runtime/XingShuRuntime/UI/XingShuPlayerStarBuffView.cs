using System;
using System.Collections.Generic;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for the buffs and the key chips on the left player panel (Tab 17).
    /// </summary>
    internal sealed class XingShuPlayerStarBuffView
    {
        private static readonly string[] CategoryIds = { "Move", "Hero", "Combat", "Debuff", "Event", "Other" };

        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private readonly Toggle[] _categoryToggles = new Toggle[CategoryIds.Length];
        private Toggle _buffsToggle;
        private Text _buffSummary;
        private Slider _maxSlider;
        private Text _maxText;
        private XingShuPanelPlaceRows _buffPlace;
        private XingShuTickList _buffList;
        private List<PlayerStarBuffHud.BuffCatalogEntry> _buffEntries = new List<PlayerStarBuffHud.BuffCatalogEntry>();
        private int _lastBuffRevision = -1, _lastMost = -1;

        private Toggle _chipsToggle;
        private Text _chipSummary;
        private XingShuPanelPlaceRows _chipPlace;
        private XingShuTickList _chipList;
        private int _lastChipVersion = -1;
        private float _nextLook;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuPlayerStarBuffView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_PlayerStarBuff", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            XingShuViewCardHelper.CreatePageScroll(_root, "PlayerStarBuffScrollView", out GameObject content);
            BuildBuffCard(content);
            BuildChipCard(content);
            UpdateSync();
        }

        private void BuildBuffCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "PlayerStarBuffHudCard", 478f + XingShuTickList.Height);
            Text title = XingShuUIFactory.CreateText(card, "Title", "角色Buff显示", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));
            _buffSummary = XingShuUIFactory.CreateText(card, "Description", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_buffSummary.rectTransform, 38f, 20f, 40f);

            _buffsToggle = XingShuUIFactory.CreateToggle(card, "EnableStarBuffHud", "显示Buff", PlayerStarBuffHud.IsEnabled,
                value => { if (!_suppressCallbacks) PlayerStarBuffHud.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_buffsToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(160f, 34f));

            Button allOnBtn = XingShuViewCardHelper.CreateActionButton(card, "StarBuffAllOnBtn", "全选Buff",
                () => { PlayerStarBuffHud.SetAllCategories(true); UpdateSync(); }, 92f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(allOnBtn.GetComponent<RectTransform>(), new Vector2(20f, -64f), new Vector2(92f, 30f));
            Button allOffBtn = XingShuViewCardHelper.CreateActionButton(card, "StarBuffAllOffBtn", "全不选",
                () => { PlayerStarBuffHud.SetAllCategories(false); UpdateSync(); }, 82f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(allOffBtn.GetComponent<RectTransform>(), new Vector2(120f, -64f), new Vector2(82f, 30f));
            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "StarBuffResetBtn", "恢复默认",
                () => { PlayerStarBuffHud.ResetLayout(); UpdateSync(); afterReset?.Invoke(); }, 124f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -64f), new Vector2(124f, 30f));
            afterReset = _peek.After(resetBtn);

            for (int i = 0; i < CategoryIds.Length; i++)
            {
                var category = (StarBuffCategory)i;
                _categoryToggles[i] = XingShuUIFactory.CreateToggle(card, "StarBuff_Cat" + CategoryIds[i], PlayerStarBuffPolicy.GetCategoryLabel(category),
                    PlayerStarBuffHud.GetCategoryEnabled(category), value =>
                    {
                        if (_suppressCallbacks) return;
                        PlayerStarBuffHud.SetCategoryEnabled(category, value);
                        UpdateSync();
                    });
                XingShuViewCardHelper.PlaceTopLeft(_categoryToggles[i].GetComponent<RectTransform>(),
                    new Vector2(20f + i % 3 * 170f, -102f - i / 3 * 34f), new Vector2(160f, 30f));
            }

            _buffPlace = new XingShuPanelPlaceRows(card, "BuffPlace", "Buff 图标", PanelPlace.Buffs, 176f);
            XingShuViewCardHelper.AddSliderRow(card, "StarBuffMaxIcons", "每位玩家最多显示的 Buff 数（3–16，放不下的并入最后一格）", 382f,
                XingShuConfigKeys.PlayerStarBuffsMaxIconsMin, XingShuConfigKeys.PlayerStarBuffsMaxIconsMax,
                PlayerStarBuffHud.MaxIcons, "",
                v => { PlayerStarBuffHud.SetMaxIcons(Mathf.RoundToInt(v)); UpdateSync(); },
                () => _suppressCallbacks,
                out _maxSlider, out _maxText, _peek);

            AddListHeader(card, "StarBuffListHeader", "单独设置每个 Buff（勾选表示显示）", 446f);
            Button refreshBtn = XingShuViewCardHelper.CreateActionButton(card, "StarBuffRefreshCatalog", "刷新Buff",
                () => _buffList.Refresh(), 84f, 28f, 12);
            XingShuViewCardHelper.PlaceTopRight(refreshBtn.GetComponent<RectTransform>(), new Vector2(-20f, -443f), new Vector2(84f, 28f));
            _buffList = new XingShuTickList(card, "PlayerStarBuff", "搜索 Buff 名称或效果（如 疾行 / 狂暴 / 治愈）",
                new[] { "全部", "局内", "疾行", "专属", "战斗", "减益", "事件/其他" }, 476f, ReadBuffs, SetBuff);
        }

        private void BuildChipCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "PlayerKeyChipsCard", 348f + XingShuTickList.Height);
            Text title = XingShuUIFactory.CreateText(card, "Title", "关键筹码", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));
            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "在玩家下方标出已获得的关键筹码。彩色表示效果生效，灰色表示条件未满足（读不到条件时按彩色显示）；指向或按住筹码可以查看说明",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 38f, 20f, 40f);

            _chipsToggle = XingShuUIFactory.CreateToggle(card, "EnableKeyChips", "显示关键筹码", PlayerKeyChips.Enabled,
                value => { if (!_suppressCallbacks) PlayerKeyChips.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_chipsToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(180f, 34f));

            Button recommendedBtn = XingShuViewCardHelper.CreateActionButton(card, "KeyChipsRecommended", "恢复推荐筹码",
                () => { PlayerKeyChips.MarkRecommended(); UpdateSync(); }, 124f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(recommendedBtn.GetComponent<RectTransform>(), new Vector2(20f, -66f), new Vector2(124f, 30f));
            Button noneBtn = XingShuViewCardHelper.CreateActionButton(card, "KeyChipsNone", "全部取消",
                () => { PlayerKeyChips.MarkNone(); UpdateSync(); }, 92f, 30f, 12);
            XingShuViewCardHelper.PlaceTopLeft(noneBtn.GetComponent<RectTransform>(), new Vector2(152f, -66f), new Vector2(92f, 30f));
            _chipSummary = XingShuUIFactory.CreateText(card, "KeyChipsSummary", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(_chipSummary.rectTransform, new Vector2(258f, -66f), new Vector2(420f, 30f));

            _chipPlace = new XingShuPanelPlaceRows(card, "ChipPlace", "关键筹码", PanelPlace.Chips, 104f);
            AddListHeader(card, "KeyChipsListHeader", "选择要标出的筹码（勾选表示标出）", 316f);
            _chipList = new XingShuTickList(card, "PlayerKeyChips", "搜索筹码名称或效果（如 美工刀 / 充能 / 移动速度）",
                new[] { "全部", "已选", "推荐", "金色", "紫色", "蓝色" }, 346f, ReadChips, PlayerKeyChips.Mark);
        }

        private static void AddListHeader(GameObject card, string id, string text, float top)
        {
            Text header = XingShuUIFactory.CreateText(card, id, text, 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(header.rectTransform, new Vector2(20f, -top), new Vector2(480f, 22f));
        }

        private List<XingShuTickList.Line> ReadBuffs(string search, int filter)
        {
            _buffEntries = PlayerStarBuffHud.GetCatalogEntries(search, filter);
            var lines = new List<XingShuTickList.Line>(_buffEntries.Count);
            foreach (PlayerStarBuffHud.BuffCatalogEntry entry in _buffEntries)
            {
                lines.Add(new XingShuTickList.Line { Id = entry.BuffId, Name = entry.Name, Note = () => Describe(entry), On = entry.Enabled });
            }
            return lines;
        }

        private static string Describe(PlayerStarBuffHud.BuffCatalogEntry entry)
        {
            string effect = GameTextResolver.StripRichTags(entry.Desc);
            return (entry.IsActiveInMatch ? "局内 · " : "") + PlayerStarBuffPolicy.GetCategoryLabel(entry.Category) + (effect.Length > 0 ? " · " + effect : "");
        }

        private void SetBuff(int id, bool shown)
        {
            foreach (PlayerStarBuffHud.BuffCatalogEntry entry in _buffEntries)
            {
                if (entry.BuffId != id) continue;
                PlayerStarBuffHud.SetBuffOverride(id, entry.Category, shown);
                if (entry.Others != null) foreach (int other in entry.Others) PlayerStarBuffHud.SetBuffOverride(other, entry.Category, shown);
                break;
            }
            UpdateSync();
        }

        private static List<XingShuTickList.Line> ReadChips(string search, int filter)
        {
            List<PlayerKeyChips.Entry> entries = PlayerKeyChips.Catalog(search, (PlayerKeyChips.Filter)filter);
            var lines = new List<XingShuTickList.Line>(entries.Count);
            foreach (PlayerKeyChips.Entry entry in entries)
            {
                lines.Add(new XingShuTickList.Line
                {
                    Id = entry.Id, Name = $"{entry.Name}（{PlayerKeyChips.QualityName(entry.Quality)}）", Note = () => entry.Effect, On = entry.Marked
                });
            }
            return lines;
        }

        internal void UpdateSync()
        {
            _buffPlace.Sync();
            _chipPlace.Sync();
            _buffList.Sync();
            _chipList.Sync();
            // Before the game has read its tables there is nothing to choose from yet.
            bool look = Time.unscaledTime >= _nextLook;
            if (look) _nextLook = Time.unscaledTime + 1f;

            if (_lastBuffRevision != PlayerStarBuffHud.Revision || look && _buffList.Empty)
            {
                _lastBuffRevision = PlayerStarBuffHud.Revision;
                _suppressCallbacks = true;
                _buffsToggle.isOn = PlayerStarBuffHud.IsEnabled;
                for (int i = 0; i < _categoryToggles.Length; i++) _categoryToggles[i].isOn = PlayerStarBuffHud.GetCategoryEnabled((StarBuffCategory)i);
                _suppressCallbacks = false;
                _buffSummary.text = $"显示在名字右侧，指向或按住图标可以查看效果。已开启 {PlayerStarBuffHud.EnabledCategoryCount}/6 类，单独设置 {PlayerStarBuffHud.OverrideCount} 项";
                _buffList.Refresh();
            }
            int most = PlayerStarBuffHud.MaxIcons;
            if (_lastMost != most)
            {
                _lastMost = most;
                _suppressCallbacks = true;
                _maxSlider.value = most;
                _suppressCallbacks = false;
                _maxText.text = most + " 个";
            }
            if (_lastChipVersion != PlayerKeyChips.Version || look && _chipList.Empty)
            {
                _lastChipVersion = PlayerKeyChips.Version;
                _suppressCallbacks = true;
                _chipsToggle.isOn = PlayerKeyChips.Enabled;
                _suppressCallbacks = false;
                _chipSummary.text = $"已选 {PlayerKeyChips.Count} 个";
                _chipList.Refresh();
            }
        }
    }
}
