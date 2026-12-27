using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using XingShuRuntime.Engine;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Contract implemented by external optimization mods or third-party XingShu plugins
    /// that mount a custom settings page into the built-in Function Center.
    /// </summary>
    public interface IXingShuExternalPage
    {
        string Id { get; }
        string Title { get; }
        string Category { get; }
        string Subtitle { get; }
        int Order { get; }
        bool IsAvailable();
        void BuildContent(GameObject parent);
        void OnSync();
    }

    internal sealed class DelegateExternalPage : IXingShuExternalPage
    {
        private readonly Func<bool> _isAvailable;
        private readonly Action<GameObject> _buildContent;
        private readonly Action _onSync;

        public string Id { get; }
        public string Title { get; }
        public string Category { get; }
        public string Subtitle { get; }
        public int Order { get; }

        internal DelegateExternalPage(
            string id,
            string title,
            string category,
            string subtitle,
            int order,
            Func<bool> isAvailable,
            Action<GameObject> buildContent,
            Action onSync)
        {
            Id = id ?? "";
            Title = title ?? "";
            Category = string.IsNullOrEmpty(category) ? "扩展插件" : category;
            Subtitle = subtitle ?? "";
            Order = order;
            _isAvailable = isAvailable;
            _buildContent = buildContent;
            _onSync = onSync;
        }

        public bool IsAvailable() => _isAvailable == null || _isAvailable();

        public void BuildContent(GameObject parent) => _buildContent?.Invoke(parent);

        public void OnSync() => _onSync?.Invoke();
    }

    /// <summary>
    /// Public thread-safe registry and glass UI helper surface for external optimization mods
    /// and plugins targeting the XingShu v2 Glassmorphism Function Center framework.
    /// Kept free of desktop P/Invoke so both PC and Android plugins share one API.
    /// </summary>
    public static class XingShuCenterPluginHost
    {
        private static readonly object SyncRoot = new object();
        private static readonly List<IXingShuExternalPage> Pages = new List<IXingShuExternalPage>();
        private static readonly Dictionary<string, object> Owners = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        [ThreadStatic] private static int _batchDepth;
        [ThreadStatic] private static bool _pending;
        [ThreadStatic] private static bool _notifying;

        public static event Action PagesChanged;

        internal static void BeginPageUpdate() => _batchDepth++;

        internal static void EndPageUpdate(bool published)
        {
            if (--_batchDepth != 0) return;
            if (!published) _pending = false;
            else if (_pending) NotifyPagesChanged();
        }

        private static void NotifyPagesChanged()
        {
            _pending = true;
            if (_batchDepth > 0 || _notifying) return;
            _notifying = true;
            try
            {
                // A page may register another page during BuildContent. Drain
                // after the current view finished, without recursive UI rebuilds.
                for (int pass = 0; _pending; pass++)
                {
                    if (pass >= 8) throw new InvalidOperationException("插件页面反复注册，已停止重复刷新。");
                    _pending = false;
                    PagesChanged?.Invoke();
                }
            }
            finally { _notifying = false; _pending = false; }
        }

        public static void RegisterPage(IXingShuExternalPage page)
        {
            if (page == null || string.IsNullOrEmpty(page.Id) || string.IsNullOrEmpty(page.Title))
                return;

            lock (SyncRoot)
            {
                if (Owners.TryGetValue(page.Id, out object previous))
                    XingShuPluginEngine.CheckRegistrationOwner(previous, page.Id);
                for (int i = Pages.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Pages[i].Id, page.Id, StringComparison.OrdinalIgnoreCase))
                        Pages.RemoveAt(i);
                }
                Pages.Add(page);
                Owners[page.Id] = XingShuPluginEngine.RegistrationOwner;
                Pages.Sort(ComparePages);
            }
            NotifyPagesChanged();
        }

        public static void RegisterSimplePage(
            string id,
            string title,
            string category,
            string subtitle,
            int order,
            Action<GameObject> buildContent,
            Action onSync = null,
            Func<bool> isAvailable = null)
        {
            RegisterPage(new DelegateExternalPage(id, title, category, subtitle, order, isAvailable, buildContent, onSync));
        }

        internal static IXingShuExternalPage RegisterSimplePageTracked(
            string id,
            string title,
            string category,
            string subtitle,
            int order,
            Action<GameObject> buildContent,
            Action onSync = null,
            Func<bool> isAvailable = null)
        {
            var page = new DelegateExternalPage(id, title, category, subtitle, order, isAvailable, buildContent, onSync);
            RegisterPage(page);
            return page;
        }

        public static bool UnregisterPage(string id)
        {
            return UnregisterPageIfMatch(id, null);
        }

        internal static bool UnregisterPageIfMatch(string id, IXingShuExternalPage expectedPage)
        {
            if (string.IsNullOrEmpty(id)) return false;
            bool removed = false;
            lock (SyncRoot)
            {
                Owners.TryGetValue(id, out object owner);
                for (int i = Pages.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Pages[i].Id, id, StringComparison.OrdinalIgnoreCase)
                        && (expectedPage == null ? XingShuPluginEngine.CanUnregisterOwner(owner)
                            : ReferenceEquals(Pages[i], expectedPage)))
                    {
                        Pages.RemoveAt(i);
                        Owners.Remove(id);
                        removed = true;
                    }
                }
            }
            if (removed) NotifyPagesChanged();
            return removed;
        }

        public static IXingShuExternalPage[] GetPagesSnapshot()
        {
            lock (SyncRoot)
            {
                return Pages.ToArray();
            }
        }

        // Who registered the page. For XingShuPluginEngine.RecordOfOwner.
        internal static object OwnerOf(string id)
        {
            lock (SyncRoot)
            {
                return id != null && Owners.TryGetValue(id, out object owner) ? owner : null;
            }
        }

        private static int ComparePages(IXingShuExternalPage a, IXingShuExternalPage b)
        {
            int c = a.Order.CompareTo(b.Order);
            return c != 0 ? c : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
        }

        // ---- Reusable builder primitives for external plugin authors ----

        public static ScrollRect CreatePageScrollContainer(GameObject parent, string name, out GameObject content)
        {
            return XingShuViewCardHelper.CreatePageScroll(parent, name, out content);
        }

        public static GameObject CreateCard(GameObject scrollContent, string name, float height, bool accentHeader = false)
        {
            return XingShuViewCardHelper.CreateCardContainer(scrollContent, name, height, accentHeader);
        }

        public static Text CreateLabel(
            GameObject card,
            string name,
            string text,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            FontStyle style = FontStyle.Normal)
        {
            return XingShuUIFactory.CreateText(card, name, text, fontSize, color, alignment, style);
        }

        public static Toggle CreateToggle(GameObject card, string name, string label, bool initialValue, Action<bool> onValueChanged)
        {
            return XingShuUIFactory.CreateToggle(card, name, label, initialValue, onValueChanged);
        }

        public static Button CreateButton(GameObject card, string name, string label, Action onClick, float width = 148f, float height = 36f, int fontSize = 13)
        {
            return XingShuViewCardHelper.CreateActionButton(card, name, label, onClick, width, height, fontSize);
        }

        public static Slider CreateSlider(GameObject card, string name, float min, float max, float initial, Action<float> onChanged)
        {
            return XingShuUIFactory.CreateSlider(card, name, min, max, initial, onChanged);
        }
    }
}
