using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Engine-level composable badge host for RoomWait (<see cref="UIRoomPlayer_Com_PlayerLabel"/>),
    /// HeroSelect (<see cref="UIRoomHero_Com_Player"/>), and Battle (<see cref="UIBattleInfo_Button_PlayerInfo"/>)
    /// player cards plus room-top summary banners. HeroSelect is drawn by <see cref="HeroPickView"/>, together with
    /// what XingShu itself shows there.
    /// Allows <c>party-detector</c>, <c>credit-guard</c>, and third-party plugins to mount badges
    /// independently without colliding with each other.
    /// </summary>
    public sealed class PlayerCardBadgeHost : MonoBehaviour
    {
        private const string CardBadgePrefix = "XINGSHU_CardBadge_";
        private const string RoomBannerPrefix = "XINGSHU_RoomBanner_";

        private sealed class CardProviderEntry
        {
            public string Id;
            public int Order;
            public PlayerCardBadgeProvider Provider;
        }

        private sealed class BannerProviderEntry
        {
            public string Id;
            public int Order;
            public RoomBannerProvider Provider;
        }

        private sealed class PillVisual
        {
            public GComponent Host;
            public GComponent Root;
            public GGraph BorderBg;
            public GGraph Bg;
            public GTextField Txt;
            public string LastKey;
        }

        private static readonly object SyncRoot = new object();
        private static readonly List<CardProviderEntry> CardProviders = new List<CardProviderEntry>();
        private static readonly List<BannerProviderEntry> BannerProviders = new List<BannerProviderEntry>();
        private static PlayerCardBadgeHost _instance;

        private readonly Dictionary<string, PillVisual> _cardVisuals = new Dictionary<string, PillVisual>(StringComparer.Ordinal);
        private readonly Dictionary<string, PillVisual> _bannerVisuals = new Dictionary<string, PillVisual>(StringComparer.Ordinal);
        private readonly PanelTagLine[] _battleTags = { new PanelTagLine(), new PanelTagLine(), new PanelTagLine(), new PanelTagLine() };
        private readonly PanelTeamRibbon[] _battleTeams =
        {
            new PanelTeamRibbon(PartyDetectorRuntime.Say), new PanelTeamRibbon(PartyDetectorRuntime.Say),
            new PanelTeamRibbon(PartyDetectorRuntime.Say), new PanelTeamRibbon(PartyDetectorRuntime.Say)
        };
        private readonly HashSet<string> _seenCards = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _seenBanners = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _removeKeys = new List<string>();
        private float _nextTick;

        public static void RegisterCardProvider(string providerId, int order, PlayerCardBadgeProvider provider)
        {
            if (string.IsNullOrEmpty(providerId) || provider == null) return;
            lock (SyncRoot)
            {
                for (int i = CardProviders.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(CardProviders[i].Id, providerId, StringComparison.OrdinalIgnoreCase))
                        CardProviders.RemoveAt(i);
                }
                CardProviders.Add(new CardProviderEntry { Id = providerId, Order = order, Provider = provider });
                CardProviders.Sort((a, b) =>
                {
                    int c = a.Order.CompareTo(b.Order);
                    return c != 0 ? c : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
                });
            }
            EnsureMounted();
        }

        public static void UnregisterCardProvider(string providerId)
        {
            UnregisterCardProviderIfMatch(providerId, null);
        }

        internal static void UnregisterCardProviderIfMatch(string providerId, PlayerCardBadgeProvider expected)
        {
            if (string.IsNullOrEmpty(providerId)) return;
            lock (SyncRoot)
            {
                for (int i = CardProviders.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(CardProviders[i].Id, providerId, StringComparison.OrdinalIgnoreCase)
                        && (expected == null || ReferenceEquals(CardProviders[i].Provider, expected)))
                        CardProviders.RemoveAt(i);
                }
            }
        }

        public static void RegisterBannerProvider(string providerId, int order, RoomBannerProvider provider)
        {
            if (string.IsNullOrEmpty(providerId) || provider == null) return;
            lock (SyncRoot)
            {
                for (int i = BannerProviders.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(BannerProviders[i].Id, providerId, StringComparison.OrdinalIgnoreCase))
                        BannerProviders.RemoveAt(i);
                }
                BannerProviders.Add(new BannerProviderEntry { Id = providerId, Order = order, Provider = provider });
                BannerProviders.Sort((a, b) =>
                {
                    int c = a.Order.CompareTo(b.Order);
                    return c != 0 ? c : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
                });
            }
            EnsureMounted();
        }

        public static void UnregisterBannerProvider(string providerId)
        {
            UnregisterBannerProviderIfMatch(providerId, null);
        }

        internal static void UnregisterBannerProviderIfMatch(string providerId, RoomBannerProvider expected)
        {
            if (string.IsNullOrEmpty(providerId)) return;
            lock (SyncRoot)
            {
                for (int i = BannerProviders.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(BannerProviders[i].Id, providerId, StringComparison.OrdinalIgnoreCase)
                        && (expected == null || ReferenceEquals(BannerProviders[i].Provider, expected)))
                        BannerProviders.RemoveAt(i);
                }
            }
        }

        // For a module that shows something on the screen with the characters without being a provider.
        internal static void Mount() => EnsureMounted();

        private static void EnsureMounted()
        {
            if (_instance != null) return;
            try
            {
                GameObject host = XSRuntimeBridge.GetCanonicalHostObject();
                if (host != null && host.GetComponent<PlayerCardBadgeHost>() == null)
                {
                    _instance = host.AddComponent<PlayerCardBadgeHost>();
                }
            }
            catch
            {
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
        }

        private void OnDestroy()
        {
            DisposeAll(_cardVisuals);
            DisposeAll(_bannerVisuals);
            ClearBattleTags();
            HeroPickView.Close();
            if (_instance == this) _instance = null;
        }

        private void LateUpdate() => HeroPickView.Tick();

        private void Update()
        {
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 0.18f;

            CardProviderEntry[] cardSnap;
            BannerProviderEntry[] bannerSnap;
            lock (SyncRoot)
            {
                cardSnap = CardProviders.ToArray();
                bannerSnap = BannerProviders.ToArray();
            }

            if (cardSnap.Length == 0 && bannerSnap.Length == 0)
            {
                if (_cardVisuals.Count > 0) DisposeAll(_cardVisuals);
                if (_bannerVisuals.Count > 0) DisposeAll(_bannerVisuals);
                ClearBattleTags();
                return;
            }

            _seenCards.Clear();
            _seenBanners.Clear();

            try
            {
                GComponent bannerHost = null;
                PlayerCardScene? bannerScene = null;

                if (SimpleSingletonProvider<UIManager>.hasInstance && SimpleSingletonProvider<UIManager>.inst != null)
                {
                    object current = SimpleSingletonProvider<UIManager>.inst.currentPanel;
                    if (current is RoomWaitPanel waitPanel && waitPanel.UIObject != null && !waitPanel.UIObject.isDisposed)
                    {
                        bannerHost = waitPanel.UIObject;
                        bannerScene = PlayerCardScene.RoomWait;
                        UICom_RoomPlayer comPlayer = waitPanel.UIObject.com_Player as UICom_RoomPlayer;
                        if (comPlayer != null && comPlayer.list_playerWait != null && !comPlayer.list_playerWait.isDisposed)
                        {
                            GList list = comPlayer.list_playerWait;
                            for (int i = 0; i < list.numChildren; i++)
                            {
                                UIRoomPlayer_Com_PlayerLabel card = list.GetChildAt(i) as UIRoomPlayer_Com_PlayerLabel;
                                if (card == null || card.isDisposed || !card.visible || card.playerInfo == null || card.playerInfo.Id <= 0) continue;
                                RenderCardStack(card, card.playerInfo.Id, PlayerCardScene.RoomWait, cardSnap);
                            }
                        }
                    }
                }

                RenderBattleTags(cardSnap);

                if (bannerHost != null && bannerScene.HasValue && bannerSnap.Length > 0)
                {
                    RenderBannerStack(bannerHost, bannerScene.Value, bannerSnap);
                }
            }
            catch
            {
            }

            CleanupUnseen(_cardVisuals, _seenCards);
            CleanupUnseen(_bannerVisuals, _seenBanners);
        }

        // Null if this provider has nothing to say about the player.
        private static PlayerCardBadgeSpec Ask(CardProviderEntry entry, long playerId, PlayerCardScene scene)
        {
            try
            {
                PlayerCardBadgeSpec spec = entry.Provider(playerId, scene);
                return spec == null || string.IsNullOrEmpty(spec.Text) ? null : spec;
            }
            catch
            {
                return null;
            }
        }

        // What plugins say about a player on the screen with the characters. What our own two
        // modules know is told by them.
        internal static void Tell(long playerId, List<PickTag> tags)
        {
            CardProviderEntry[] providers;
            lock (SyncRoot) providers = CardProviders.ToArray();
            foreach (CardProviderEntry entry in providers)
            {
                if (entry.Id == PartyDetectorRuntime.ProviderId || entry.Id == PartyDetectorRuntime.ToolProviderId) continue;
                PlayerCardBadgeSpec spec = Ask(entry, playerId, PlayerCardScene.HeroSelect);
                if (spec != null) tags.Add(Tag(spec.Text, spec.Tooltip, spec.BackgroundColor, spec.TextColor));
            }
        }

        // The same about the whole room, by the id of whoever says it.
        internal static void TellRoom(List<KeyValuePair<string, PickTag>> rows)
        {
            BannerProviderEntry[] providers;
            lock (SyncRoot) providers = BannerProviders.ToArray();
            foreach (BannerProviderEntry entry in providers)
            {
                RoomBannerSpec spec;
                try
                {
                    spec = entry.Provider(PlayerCardScene.HeroSelect);
                }
                catch
                {
                    continue;
                }
                if (spec == null || string.IsNullOrEmpty(spec.Text)) continue;
                rows.Add(new KeyValuePair<string, PickTag>(entry.Id, Tag(spec.Text, null, spec.BackgroundColor, spec.TextColor)));
            }
        }

        // Plates are never clear there: what lies under them is a picture.
        private static PickTag Tag(string words, string say, Color back, Color text) => new PickTag
        {
            Words = words.Replace("\r", "").Replace('\n', ' '), Say = say, Ink = Rgb(text),
            Face = StatsInk.Mix(PanelInk.Plate, Rgb(back), Mathf.Clamp01(back.a))
        };

        private static int Rgb(Color color)
        {
            Color32 c = color;
            return c.r << 16 | c.g << 8 | c.b;
        }

        // The player cards of a match: who came together at the left edge of the screen, and
        // what plugins have to say in tags behind the strip.
        private void RenderBattleTags(CardProviderEntry[] providers)
        {
            if (!PlayerPanelRows.Look()) return;
            bool any = false;
            for (int i = 0; i < _battleTags.Length; i++)
            {
                PanelRow row = PlayerPanelRows.All[i];
                PanelTagLine line = _battleTags[i];
                PlayerCardBadgeSpec team = null;
                line.Begin();
                // As in the room: nobody is asked about a player without an account.
                for (int k = 0; row.Shown && row.Id > 0L && k < providers.Length; k++)
                {
                    PlayerCardBadgeSpec spec = Ask(providers[k], row.Id, PlayerCardScene.Battle);
                    if (spec == null) continue;
                    if (providers[k].Id == PartyDetectorRuntime.ProviderId) team = spec;
                    else line.Add(spec.Text, spec.BackgroundColor, spec.TextColor, spec.Tooltip);
                }
                any |= line.End(row);
                if (team == null) _battleTeams[i].Hide();
                else _battleTeams[i].Show(row, team.Text, team.BackgroundColor, team.TextColor);
                any |= team != null;
            }
            // Makes room for them beside the native parts of the cards.
            if (any) PlayerPanelRows.Find();
        }

        private void ClearBattleTags()
        {
            foreach (PanelTagLine line in _battleTags) line.Clear();
            foreach (PanelTeamRibbon team in _battleTeams) team.Clear();
        }

        private void RenderCardStack(GComponent card, long playerId, PlayerCardScene scene, CardProviderEntry[] providers)
        {
            const int fontSize = 15;
            const float pillH = 26f, horizPad = 16f;
            float cardW = Math.Max(80f, card.width), stackOffsetY = 8f;

            for (int i = 0; i < providers.Length; i++)
            {
                PlayerCardBadgeSpec spec = Ask(providers[i], playerId, scene);
                if (spec == null) continue;

                string key = providers[i].Id + "|" + (int)scene + "|" + card.id;
                _seenCards.Add(key);

                PillVisual vis = EnsureVisual(_cardVisuals, key, card, CardBadgePrefix + providers[i].Id, fontSize);
                ApplyPillStyle(vis, spec.Text, spec.BackgroundColor, spec.BorderColor, spec.TextColor, pillH, fontSize, horizPad);

                vis.Root.SetXY(Math.Max(8f, cardW - vis.Root.width - 10f), stackOffsetY);
                stackOffsetY += pillH + 4f;

                if (card.numChildren > 0 && card.GetChildIndex(vis.Root) < card.numChildren - 1)
                {
                    card.SetChildIndex(vis.Root, card.numChildren - 1);
                }
            }
        }

        private void RenderBannerStack(GComponent panelUi, PlayerCardScene scene, BannerProviderEntry[] providers)
        {
            const float bannerH = 32f;
            const int fontSize = 16;
            float y = 76f;

            // Anchor below CreditGuard's warning banner if one is visible.
            try
            {
                GObject creditWarn = panelUi.GetChild("XINGSHU_RoomLowCreditBanner");
                if (creditWarn != null && !creditWarn.isDisposed && creditWarn.visible)
                {
                    y = Math.Max(y, creditWarn.y + creditWarn.height + 6f);
                }
            }
            catch { }

            float panelW = Math.Max(640f, panelUi.width);
            for (int i = 0; i < providers.Length; i++)
            {
                RoomBannerSpec spec = null;
                try
                {
                    spec = providers[i].Provider(scene);
                }
                catch
                {
                    spec = null;
                }
                if (spec == null || string.IsNullOrEmpty(spec.Text)) continue;

                string key = providers[i].Id + "|" + (int)scene + "|" + panelUi.id;
                _seenBanners.Add(key);

                PillVisual vis = EnsureVisual(_bannerVisuals, key, panelUi, RoomBannerPrefix + providers[i].Id, fontSize);
                ApplyPillStyle(vis, spec.Text, spec.BackgroundColor, spec.BorderColor, spec.TextColor, bannerH, fontSize, 24f);

                float x = Math.Max(16f, (panelW - vis.Root.width) * 0.5f);
                vis.Root.SetXY(x, y);
                if (panelUi.numChildren > 0 && panelUi.GetChildIndex(vis.Root) < panelUi.numChildren - 1)
                {
                    panelUi.SetChildIndex(vis.Root, panelUi.numChildren - 1);
                }
                y += bannerH + 6f;
            }
        }

        private static PillVisual EnsureVisual(Dictionary<string, PillVisual> map, string key, GComponent host, string childName, int fontSize)
        {
            PillVisual vis;
            if (!map.TryGetValue(key, out vis) || vis.Root == null || vis.Root.isDisposed || vis.Host != host || vis.Root.parent != host)
            {
                if (vis != null) DisposePill(vis);
                vis = new PillVisual { Host = host };
                vis.Root = new GComponent
                {
                    name = childName,
                    touchable = false,
                    opaque = false,
                };
                vis.BorderBg = new GGraph { touchable = false };
                vis.Bg = new GGraph { touchable = false };
                vis.Txt = new GTextField
                {
                    touchable = false,
                    autoSize = AutoSizeType.Both,
                    singleLine = true,
                    UBBEnabled = true,
                    stroke = 1.5f,
                    strokeColor = new Color(0.08f, 0.08f, 0.12f, 0.96f),
                };
                TextFormat fmt = vis.Txt.textFormat;
                fmt.font = PanelLabel.Words;
                fmt.size = fontSize;
                fmt.bold = true;
                fmt.color = Color.white;
                vis.Txt.textFormat = fmt;
                vis.Root.AddChild(vis.BorderBg);
                vis.Root.AddChild(vis.Bg);
                vis.Root.AddChild(vis.Txt);
                host.AddChild(vis.Root);
                map[key] = vis;
            }
            return vis;
        }

        private static void ApplyPillStyle(
            PillVisual vis,
            string text,
            Color bg,
            Color border,
            Color textColor,
            float height,
            int fontSize,
            float horizPad)
        {
            string sig = text + "|" + bg.GetHashCode() + "|" + border.GetHashCode() + "|" + textColor.GetHashCode() + "|" + fontSize;
            if (string.Equals(vis.LastKey, sig, StringComparison.Ordinal)) return;
            vis.LastKey = sig;

            TextFormat fmt = vis.Txt.textFormat;
            fmt.size = fontSize;
            fmt.color = textColor;
            fmt.bold = true;
            vis.Txt.textFormat = fmt;
            vis.Txt.text = text;

            float w = Math.Max(48f, vis.Txt.width + horizPad);
            float outerR = height * 0.45f;
            float innerW = Math.Max(2f, w - 2f);
            float innerH = Math.Max(2f, height - 2f);
            float innerR = Math.Max(1f, outerR - 1f);
            vis.Root.SetSize(w, height);
            vis.BorderBg.DrawRoundRect(w, height, border, new[] { outerR, outerR, outerR, outerR });
            vis.BorderBg.SetXY(0f, 0f);
            vis.Bg.DrawRoundRect(innerW, innerH, bg, new[] { innerR, innerR, innerR, innerR });
            vis.Bg.SetXY(1f, 1f);
            vis.Txt.SetXY((w - vis.Txt.width) * 0.5f, Math.Max(0f, (height - vis.Txt.height) * 0.5f));
        }

        private void CleanupUnseen(Dictionary<string, PillVisual> map, HashSet<string> seen)
        {
            _removeKeys.Clear();
            foreach (var kv in map)
            {
                if (!seen.Contains(kv.Key) || kv.Value == null || kv.Value.Host == null || kv.Value.Host.isDisposed)
                {
                    _removeKeys.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeKeys.Count; i++)
            {
                string k = _removeKeys[i];
                if (map.TryGetValue(k, out PillVisual vis))
                {
                    DisposePill(vis);
                    map.Remove(k);
                }
            }
        }

        private static void DisposeAll(Dictionary<string, PillVisual> map)
        {
            foreach (var kv in map)
            {
                DisposePill(kv.Value);
            }
            map.Clear();
        }

        private static void DisposePill(PillVisual vis)
        {
            if (vis == null) return;
            try
            {
                if (vis.Root != null && !vis.Root.isDisposed) vis.Root.Dispose();
            }
            catch { }
        }
    }
}
