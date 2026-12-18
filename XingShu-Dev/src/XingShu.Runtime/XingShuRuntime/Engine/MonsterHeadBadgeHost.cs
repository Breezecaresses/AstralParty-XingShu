using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Engine-level composable badge host rendered directly above each live monster's nameplate.
    /// Any built-in module (e.g. <c>monster-status</c>, <c>knockback-preview</c>) or third-party
    /// <see cref="IXingShuPlugin"/> may register an independent provider without coupling to one another.
    /// Supports compact 2-row grouping: providers with <c>order &lt; 10</c> populate the top stats line
    /// (e.g. HP/ATK/DEF/Counter) while providers with <c>order &gt;= 10</c> join on the secondary line
    /// (e.g. Knockback · Cooldown). When only one group has content, the capsule collapses to a single line.
    /// Uses the canonical <c>XINGSHU_MonsterStatusBack</c> node name so <c>MonsterTargetRuntime</c>
    /// automatically anchors cleanly above it.
    /// </summary>
    public sealed class MonsterHeadBadgeHost : MonoBehaviour
    {
        internal const string BackChildName = "XINGSHU_MonsterStatusBack";
        internal const string TextChildName = "XINGSHU_MonsterStatus";

        private sealed class ProviderEntry
        {
            public string Id;
            public int Order;
            public MonsterHeadBadgeProvider Provider;
        }

        private sealed class BadgeVisual
        {
            public GGraph Back;
            public GTextField Text;
            public string LastMarkup;
        }

        private static readonly object Sync = new object();
        private static readonly List<ProviderEntry> Providers = new List<ProviderEntry>();
        private static MonsterHeadBadgeHost _instance;

        private readonly Dictionary<GTextField, BadgeVisual> _visuals = new Dictionary<GTextField, BadgeVisual>();
        private readonly HashSet<GTextField> _seen = new HashSet<GTextField>();
        private readonly List<GTextField> _remove = new List<GTextField>();
        private readonly StringBuilder _topRow = new StringBuilder(96);
        private readonly StringBuilder _botRow = new StringBuilder(96);
        private readonly StringBuilder _sb = new StringBuilder(160);

        public static void RegisterProvider(string providerId, int order, MonsterHeadBadgeProvider provider)
        {
            if (string.IsNullOrEmpty(providerId) || provider == null) return;
            lock (Sync)
            {
                for (int i = 0; i < Providers.Count; i++)
                {
                    if (string.Equals(Providers[i].Id, providerId, StringComparison.Ordinal))
                    {
                        Providers[i].Order = order;
                        Providers[i].Provider = provider;
                        SortProvidersLocked();
                        EnsureHostIfReady();
                        return;
                    }
                }
                Providers.Add(new ProviderEntry { Id = providerId, Order = order, Provider = provider });
                SortProvidersLocked();
                EnsureHostIfReady();
            }
        }

        public static void UnregisterProvider(string providerId)
        {
            UnregisterProviderIfMatch(providerId, null);
        }

        internal static void UnregisterProviderIfMatch(string providerId, MonsterHeadBadgeProvider expected)
        {
            if (string.IsNullOrEmpty(providerId)) return;
            lock (Sync)
            {
                for (int i = Providers.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Providers[i].Id, providerId, StringComparison.Ordinal)
                        && (expected == null || ReferenceEquals(Providers[i].Provider, expected)))
                    {
                        Providers.RemoveAt(i);
                    }
                }
            }
        }

        public static int ProviderCount
        {
            get
            {
                lock (Sync) return Providers.Count;
            }
        }

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            if (host.GetComponent<MonsterHeadBadgeHost>() == null)
            {
                _instance = host.AddComponent<MonsterHeadBadgeHost>();
            }
        }

        private static void EnsureHostIfReady()
        {
            if (_instance != null) return;
            try
            {
                GameObject host = XingShu.Runtime.XingShuRuntimeHost.Instance != null
                    ? XingShu.Runtime.XingShuRuntimeHost.Instance.HostObject
                    : null;
                if (host != null && host.GetComponent<MonsterHeadBadgeHost>() == null)
                {
                    _instance = host.AddComponent<MonsterHeadBadgeHost>();
                }
            }
            catch
            {
            }
        }

        private static void SortProvidersLocked()
        {
            Providers.Sort((a, b) =>
            {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Id, b.Id);
            });
        }

        private void Awake()
        {
            _instance = this;
        }

        private void OnDestroy()
        {
            DisposeAllVisuals();
            if (_instance == this) _instance = null;
        }

        private void LateUpdate()
        {
            ProviderEntry[] snapshot;
            lock (Sync)
            {
                if (Providers.Count == 0)
                {
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }
                snapshot = Providers.ToArray();
            }

            try
            {
                if (!SimpleSingletonProvider<SceneManager>.hasInstance ||
                    SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
                    SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle ||
                    !SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }

                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var players = battle?.PlayerDatas;
                if (players == null)
                {
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }

                _seen.Clear();
                for (int i = 0; i < players.Count; i++)
                {
                    BattlePlayerData pd = players[i];
                    if (pd == null || pd.player == null || pd.characterType != CharacterType.Monster) continue;
                    if (pd.Property == null || pd.Property.HP == null || pd.Property.HP.Value <= 0) continue;
                    if (pd.CharacterInst == null || pd.CharacterInst.window == null || pd.CharacterInst.window.Com_AttrInfo == null) continue;

                    GTextField anchor = pd.CharacterInst.window.Com_AttrInfo.txt_Name;
                    if (anchor == null || anchor.isDisposed || anchor.parent == null) continue;

                    _topRow.Length = 0;
                    _botRow.Length = 0;
                    for (int p = 0; p < snapshot.Length; p++)
                    {
                        string seg = null;
                        try
                        {
                            seg = snapshot[p].Provider(pd);
                        }
                        catch
                        {
                            seg = null;
                        }
                        if (string.IsNullOrEmpty(seg)) continue;
                        StringBuilder targetRow = snapshot[p].Order < 10 ? _topRow : _botRow;
                        if (targetRow.Length > 0) targetRow.Append("  [color=#D1D5DF]·[/color]  ");
                        targetRow.Append(seg);
                    }

                    _sb.Length = 0;
                    if (_topRow.Length > 0) _sb.Append(_topRow);
                    if (_botRow.Length > 0)
                    {
                        if (_sb.Length > 0) _sb.Append('\n');
                        _sb.Append(_botRow);
                    }

                    if (_sb.Length == 0) continue;
                    _seen.Add(anchor);
                    RenderBadge(anchor, _sb.ToString());
                }

                CleanupUnseen();
            }
            catch
            {
            }
        }

        private void RenderBadge(GTextField anchor, string markup)
        {
            BadgeVisual vis;
            if (!_visuals.TryGetValue(anchor, out vis) || vis.Text == null || vis.Text.isDisposed || vis.Text.parent != anchor.parent ||
                vis.Back == null || vis.Back.isDisposed || vis.Back.parent != anchor.parent)
            {
                if (vis != null) DisposeVisual(vis);
                vis = new BadgeVisual();
                vis.Back = new GGraph { name = BackChildName, touchable = false };
                anchor.parent.AddChild(vis.Back);
                vis.Text = new GTextField
                {
                    name = TextChildName,
                    touchable = false,
                    autoSize = AutoSizeType.Both,
                    singleLine = true,
                    UBBEnabled = true,
                    stroke = 0f,
                };
                anchor.parent.AddChild(vis.Text);
                _visuals[anchor] = vis;
            }

            bool multiLine = markup.IndexOf('\n') >= 0;
            if (vis.Text.singleLine == multiLine)
            {
                vis.Text.singleLine = !multiLine;
            }

            TextFormat fmt = vis.Text.textFormat;
            int size = Mathf.Clamp(Mathf.RoundToInt(anchor.textFormat.size * (multiLine ? 0.88f : 0.95f)), 20, 32);
            int lineSpacing = multiLine ? 2 : 0;
            if (fmt.size != size || fmt.font != anchor.textFormat.font || fmt.lineSpacing != lineSpacing)
            {
                fmt.size = size;
                fmt.font = anchor.textFormat.font;
                fmt.lineSpacing = lineSpacing;
                vis.Text.textFormat = fmt;
            }
            if (!string.Equals(vis.LastMarkup, markup, StringComparison.Ordinal))
            {
                vis.Text.text = markup;
                vis.LastMarkup = markup;
            }

            float width = vis.Text.width + 12f;
            float height = vis.Text.height + 6f;
            if (!Mathf.Approximately(vis.Back.width, width) || !Mathf.Approximately(vis.Back.height, height))
            {
                vis.Back.DrawRoundRect(width, height, new Color(0.055f, 0.065f, 0.09f, 0.84f), new[] { 6f, 6f, 6f, 6f });
            }
            vis.Back.SetXY(anchor.x - 2f, anchor.y - height - 4f);
            vis.Text.SetXY(vis.Back.x + 6f, vis.Back.y + 3f);
            vis.Text.visible = anchor.visible;
            vis.Text.alpha = anchor.alpha;
            vis.Back.visible = anchor.visible;
            vis.Back.alpha = anchor.alpha;
        }

        private void CleanupUnseen()
        {
            _remove.Clear();
            foreach (var kv in _visuals)
            {
                if (kv.Key == null || kv.Key.isDisposed || !_seen.Contains(kv.Key))
                {
                    _remove.Add(kv.Key);
                }
            }
            for (int i = 0; i < _remove.Count; i++)
            {
                GTextField key = _remove[i];
                if (_visuals.TryGetValue(key, out BadgeVisual vis))
                {
                    DisposeVisual(vis);
                    _visuals.Remove(key);
                }
            }
        }

        private void DisposeAllVisuals()
        {
            foreach (var kv in _visuals)
            {
                DisposeVisual(kv.Value);
            }
            _visuals.Clear();
        }

        private static void DisposeVisual(BadgeVisual vis)
        {
            if (vis == null) return;
            try { if (vis.Text != null && !vis.Text.isDisposed) vis.Text.Dispose(); } catch { }
            try { if (vis.Back != null && !vis.Back.isDisposed) vis.Back.Dispose(); } catch { }
        }
    }
}
