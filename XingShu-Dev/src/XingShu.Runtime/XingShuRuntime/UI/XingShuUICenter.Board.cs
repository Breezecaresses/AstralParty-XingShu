using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// The two looks of the centre on a computer, tiles and beside. CenterWindow decides what there is to see and what a
    /// click does; this part gives it a canvas, the mouse and the time, and shows the pages of the full settings in it.
    /// </summary>
    internal sealed partial class XingShuUICenter
    {
        // Things outside of the window can change what it shows, for example a key that switches a feature.
        private const float LookAgainSeconds = .8f;
        private const int FramesBetweenPictures = 6;

        private CenterGame _boardGame;
        private CenterWindow _board;
        private CenterCanvas _boardCanvas;
        private RectTransform _boardPageRt;
        private GameObject _boardPageRoot;
        private IXingShuExternalPage _boardExternal;
        private bool _boardPageShown, _boardQuick, _boardTune, _tuneFromCentre, _boardAnew, _boardModules, _wasTypedInto;
        private float _boardIn;
        private Rect _boardCovers, _boardNews;
        private int _lastBoardCoreUpdaterRevision = -1;
        private static int _prepareIn;

        /// <summary>The new looks are in use.</summary>
        internal static bool BoardActive => Instance != null && Instance._board != null;

        /// <summary>The centre lies over the play. Beside it, or while it steps aside for a moment, the play can be seen.</summary>
        internal static bool Covers => IsOpen && !(BoardActive && Instance._board.LetsSee);

        /// <summary>Somebody is setting things up: the centre is open, over the play or beside it, or parts are being put in place.</summary>
        internal static bool SettingUp => IsOpen || BoardActive && Instance._board.PlacingNow;

        /// <summary>The mouse or active touch is over the window, or over something it says.</summary>
        internal static bool UnderPointer
        {
            get
            {
                if (!BoardActive) return false;
                if (Input.touchCount > 0)
                {
                    for (int i = 0; i < Input.touchCount; i++)
                    {
                        Vector2 p = Input.GetTouch(i).position;
                        var tp = new Vector2(p.x, Screen.height - p.y);
                        if (Instance._boardCovers.Contains(tp) || Instance._boardNews.Contains(tp)) return true;
                    }
                }
                Vector3 pointer = Input.mousePosition;
                var at = new Vector2(pointer.x, Screen.height - pointer.y);
                return Instance._boardCovers.Contains(at) || Instance._boardNews.Contains(at);
            }
        }

        private void BuildBoardCanvas()
        {
            // Only the touch layout has a page behind this key.
            XingShuHotkeys.Leave(XingShuShortcut.ModsPanel);
            // Initialize the dark board comic palette immediately so any legacy full page
            // or economy panel querying IsDarkSurfaceActive before AssistBallGUI gets dark surfaces.
            XingShuComicSkin.RefreshPaletteFromConfig();
            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;
            _lastSafeScreenRect = XingShuMobileUIHelper.SafeScreenRect;
            _lastBoardCoreUpdaterRevision = AndroidCoreHotUpdater.Revision;
            GameObject canvasGo = new GameObject("XINGSHU_UICenter_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 31000;
            _canvas.pixelPerfect = false;

            float ss = ComputeCanvasSupersample(Screen.height);
            CanvasScaler scaler = _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            _raycaster = canvasGo.AddComponent<GraphicRaycaster>();
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            GameObject room = XingShuUIFactory.CreateUIObject("Board", canvasGo);
            var middle = new Vector2(.5f, .5f);
            _logicalRootRt = Place(room, middle, middle, middle, Vector2.zero, new Vector2(1920f, 1080f));
            FitBoard();

            CenterType.Begin(_logicalRootRt);
            _boardCanvas = new CenterCanvas(_logicalRootRt);
            _contentArea = null;
            _tabViews.Clear();
            _boardPageRt = null;
            _boardPageRoot = null;
            _boardExternal = null;
            _boardPageShown = false;
            if (_board == null)
            {
                _boardGame = new CenterGame(this);
                _board = new CenterWindow(_boardGame);
            }
            else
            {
                _boardGame.Bind();
                _board.ClosePage();
            }
            ChooseSomething();
            _board.Stale = true;
        }

        // The feature that was chosen may not be there any more, or never was.
        private void ChooseSomething()
        {
            _boardGame.Refresh();
            string now = _board.Chosen;
            if (now.Length == 0 || now == CenterWindow.LookPage || now == CenterWindow.KeysPage || _board.Find(now) != null) return;
            List<CenterFeature> shown = _board.Shown();
            if (shown.Count > 0) _board.Choose(shown[0].Id);
        }

        private void FitBoard()
        {
            if (_canvasScaler == null || _logicalRootRt == null || Screen.height <= 0) return;
            float ss = ComputeCanvasSupersample(Screen.height);
            _canvasScaler.referenceResolution = new Vector2(1920f / ss, 1080f / ss);
            _logicalRootRt.sizeDelta = new Vector2(Screen.width * 1080f / Screen.height, 1080f);
            _logicalRootRt.localScale = Vector3.one / ss;
        }

        // ── Opening and closing ──

        private void SetBoardOpen(bool open)
        {
            if (!open) XingShuHotkeys.CancelCapture();
            else
            {
                LeaveTune(false);
                if (_board.PlacingNow) _board.SavePlacing();
                XingShuCentralInputManager.EnsureEventSystemAvailable("XingShu.UICenter");
                AssistBallGUI.Instance?.SetMenuOpen(false);
            }
            _isOpen = open;
            _board.Open = open;
            if (!open)
            {
                DropSelection();
                _board.Leave();
            }
            _board.Stale = true;
            ShowBoard();
        }

        /// <summary>The small panel of the ball. The place is that of the ball, in shares of the screen from the upper left corner.</summary>
        internal static void SetQuickOpen(bool open, Rect ball)
        {
            if (!BoardActive) return;
            XingShuUICenter center = Instance;
            if (open)
            {
                center.LeaveTune(false);
                XingShuCentralInputManager.EnsureEventSystemAvailable("XingShu.UICenter");
                center._board.PlaceQuick(ball.x, ball.y, ball.width, ball.height);
                center._board.Stale = true;
            }
            if (center._boardQuick == open && center._board.QuickOpen == open) return;
            center._boardQuick = center._board.QuickOpen = open;
            center._board.Stale = true;
            center.ShowBoard();
        }

        private float _quickLooked;

        /// <summary>The switches of the small panel, also while it is closed. Null without the new looks.</summary>
        internal static List<KeyValuePair<CenterFeature, bool>> QuickSwitches()
        {
            if (!BoardActive) return null;
            XingShuUICenter center = Instance;
            // Every drawing does this. Without one it is not done for a long time.
            if (Mathf.Abs(Time.unscaledTime - center._quickLooked) >= LookAgainSeconds)
            {
                center._quickLooked = Time.unscaledTime;
                center._boardGame.Forget();
            }
            return center._board.QuickNow();
        }

        internal static void TurnSwitch(string id, bool on)
        {
            if (!BoardActive) return;
            Instance._boardGame.Forget();
            Instance._board.Turn(id, on);
        }

        // The module stays in the game when it is turned off in the launcher meanwhile, but is not offered any more.
        private bool CanTune => VoiceSubtitle.VoiceSubtitleRuntime.Instance != null && _board.Find(CenterWindow.TuneOf) != null;

        /// <summary>The panel for the subtitles is open.</summary>
        internal static bool TuneOpen => BoardActive && Instance._boardTune;

        /// <summary>Opens the panel for the subtitles in the place of whatever is open. The centre comes back after it.</summary>
        internal static void OpenTune()
        {
            // While parts are put in place, the play belongs to them.
            if (!BoardActive || Instance._boardTune || Instance._board.PlacingNow || !Instance.CanTune) return;
            XingShuUICenter center = Instance;
            bool back = center._isOpen;
            if (back) center.SetBoardOpen(false);
            AssistBallGUI.Instance?.SetMenuOpen(false);
            XingShuCentralInputManager.EnsureEventSystemAvailable("XingShu.UICenter");
            center._tuneFromCentre = back;
            center._boardTune = center._board.TuneOpen = true;
            center._board.Stale = true;
            center.ShowBoard();
        }

        internal static void CloseTune()
        {
            if (BoardActive) Instance.LeaveTune(true);
        }

        private void LeaveTune(bool back)
        {
            if (!_boardTune) return;
            bool centre = back && _tuneFromCentre;
            _boardTune = _tuneFromCentre = false;
            _board.EndTune();
            VoiceSubtitle.VoiceSubtitleRuntime.Instance?.StopPreview();
            if (centre) SetBoardOpen(true);
            else ShowBoard();
        }

        /// <summary>The window goes away while the parts are put in place, and comes back after it.</summary>
        internal void BoardPlacing(bool placing)
        {
            if (!placing) XingShuOverlayInput.ClearStaleFairyDrag(includeIdlePointer: true);
            _isOpen = _board.Open = !placing;
            _board.Stale = true;
            ShowBoard();
        }

        /// <summary>Says something at the bottom of the window, also when it is closed.</summary>
        internal static void TellBoard(string news)
        {
            if (!BoardActive) return;
            Instance._board.Say(news);
            Instance.ShowBoard();
        }

        /// <summary>What the ball or a key did: beside the small panel it was pressed in, or near the upper edge.</summary>
        internal static void TellAbove(string news, float seconds)
        {
            if (!BoardActive || string.IsNullOrEmpty(news)) return;
            Instance._board.Tell(news, seconds);
            Instance.ShowBoard();
        }

        internal void MarkBoardStale()
        {
            if (_board != null) _board.Stale = true;
        }

        private bool BoardSeen => _board.Open || _board.TuneOpen || _board.QuickOpen || _board.PlacingNow || _board.NewsShown;

        private void ShowBoard()
        {
            if (_canvas == null) return;
            bool seen = BoardSeen;
            if (_canvas.enabled != seen)
            {
                _canvas.enabled = seen;
                _raycaster.enabled = seen;
                _canvasGroup.interactable = _canvasGroup.blocksRaycasts = seen;
                _boardCanvas?.SetActive(seen);
            }
            if (!seen) _boardCovers = _boardNews = default;
            // In the same frame, or the old picture would be seen first.
            else
            {
                if (_lastScreenWidth != Screen.width || _lastScreenHeight != Screen.height
                    || _lastSafeScreenRect != XingShuMobileUIHelper.SafeScreenRect)
                {
                    _lastScreenWidth = Screen.width;
                    _lastScreenHeight = Screen.height;
                    _lastSafeScreenRect = XingShuMobileUIHelper.SafeScreenRect;
                    FitBoard();
                    _boardGame.Bind();
                }
                DrawBoard();
            }
        }

        // ── What a frame does ──

        private void TickBoard()
        {
            if (_boardAnew)
            {
                _boardAnew = false;
                RefreshBoardPlugins();
            }
            // Its own button closed it: the ball has to know, and the picture has to go.
            if (_boardQuick && !_board.QuickOpen)
            {
                AssistBallGUI.Instance?.SetMenuOpen(false);
                _boardQuick = false;
            }
            // The same for the panel of the subtitles. Their module can go away as well.
            if (_boardTune && (!_board.TuneOpen || !CanTune)) LeaveTune(true);
            if (!BoardSeen)
            {
                if (_canvas.enabled) ShowBoard();
                CenterArt.Tidy();
                PrepareBoard();
                return;
            }
            if (_lastScreenWidth != Screen.width || _lastScreenHeight != Screen.height
                || _lastSafeScreenRect != XingShuMobileUIHelper.SafeScreenRect)
            {
                _lastScreenWidth = Screen.width;
                _lastScreenHeight = Screen.height;
                _lastSafeScreenRect = XingShuMobileUIHelper.SafeScreenRect;
                FitBoard();
                _boardGame.Bind();
                _board.Stale = true;
            }
            if (_lastBoardCoreUpdaterRevision != AndroidCoreHotUpdater.Revision)
            {
                _lastBoardCoreUpdaterRevision = AndroidCoreHotUpdater.Revision;
                _board.Stale = true;
            }
            if (_hotkeyRevision != XingShuHotkeys.Revision)
            {
                _hotkeyRevision = XingShuHotkeys.Revision;
                _board.Stale = true;
            }
            bool pointerDown = Input.GetMouseButton(0) || Input.touchCount > 0;
            _boardCanvas.Tick(Time.unscaledDeltaTime);
            // After what is on the screen was looked at: back from another app, a phone can be much later all at once.
            CenterArt.Tidy();
            _board.Tick(Time.unscaledDeltaTime, pointerDown);
            // The Esc that ends the typing may have reached the input first. It must not close the window as well.
            bool typed = _wasTypedInto;
            _wasTypedInto = IsTypedInto();
            if (Input.GetKeyDown(KeyCode.Escape) && XingShuHotkeys.CapturingIndex < 0 && !_wasTypedInto && !typed
                && (_board.PlacingNow || _board.PageOpen || _board.TuneOpen || _board.QuickOpen || _board.Picking
                    || (_board.Open && (_board.Query.Length > 0 || XingShuMobileUIHelper.IsMobile))))
            {
                _board.Back();
            }
            if ((_boardIn -= Time.unscaledDeltaTime) <= 0f)
            {
                _boardIn = LookAgainSeconds;
                if (CenterType.Refresh()) _board.Stale = true;
                // Not while something is dragged: the drawing it depends on is made anew by the drag itself.
                if (!pointerDown) _board.Stale = true;
            }
            if (_board.Stale) ShowBoard();
            if (_boardPageShown && _tabViews.TryGetValue(_currentTabIndex, out var view)) view.Sync?.Invoke();
        }

        private void DrawBoard()
        {
            _boardGame.Refresh();
            CenterNode tree = _board.Draw(_logicalRootRt.sizeDelta.x, _logicalRootRt.sizeDelta.y);
            _boardCanvas.Show(tree);
            FitBoardPage();
            CenterFeature chosen = _board.Find(_board.Chosen);
            if (!_boardPageShown) _currentTabIndex = _board.Chosen == CenterWindow.LookPage ? 8 : _board.Chosen == CenterWindow.KeysPage ? 9 :
                // Two features can come from one page. It belongs to the first of them.
                chosen != null && chosen.Tab >= 0 && CenterCatalog.OfTab(chosen.Tab) == chosen ? chosen.Tab : -1;
            _boardCovers = BoardArea(tree);
            CenterNode news = tree.Children.Find(child => child.Key == "news");
            _boardNews = news != null ? OnScreen(news) : default;
        }

        // The part of the screen that keeps clicks from the game, in pixels from the upper left corner.
        private static Rect BoardArea(CenterNode tree)
        {
            foreach (CenterNode child in tree.Children)
            {
                if (child.Key == "shade") return new Rect(0f, 0f, Screen.width, Screen.height);
                if (child.Key == "window") return OnScreen(child);
            }
            return default;
        }

        private static Rect OnScreen(CenterNode node)
        {
            float scale = Screen.height / 1080f;
            return new Rect(node.X * scale, node.Y * scale, node.W * node.Scale * scale, node.H * node.Scale * scale);
        }

        // One of its pictures every few frames, long before the window is opened for the first time.
        private static void PrepareBoard()
        {
            if (_prepareIn < 0 || --_prepareIn > 0) return;
            _prepareIn = CenterPaint.Prepare() ? FramesBetweenPictures : -1;
        }

        // ── From somewhere else in the program to a feature ──

        private void SelectBoardTab(int index)
        {
            _boardGame.Refresh();
            // What was looked for would hide it.
            if (_board.Query.Length > 0) _board.Search("");
            if (index == 8) _board.Choose(CenterWindow.LookPage);
            else if (index == 9) _board.Choose(CenterWindow.KeysPage);
            else
            {
                CenterFeature feature = CenterCatalog.OfTab(index);
                if (feature != null) _board.Choose(feature.Id);
            }
            _currentTabIndex = index;
            _board.Stale = true;
            if (BoardSeen) ShowBoard();
        }

        // ── The pages of the full settings ──

        /// <summary>A page that is made as it has always been, in a frame of the new look.</summary>
        internal static void OpenFullPage(int tab)
        {
            if (BoardActive) Instance.ShowBoardPage(tab, null);
        }

        internal static void OpenPluginPage(string id)
        {
            if (!BoardActive) return;
            foreach (IXingShuExternalPage page in XingShuCenterPluginHost.GetPagesSnapshot())
            {
                if (!string.Equals(page.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                Instance.ShowBoardPage(-1, page);
                return;
            }
        }

        /// <summary>
        /// The page about the credit of the players. Part: 0 the people, 1 the rooms, 2 the squad, 3 the blacklist. Whoever comes
        /// from a screen of the game (alone) is back there as soon as it is closed. Deed: what they want to do about this player.
        /// </summary>
        internal static void OpenCredit(int part, string who = null, bool alone = false, PersonDeed deed = PersonDeed.None)
        {
            if (!BoardActive) return;
            XingShuUICenter center = Instance;
            center._board.BeginCrediting(part, who, alone && !center._isOpen, deed);
            if (center._board.Picking && !center._isOpen) center.SetBoardOpen(true);
            else center.ShowBoard();
        }

        internal void ShowBoardPage(int tab, IXingShuExternalPage external)
        {
            if (_board == null) return;
            if (!_isOpen) SetBoardOpen(true);
            if (_boardPageRt == null)
            {
                GameObject frame = XingShuUIFactory.CreateUIObject("Page", _logicalRootRt.gameObject);
                _boardPageRt = Place(frame, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(CenterWindow.PageInnerWidth, CenterWindow.PageInnerHeight));
            }
            if (_contentArea == null)
            {
                _contentArea = XingShuUIFactory.CreateUIObject("ContentArea", _boardPageRt.gameObject);
                RectTransform area = _contentArea.GetComponent<RectTransform>();
                area.anchorMin = Vector2.zero;
                area.anchorMax = Vector2.one;
                area.offsetMin = area.offsetMax = Vector2.zero;
            }
            // Whatever the page finds out about itself, it is found on its own number.
            int own = external != null ? ExternalTab : tab;
            if (external != null) DropExternal();
            if (!_tabViews.ContainsKey(own))
            {
                if (!(external != null ? BuildExternal(external) : BuildBoardPage(tab)))
                {
                    _board.Say("未能打开这一页");
                    return;
                }
                if (external == null && XingShuMobileUIHelper.IsMobile && _tabViews.TryGetValue(own, out var builtView) && builtView.Root != null)
                {
                    XingShuMobilePageLayout.Adapt(builtView.Root);
                }
            }
            foreach (var view in _tabViews) view.Value.Root.SetActive(view.Key == own);
            _boardPageRoot = _tabViews[own].Root;
            XingShuUITheme.RefreshFonts(_boardPageRoot, true);
            _currentTabIndex = own;
            _boardPageShown = true;
            _tabViews[own].Sync?.Invoke();
            XingShuComicSkin.InvalidateRestyleCache(_boardPageRoot);
            _board.ShowPage(external != null ? external.Title : ResolveTabTitle(tab));
            ShowBoard();
        }

        private const int ExternalTab = 1000;

        // Only the pages that hold more than fits into the window are made, each when it is asked for.
        private bool BuildBoardPage(int tab)
        {
            Transform into = _contentArea.transform;
            switch (tab)
            {
                case 1:
                    RegisterTabView(tab, (_handCardView = new XingShuHandCardView(into)).Root, () => _handCardView?.UpdateSync());
                    return true;
                case 3:
                    RegisterTabView(tab, (_staticPortraitView = new XingShuStaticPortraitView(into)).Root, () => _staticPortraitView?.UpdateSync());
                    return true;
                case 7:
                    RegisterTabView(tab, (_battleStatsView = new XingShuBattleStatsView(into)).Root, () => _battleStatsView?.UpdateSync());
                    return true;
                case 10:
                    RegisterTabView(tab, (_lobbyBgView = new XingShuLobbyBgView(into)).Root, () => _lobbyBgView?.UpdateSync());
                    return true;
                case 17:
                    RegisterTabView(tab, (_playerStarBuffView = new XingShuPlayerStarBuffView(into)).Root, () => _playerStarBuffView?.UpdateSync());
                    return true;
                case 23:
                    RegisterTabView(tab, (_pluginHubView = new XingShuPluginHubView(into, null)).Root, () => _pluginHubView?.UpdateSync());
                    return true;
                case 33:
                    RegisterTabView(tab, (_colorNameView = new XingShuColorNameView(into)).Root, () => _colorNameView?.UpdateSync());
                    return true;
                case 36:
                    RegisterTabView(tab, (_watchAssistantView = new XingShuWatchAssistantView(into)).Root, () => _watchAssistantView?.UpdateSync());
                    return true;
                case 39:
                    RegisterTabView(tab, (_roomRecordView = new XingShuRoomRecordView(into)).Root, () => _roomRecordView?.UpdateSync());
                    return true;
                default:
                    return false;
            }
        }

        private bool BuildExternal(IXingShuExternalPage page)
        {
            GameObject root = XingShuUIFactory.CreateUIObject("Page_Ext_" + page.Id, _contentArea);
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _boardExternal = page;
            RegisterTabView(ExternalTab, root, () =>
            {
                try
                {
                    page.OnSync();
                }
                catch (Exception)
                {
                    // A plugin that fails must not take the window with it.
                }
            });
            try
            {
                page.BuildContent(root);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShuCenterPluginHost] 渲染外部插件页面异常 (" + page.Id + "): " + ex.Message);
            }
            return true;
        }

        private void DropExternal()
        {
            _boardExternal = null;
            if (!_tabViews.TryGetValue(ExternalTab, out var view)) return;
            _tabViews.Remove(ExternalTab);
            Destroy(view.Root);
        }

        // Plugins came or went. They may do that in the middle of a click on one of their own pages.
        private void RefreshBoardPlugins()
        {
            if (_boardModules)
            {
                // A page keeps hold of the module it was made for. The one in front is about them all and looks after itself.
                _boardModules = false;
                foreach (int tab in new List<int>(_tabViews.Keys))
                {
                    if (tab == 23 || tab == ExternalTab) continue;
                    if (_boardPageShown && _currentTabIndex == tab) _board.ClosePage();
                    GameObject root = _tabViews[tab].Root;
                    _tabViews.Remove(tab);
                    ClearCachedBoardView(tab);
                    Destroy(root);
                }
                ChooseSomething();
            }
            if (_boardExternal != null)
            {
                string id = _boardExternal.Id;
                IXingShuExternalPage now = null;
                foreach (IXingShuExternalPage page in XingShuCenterPluginHost.GetPagesSnapshot())
                    if (string.Equals(page.Id, id, StringComparison.OrdinalIgnoreCase)) now = page;
                if (!ReferenceEquals(now, _boardExternal))
                {
                    bool shown = _boardPageShown && _currentTabIndex == ExternalTab;
                    DropExternal();
                    if (shown && now != null) ShowBoardPage(-1, now);
                    else if (shown) _board.ClosePage();
                }
            }
            _board.Stale = true;
        }

        private void ClearCachedBoardView(int tab)
        {
            switch (tab)
            {
                case 1: _handCardView = null; break;
                case 3: _staticPortraitView = null; break;
                case 7: _battleStatsView = null; break;
                case 10: _lobbyBgView = null; break;
                case 17: _playerStarBuffView = null; break;
                case 33: _colorNameView = null; break;
                case 36: _watchAssistantView = null; break;
                case 39: _roomRecordView = null; break;
            }
        }

        private void FitBoardPage()
        {
            bool shown = _boardPageRt != null && _board.Open && _board.PageOpen;
            if (_boardPageRt != null && _boardPageRt.gameObject.activeSelf != shown) _boardPageRt.gameObject.SetActive(shown);
            if (!shown)
            {
                _boardPageShown = false;
                return;
            }
            float scale = _board.PageScale();
            _boardPageRt.localScale = new Vector3(scale, scale, 1f);
            _boardPageRt.anchoredPosition = new Vector2(
                _board.PageFrameX() + CenterWindow.PageX * scale, -(_board.PageFrameY() + CenterWindow.PageY * scale));
            _boardPageRt.SetAsLastSibling();
        }
    }
}
