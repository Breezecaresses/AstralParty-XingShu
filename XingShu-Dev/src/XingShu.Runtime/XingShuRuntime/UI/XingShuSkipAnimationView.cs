using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI;

/// <summary>
/// Standalone settings page for In-Match Animation Skip (跳过动画, Tab 43, <c>skip-animation</c>).
/// </summary>
internal sealed class XingShuSkipAnimationView
{
    private static readonly (SkipPart Part, string Name)[] Parts =
    {
        (SkipPart.BattleIntro, "进入战斗"), (SkipPart.Battle, "对拼和大招"), (SkipPart.BossVideo, "首领合体视频"),
        (SkipPart.BattleEnding, "离开战斗"), (SkipPart.Opening, "开局登场"), (SkipPart.OpeningVideo, "开局皮肤视频"),
        (SkipPart.MonsterShow, "怪物登场"), (SkipPart.SkillVideo, "技能视频"), (SkipPart.PlayedCard, "出牌翻面"),
        (SkipPart.Skill, "技能和事件"), (SkipPart.DiceMove, "掷骰和走棋"), (SkipPart.Camera, "镜头移动"),
        (SkipPart.StarUp, "升星"), (SkipPart.Victory, "胜利字样"), (SkipPart.Banner, "提示横幅"),
    };

    private readonly GameObject _root;
    private Toggle _enabledToggle;
    private Button[] _modeButtons;
    private readonly Toggle[] _partToggles = new Toggle[Parts.Length];
    private Toggle _cardsToggle;
    private Toggle _spectateReplayToggle;
    private Toggle _preserveOwnToggle;
    private Text _statusText;

    private bool _suppressCallbacks;
    private int _lastRevision = -1;
    private bool _lastGlass;
    private bool _hasSyncedOnce;
    private string _lastStatus = string.Empty;

    internal GameObject Root => _root;

    internal XingShuSkipAnimationView(Transform parent)
    {
        _root = XingShuUIFactory.CreateUIObject("Page_SkipAnimation", parent.gameObject);
        BuildUI();
        UpdateSync();
    }

    private void BuildUI()
    {
        XingShuViewCardHelper.CreatePageScroll(_root, "SkipAnimationScrollView", out GameObject content);

        // Card 1: Master Switch + Mode + Status
        GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkipAnimHeader", 156f, featureHeader: true);
        Text title = XingShuUIFactory.CreateText(headerCard, "Title", "局内跳过动画", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
        XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(260f, 28f));

        _enabledToggle = XingShuUIFactory.CreateToggle(headerCard, "SkipAnimEnabled", "启用跳过动画", SkipAnimationRuntime.IsEnabled, val =>
        {
            if (_suppressCallbacks) return;
            SkipAnimationRuntime.SetEnabled(val);
            UpdateSync();
        });
        XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(156f, 32f));

        _statusText = XingShuUIFactory.CreateText(headerCard, "Status", "", 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
        XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 48f, 36f, 40f);

