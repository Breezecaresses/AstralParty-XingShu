using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    /// <summary>Match-local avatar choices, delivered once through native settlement buttons.</summary>
    [DisallowMultipleComponent]
    public sealed class XingShuAutoPraise : MonoBehaviour
    {
        private static readonly FieldInfo SettlementField = typeof(UIBattleSettlement_Com_Item).GetField("_PlayerSettlement", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BridgeField = typeof(EventListener).GetField("_bridge", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LockField = typeof(EventBridge).GetField("_isLocking", BindingFlags.Instance | BindingFlags.NonPublic);
        private static XingShuAutoPraise _instance;
        private readonly PraiseSelection _selection = new PraiseSelection();
        private readonly List<UIBattleSettlement_Com_Item> _items = new List<UIBattleSettlement_Com_Item>();
        private readonly Dictionary<UIBattleSettlement_Com_Item, float> _seenAt = new Dictionary<UIBattleSettlement_Com_Item, float>();
        private BattleLogic _battle;
        private RoomInfo _room;
        private long _self;
        private bool _settlement, _selfEasterEggLit, _shown;
        private float _scanAt, _sendAt;
        private string _status = "默认给本局全部真人玩家点赞";

        public static XingShuAutoPraise Instance { get { return _instance; } }
        public static bool IsEnabled
        {
            get { return XingShuConfigService.GetBool(XingShuConfigKeys.AutoPraiseEnabled, XingShuConfigKeys.AutoPraiseEnabledDefault); }
            set { XingShuConfigService.SetBool(XingShuConfigKeys.AutoPraiseEnabled, value); }
        }
        // The character for a blessing in place of the native thumb.
        internal static bool Bless
        {
            get { return XingShuConfigService.GetBool(XingShuConfigKeys.AutoPraiseBless, XingShuConfigKeys.AutoPraiseBlessDefault); }
            set { XingShuConfigService.SetBool(XingShuConfigKeys.AutoPraiseBless, value); XingShuConfigService.Save(); }
        }
        public static bool DefaultAllSelected
        {
            get { return XingShuConfigService.GetBool(XingShuConfigKeys.AutoPraiseDefault, XingShuConfigKeys.AutoPraiseDefaultDefault); }
        }
        public static int PraiseCount { get { return _instance != null ? _instance._selection.SubmittedCount : 0; } }
        public static string StatusText { get { return _instance != null ? _instance._status : "未初始化"; } }
        public static void Install(GameObject host)
        { if (host != null && host.GetComponent<XingShuAutoPraise>() == null) host.AddComponent<XingShuAutoPraise>(); }
        private void Awake()
        {
            if (_instance == null) _instance = this; else if (_instance != this) Destroy(this);
        }
        private void OnDestroy()
        { if (_instance == this) { _instance = null; NativePraiseAssets.Reset(); } }

        private bool SyncContext()
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance ||
                SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
                SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle) return false;
            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if ((logic.watch != null && logic.watch.PlayerIsWatcher()) ||
                (logic.replay != null && logic.replay.Session != null && logic.replay.Session.IsReplay)) return false;
            _room = logic.room != null ? logic.room.curRoomInfo : null;
            _battle = logic.battle;
            if (_room == null || _room.info == null || _room.info.Id <= 0 || _battle == null || logic.room.roomController == null) return false;
            RoomStateType state = logic.room.roomController.roomStateType;
            if (state != RoomStateType.RUNNING && state != RoomStateType.SETTLEMENT) return false;
            BattlePlayerData self = _battle.GetSelfPlayerData();
            if (self == null || self.player == null || self.player.Id <= 0 || logic.account == null || !logic.account.IsSelf(self.player.Id)) return false;
            _self = self.player.Id;
            if (_selection.Begin(_room.info.Id + "/" + _room.info.StartTime, _self))
            { _seenAt.Clear(); _sendAt = 0; _selfEasterEggLit = false; }
            _settlement = state == RoomStateType.SETTLEMENT;
            return true;
        }
        private bool Represented(BattlePlayerData data)
        {
            if (data == null || data.player == null || _battle == null || _room == null ||
                _battle.GetPlayerDataById(data.player.Id) != data) return false;
            foreach (RoomPlayer player in _room.Players) if (player != null && player.Id == data.player.Id) return true;
            return false;
        }
        private bool Eligible(BattlePlayerData data)
        { return Represented(data) && data.player.Id > 0 && data.player.Id != _self && !data.player.IsBot; }
        private static bool Visible(GObject obj)
        {
            if (obj == null || obj.isDisposed || !obj.onStage) return false;
            for (GObject node = obj; node != null; node = node.parent)
                if (node.isDisposed || !node.visible || node.alpha <= .01f) return false;
            return true;
        }
        // Bots cannot get a like, so they have no button.
        private PanelLike ReadLike(BattlePlayerData data)
        {
            if (!_shown || !IsEnabled || data == null || data.player == null) return PanelLike.None;
            long id = data.player.Id;
            if (id == _self) return !Represented(data) ? PanelLike.None : _selfEasterEggLit ? PanelLike.On : PanelLike.Off;
            if (!Eligible(data)) return PanelLike.None;
            return _selection.IsConfirmed(id) || _selection.IsSubmitted(id) ? PanelLike.Sent : _selection.IsSelected(id) ? PanelLike.On : PanelLike.Off;
        }
        private void ClickLike(BattlePlayerData data)
        {
            if (!IsEnabled || data == null || !SyncContext() || !Represented(data)) return;
            long id = data.player.Id;
            if (id == _self)
            {
                _selfEasterEggLit = !_selfEasterEggLit;
                ShowHint(!_selfEasterEggLit ? "已收起自恋小彩蛋" : Bless ? "宝宝你是小猪" : "宝宝你是自恋吗，爱你哦");
                return;
            }
            if (!Eligible(data)) return;
            if (_selection.IsSubmitted(id)) ShowHint("点赞已提交，原版不支持撤回");
            else if (_selection.Toggle(id, true)) UpdateStatus();
        }
        private void ShowHint(string text)
        {
            _status = text;
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            UIManager manager = SimpleSingletonProvider<UIManager>.inst;
            if (manager != null && manager.systemTips != null) manager.systemTips.ShowTips(text);
        }
        private static BattlePlayerData PlayerData(UIBattleSettlement_Com_Item item)
        {
            try { PlayerSettlement value = Settlement(item); return value != null ? value.PlayerData : null; }
            catch { return null; }
        }
        private static PlayerSettlement Settlement(UIBattleSettlement_Com_Item item)
        { return SettlementField != null ? SettlementField.GetValue(item) as PlayerSettlement : null; }
        private static bool Ready(UIBattleSettlement_Com_Item item)
        {
            if (!Visible(item) || !Visible(item.btn_Praise)) return false;
            var button = item.btn_Praise;
            if (button.grayed || (button.isFinish != null && button.isFinish.selectedIndex == 1) || button.onClick.isEmpty || button.onClick.isDispatching) return false;
            for (GObject node = button; node != null; node = node.parent) if (!node.touchable) return false;
            if (BridgeField != null && LockField != null)
            {
                object bridge = BridgeField.GetValue(button.onClick);
                if (bridge != null && (bool)LockField.GetValue(bridge)) return false;
            }
            return true;
        }
        // Whom the player has praised on the page that is shown, by hand or by itself. Works without this module as well.
        internal static void Praised(UIBattleSettlementPanel pages, List<UIBattleSettlement_Com_Item> items, List<long> into)
        {
            items.Clear(); int budget = 4000; FindSettlement(pages, 0, ref budget, items);
            // The page before has a thumb of its own for the only winner. Later ones do not know of it.
            bool winner = pages.com_Winner != null && pages.com_Winner.btn_Praise != null && pages.com_Winner.btn_Praise.grayed;
            foreach (UIBattleSettlement_Com_Item item in items)
            {
                BattlePlayerData data = PlayerData(item);
                if (data == null || data.player == null) continue;
                if (item.btn_Praise != null && item.btn_Praise.isFinish != null && item.btn_Praise.isFinish.selectedIndex == 1 || winner && Settlement(item).IsWinner) into.Add(data.player.Id);
            }
        }
        internal static long WhoIs(UIBattleSettlement_Com_Item item)
        {
            BattlePlayerData data = PlayerData(item);
            return data != null && data.player != null ? data.player.Id : 0;
        }
        private static void FindSettlement(GComponent node, int depth, ref int budget, List<UIBattleSettlement_Com_Item> into)
        {
            if (node == null || node.isDisposed || depth > 16 || budget-- <= 0) return;
            for (int i = 0; i < node.numChildren && budget > 0; i++)
            {
                GObject child = node.GetChildAt(i);
                if (child is UIBattleSettlement_Com_Item item) into.Add(item);
                else if (child is GComponent component) FindSettlement(component, depth + 1, ref budget, into);
            }
        }
        private void SubmitSelected()
        {
            _items.Clear(); int budget = 4000; FindSettlement(GRoot.inst, 0, ref budget, _items);
            foreach (UIBattleSettlement_Com_Item item in _items)
            {
                BattlePlayerData data = PlayerData(item);
                if (!Eligible(data)) continue;
                long id = data.player.Id;
                if (item.btn_Praise != null && item.btn_Praise.isFinish != null && item.btn_Praise.isFinish.selectedIndex == 1)
                { _selection.ObserveNative(id, true); continue; }
                if (!_seenAt.ContainsKey(item)) _seenAt[item] = Time.unscaledTime;
                if (Time.unscaledTime < _sendAt || Time.unscaledTime - _seenAt[item] < .15f || !Ready(item)) continue;
                if (!_selection.Reserve(id, Eligible(data))) continue;
                _sendAt = Time.unscaledTime + .2f;
                item.btn_Praise.onClick.Call();
            }
        }
        private void EnsureDefaultSelections()
        {
            if (!DefaultAllSelected || _battle == null || _battle.PlayerDatas == null) return;
            foreach (BattlePlayerData data in _battle.PlayerDatas)
            {
                if (Eligible(data)) _selection.EnsureDefaultSelected(data.player.Id, true, true);
            }
        }
        private void UpdateStatus()
        {
            bool defaultAll = DefaultAllSelected;
            string where = XingShuMobileUIHelper.IsMobile ? "点左上角的菜单" : "按 Esc 打开菜单";
            _status = _selection.SubmittedCount > 0 ? "本局已尝试提交 " + _selection.SubmittedCount + " 个点赞，以原版结算为准" :
                _selection.PendingCount > 0
                    ? (defaultAll
                        ? "结算时会给 " + _selection.PendingCount + " 位玩家点赞，" + where + "可以改"
                        : "结算时会给选中的 " + _selection.PendingCount + " 位玩家点赞，" + where + "可以改")
                    : (defaultAll
                        ? "本局的点赞已全部取消，" + where + "可以重新选"
                        : "本局默认不点赞，" + where + "可以选人");
        }
        private void Update()
        {
            if (Time.unscaledTime < _scanAt) return;
            _scanAt = Time.unscaledTime + .1f;
            try
            {
                if (!IsEnabled) { _selection.ClearChoices(); _shown = false; _status = "结算自动点赞已关闭"; return; }
                if (!SyncContext()) { _self = 0; _shown = false; _selection.Begin(null, 0); _seenAt.Clear(); _status = "等待真人对局（观战和回放不点赞）"; return; }
                EnsureDefaultSelections();
                _shown = !StreamPrivacyHands.Enabled;
                if (_shown) EscRoster.OfferLike(ReadLike, ClickLike, Bless);
                if (_settlement) SubmitSelected();
                UpdateStatus();
            }
            catch (Exception ex) { _shown = false; _status = "结算自动点赞暂不可用：" + ex.GetType().Name; }
        }
    }
}
