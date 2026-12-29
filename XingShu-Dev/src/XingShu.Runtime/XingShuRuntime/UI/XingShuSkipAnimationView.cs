using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI;

/// <summary>
/// Standalone settings page for In-Match Animation Skip (跳过动画, Tab 43, <c>skip-animation</c>).
/// </summary>
internal sealed class XingShuSkipAnimationView
{
    private readonly GameObject _root;
    private Toggle _enabledToggle;
    private Button[] _modeButtons;
    private Toggle _battleToggle;
    private Toggle _skillToggle;
    private Toggle _diceMoveToggle;
    private Toggle _cameraToggle;
    private Toggle _bannerToggle;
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

        string[] labels = { "疾速跳过", "极致秒过", "仅跳过长演出" };
        _modeButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            Button btn = XingShuViewCardHelper.CreateActionButton(headerCard, "ModeBtn_" + i, labels[i], () =>
            {
                SkipAnimationRuntime.SetMode((SkipAnimationMode)idx);
                UpdateSync();
            }, 126f, 32f, 13);
            XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(20f + i * 136f, -104f), new Vector2(126f, 32f));
            _modeButtons[i] = btn;
        }

        // Card 2: Granular Toggles
        GameObject rulesCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkipAnimRules", 342f);
        Text rTitle = XingShuUIFactory.CreateText(rulesCard, "RulesTitle", "可跳过项目（实时生效，不改全局倍速与思考时间）", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
        XingShuViewCardHelper.PlaceTopLeft(rTitle.rectTransform, new Vector2(20f, -14f), new Vector2(440f, 26f));

        Button resetBtn = XingShuViewCardHelper.CreateActionButton(rulesCard, "ResetSkipAnimBtn", "恢复默认", () =>
        {
            SkipAnimationRuntime.ResetDefaults();
            UpdateSync();
        }, 96f, 30f, 12);
        XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(96f, 30f));

        _battleToggle = AddRuleToggle(rulesCard, "ToggleBattle", "跳过战斗对拼演出、受击顿帧与大招 / Boss 合体 / 轨道炮全屏视频", -52f,
            SkipAnimationRuntime.SkipBattleCutscene, v => SkipAnimationRuntime.SkipBattleCutscene = v);
        _skillToggle = AddRuleToggle(rulesCard, "ToggleSkill", "跳过技能、卡牌特效、筹码 / Buff、召唤物与地图机关等待", -92f,
            SkipAnimationRuntime.SkipSkillPerform, v => SkipAnimationRuntime.SkipSkillPerform = v);
        _diceMoveToggle = AddRuleToggle(rulesCard, "ToggleDiceMove", "极速掷骰与角色棋盘走棋（“仅跳过长演出”模式下保留原速手感）", -132f,
            SkipAnimationRuntime.SkipDiceAndMove, v => SkipAnimationRuntime.SkipDiceAndMove = v);
        _cameraToggle = AddRuleToggle(rulesCard, "ToggleCamera", "镜头瞬切（消除玩家 / 怪物 / 事件间的慢速摇镜头过渡）", -172f,
            SkipAnimationRuntime.SkipCameraBlend, v => SkipAnimationRuntime.SkipCameraBlend = v);
        _bannerToggle = AddRuleToggle(rulesCard, "ToggleBanner", "跳过回合切换、升星、被动触发与抽奖提示横幅停留", -212f,
            SkipAnimationRuntime.SkipBanners, v => SkipAnimationRuntime.SkipBanners = v);
        _spectateReplayToggle = AddRuleToggle(rulesCard, "ToggleSpectate", "观战和观看录像回放时也生效", -252f,
            SkipAnimationRuntime.SkipInSpectateOrReplay, v => SkipAnimationRuntime.SkipInSpectateOrReplay = v);
        _preserveOwnToggle = AddRuleToggle(rulesCard, "ToggleOwnBattle", "不跳过自己的战斗（仅跳过队友和怪物回合演出）", -292f,
            SkipAnimationRuntime.PreserveOwnBattle, v => SkipAnimationRuntime.PreserveOwnBattle = v);

        // Card 3: Safety Notes
        GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_SkipAnimInfo", 118f);
        Text infoTitle = XingShuUIFactory.CreateText(infoCard, "InfoTitle", "安全边界说明", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
        XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -12f), new Vector2(220f, 24f));

        Text infoBody = XingShuUIFactory.CreateText(
            infoCard,
            "InfoBody",
            "• 绝不跳过任何玩家交互步骤（出牌、选方向、商店、筹码三选一、是否挑战、防御/闪避选择），也不改变服务器同步与思考倒计时。\n• 基于游戏原生 BattleConfig / DelaySignalManager / BattleShowDirector 机制实现，关掉开关立即恢复原版节奏，与「游戏变速」和平共存。",
            12,
            XingShuUITheme.SecondaryText,
            TextAnchor.UpperLeft);
        XingShuViewCardHelper.PlaceStretchTop(infoBody.rectTransform, 40f, 70f, 40f);
    }

    private Toggle AddRuleToggle(GameObject parent, string name, string label, float y, bool initial, System.Action<bool> setter)
    {
        Toggle t = XingShuUIFactory.CreateToggle(parent, name, label, initial, val =>
        {
            if (_suppressCallbacks) return;
            setter(val);
            UpdateSync();
        });
        XingShuViewCardHelper.PlaceTopLeft(t.GetComponent<RectTransform>(), new Vector2(20f, y), new Vector2(580f, 32f));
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
            if (_battleToggle != null) _battleToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipBattleCutscene);
            if (_skillToggle != null) _skillToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipSkillPerform);
            if (_diceMoveToggle != null) _diceMoveToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipDiceAndMove);
            if (_cameraToggle != null) _cameraToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipCameraBlend);
            if (_bannerToggle != null) _bannerToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipBanners);
            if (_spectateReplayToggle != null) _spectateReplayToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.SkipInSpectateOrReplay);
            if (_preserveOwnToggle != null) _preserveOwnToggle.SetIsOnWithoutNotify(SkipAnimationRuntime.PreserveOwnBattle);

            int curMode = (int)SkipAnimationRuntime.Mode;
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