        _modeButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            SkipAnimationMode mode = SkipAnimationPolicy.ModesByStrength[i];
            Button btn = XingShuViewCardHelper.CreateActionButton(headerCard, "ModeBtn_" + mode, SkipAnimationPolicy.ModeLabel(mode), () =>
            {
                SkipAnimationRuntime.SetMode(mode);
                UpdateSync();
            }, 126f, 32f, 13);
            XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(20f + i * 136f, -104f), new Vector2(126f, 32f));
            _modeButtons[i] = btn;
        }

        // Card 2: Granular Toggles
        GameObject rulesCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkipAnimRules", 382f);
        Text rTitle = XingShuUIFactory.CreateText(rulesCard, "RulesTitle", "可跳过项目（实时生效，不改全局倍速与思考时间）", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
        XingShuViewCardHelper.PlaceTopLeft(rTitle.rectTransform, new Vector2(20f, -14f), new Vector2(440f, 26f));

        Button resetBtn = XingShuViewCardHelper.CreateActionButton(rulesCard, "ResetSkipAnimBtn", "恢复默认", () =>
        {
            SkipAnimationRuntime.ResetDefaults();
            UpdateSync();
        }, 96f, 30f, 12);
        XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(96f, 30f));

        for (int i = 0; i < Parts.Length; i++)
        {
            SkipPart part = Parts[i].Part;
            _partToggles[i] = AddRuleToggle(rulesCard, "Toggle" + part, Parts[i].Name, -52f - i / 3 * 40f,
                SkipAnimationRuntime.Skips(part), on => SkipAnimationRuntime.SetSkips(part, on), 20f + i % 3 * 200f, 190f);
        }
        _cardsToggle = AddRuleToggle(rulesCard, "ToggleCards", "出牌不停留（看不到别人出了什么，可以反制的牌仍会显示）", -252f,
            SkipAnimationRuntime.CardsPassBy, on => SkipAnimationRuntime.CardsPassBy = on);
        _spectateReplayToggle = AddRuleToggle(rulesCard, "ToggleSpectate", "观战和观看录像回放时也生效", -292f,
            SkipAnimationRuntime.SkipInSpectateOrReplay, v => SkipAnimationRuntime.SkipInSpectateOrReplay = v);
        _preserveOwnToggle = AddRuleToggle(rulesCard, "ToggleOwnBattle", "不跳过自己的战斗（仅跳过队友和怪物回合演出）", -332f,
            SkipAnimationRuntime.PreserveOwnBattle, v => SkipAnimationRuntime.PreserveOwnBattle = v);

        // Card 3: Safety Notes
        GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkipAnimInfo", 118f);
        Text infoTitle = XingShuUIFactory.CreateText(infoCard, "InfoTitle", "安全边界说明", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
        XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -12f), new Vector2(220f, 24f));

        Text infoBody = XingShuUIFactory.CreateText(
            infoCard,
            "InfoBody",
            "• 不会跳过需要玩家操作的步骤（出牌、选方向、商店、筹码三选一、是否挑战、防御或闪避），也不改变思考倒计时。\n• 打出的牌、骰子点数和事件结果会留出看清的时间。关闭后，正在播放的演出会恢复原速。某一项出错时只停用这一项，本局按原版播放。",
            12,
            XingShuUITheme.SecondaryText,
            TextAnchor.UpperLeft);
        XingShuViewCardHelper.PlaceStretchTop(infoBody.rectTransform, 40f, 70f, 40f);
    }

    private Toggle AddRuleToggle(GameObject parent, string name, string label, float y, bool initial, System.Action<bool> setter,
        float x = 20f, float width = 580f)
    {
        Toggle t = XingShuUIFactory.CreateToggle(parent, name, label, initial, val =>
        {
            if (_suppressCallbacks) return;
            setter(val);
            UpdateSync();
        });
        XingShuViewCardHelper.PlaceTopLeft(t.GetComponent<RectTransform>(), new Vector2(x, y), new Vector2(width, 32f));
        return t;
    }

    internal void UpdateSync()
    {
        bool glass = XingShuGlassSkin.IsDarkSurfaceActive;
        int rev = SkipAnimationRuntime.StateRevision;
        string status = SkipAnimationRuntime.StatusSummary;

        if (_statusText != null && _lastStatus != status)
        {
            _lastStatus = status;
            _statusText.text = status;
        }

        if (_hasSyncedOnce && _lastRevision == rev && _lastGlass == glass) return;
        _hasSyncedOnce = true;
        _lastRevision = rev;
        _lastGlass = glass;

        _suppressCallbacks = true;
        try
        {
            if (_enabledToggle != null) _enabledToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.IsEnabled);
            for (int i = 0; i < Parts.Length; i++)
            {
                if (_partToggles[i] == null) continue;
                _partToggles[i].SetIsOnWithoutNotify(SkipAnimationRuntime.Skips(Parts[i].Part));
                _partToggles[i].interactable = SkipAnimationPolicy.HasSay(Parts[i].Part, SkipAnimationRuntime.Mode);
            }
            if (_cardsToggle != null) _cardsToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.CardsPassBy);
            if (_spectateReplayToggle != null) _spectateReplayToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipInSpectateOrReplay);
            if (_preserveOwnToggle != null) _preserveOwnToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.PreserveOwnBattle);

            int curMode = System.Array.IndexOf(SkipAnimationPolicy.ModesByStrength, SkipAnimationRuntime.Mode);
            if (_modeButtons != null)
            {
                for (int i = 0; i < _modeButtons.Length; i++)
                {
                    if (_modeButtons[i] == null) continue;
                    Image img = _modeButtons[i].GetComponent<Image>();
                    if (img != null)
                    {
                        img.color = i == curMode ? XingShuUITheme.ButtonSelectedBase : XingShuUITheme.ButtonSecondaryBase;
                    }
                }
            }
        }
        finally
        {
            _suppressCallbacks = false;
        }
    }
}
