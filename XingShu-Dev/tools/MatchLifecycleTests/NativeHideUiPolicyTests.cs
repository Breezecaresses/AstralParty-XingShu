using System;
using XingShuRuntime.CameraPort;
using XingShuRuntime.Utilities;

namespace XingShu.Tests
{
    internal static class NativeHideUiPolicyTests
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string name)
        {
            if (cond) _passed++;
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static int Main()
        {
            // 1. All 9 standard Hide[0:show, 1:hide] windows (including Emma card-select LoseCardWindow)
            string[] standardWindows =
            {
                "UIRelicWindow",
                "UILandShopWindow",
                "UILandBuildShopWindow",
                "UIBattleSelectMonsterWindow",
                "UILandRelicWindow",
                "UILandPursuitWindow",
                "UILandVendorWindow",
                "UIATMWindow",
                "UILoseCardWindow"
            };
            foreach (string w in standardWindows)
            {
                Assert(!NativeHideUiPolicy.IsHiddenModalComponent(w, 0, null, true, false), w + " shown (Hide=0) is NOT hidden");
                Assert(NativeHideUiPolicy.IsHiddenModalComponent(w, 1, null, true, false), w + " hidden (Hide=1) IS hidden");
                Assert(NativeHideUiPolicy.IsModalBlocking(true, NativeHideUiPolicy.IsHiddenModalComponent(w, 0, null, true, false)), w + " shown blocks overlays");
                Assert(!NativeHideUiPolicy.IsModalBlocking(true, NativeHideUiPolicy.IsHiddenModalComponent(w, 1, null, true, false)), w + " hidden allows HandCardRoster/Dock");
            }

            // 2. UILandDivinationWindow uses inverted HideUI[0:隐藏, 1:显示]
            Assert(NativeHideUiPolicy.IsHiddenModalComponent("UILandDivinationWindow", null, 0, false, true), "UILandDivinationWindow HideUI=0 IS hidden");
            Assert(!NativeHideUiPolicy.IsHiddenModalComponent("UILandDivinationWindow", null, 1, false, true), "UILandDivinationWindow HideUI=1 is NOT hidden");
            Assert(!NativeHideUiPolicy.IsModalBlocking(true, NativeHideUiPolicy.IsHiddenModalComponent("UILandDivinationWindow", null, 0, false, true)), "UILandDivinationWindow hidden does not block");

            // 3. FightWindow LaunchPK step=1 (发起挑战) regression: previously checked step==0 only!
            Assert(NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, false, 1), "FightWindow step=1 Hide=1 opaque=false IS hidden");
            Assert(NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, true, 1), "FightWindow step=1 Hide=1 opaque=true IS hidden");
            Assert(!NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, true, 0), "FightWindow step=1 Hide=0 opaque=true is NOT hidden");
            // Stale opaque=false after timeout while Hide was reset to 0 must NOT falsely report hidden
            Assert(!NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, false, 0), "FightWindow step=1 Hide=0 stale opaque=false is NOT hidden");
            // Fallback when Hide controller missing uses !opaque
            Assert(NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, false, null), "FightWindow step=1 Hide=null opaque=false falls back to hidden");
            Assert(!NativeHideUiPolicy.IsFightWindowLaunchPkHidden(1, true, true, null), "FightWindow step=1 Hide=null opaque=true is NOT hidden");
            // Active combat steps (2..6) must NEVER be treated as hidden
            for (int step = 2; step <= 6; step++)
            {
                Assert(!NativeHideUiPolicy.IsFightWindowLaunchPkHidden(step, true, false, 1), "FightWindow active combat step=" + step + " is NEVER hidden");
            }
            Assert(NativeHideUiPolicy.IsHiddenModalComponent("UIFightWindow", null, null, false, false, 1, true, false, 1), "UIFightWindow step=1 Hide=1 IS hidden");
            Assert(!NativeHideUiPolicy.IsHiddenModalComponent("UIFightWindow", null, null, false, false, 3, true, false, 1), "UIFightWindow step=3 is NOT hidden");
            Assert(NativeHideUiPolicy.IsHiddenModalComponent("UIFight_LaunchPK", 1, null, true, false), "UIFight_LaunchPK Hide=1 IS hidden");
            Assert(!NativeHideUiPolicy.IsHiddenModalComponent("UIFight_LaunchPK", 0, null, true, false), "UIFight_LaunchPK Hide=0 is NOT hidden even with stale opaque=false");

            // 4. Future-proof fallback: unknown window with txt_HideTip + Hide=1
            Assert(NativeHideUiPolicy.IsHiddenModalComponent("UINewFutureShopWindow", 1, null, true, false), "Future window with txt_HideTip + Hide=1 IS hidden");
            Assert(!NativeHideUiPolicy.IsHiddenModalComponent("UINewFutureShopWindow", 0, null, true, false), "Future window with txt_HideTip + Hide=0 is NOT hidden");
            Assert(!NativeHideUiPolicy.IsHiddenModalComponent("UIUpgradeWindow", null, null, false, true), "Non-HideUI modal window is NOT hidden");

            // 5. MapDragGesture.Active tracks armed and dragging states cleanly
            var drag = new MapDragGesture();
            UnityEngine.Vector2 prev;
            Assert(!drag.Active && !drag.Dragging, "MapDragGesture starts inactive");
            drag.Update(new UnityEngine.Vector2(100, 100), true, true, true, true, out prev);
            Assert(drag.Active && !drag.Dragging, "MapDragGesture becomes Active when armed on empty map");
            bool moved = drag.Update(new UnityEngine.Vector2(120, 100), false, true, false, true, out prev);
            Assert(moved && drag.Active && drag.Dragging, "MapDragGesture keeps Active & Dragging even if canStart becomes false mid-drag");
            drag.Update(new UnityEngine.Vector2(120, 100), false, false, false, true, out prev);
            Assert(!drag.Active && !drag.Dragging, "MapDragGesture deactivates on mouse release");

            // Starting on blocked UI must NOT arm Active
            drag.Update(new UnityEngine.Vector2(100, 100), true, true, false, true, out prev);
            Assert(!drag.Active && !drag.Dragging, "MapDragGesture stays inactive when pressed over UI");

            Console.WriteLine("NativeHideUiPolicyTests: " + _passed + "/" + (_passed + _failed) + " passed");
            return _failed == 0 ? 0 : 1;
        }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude => x * x + y * y;
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static bool operator !=(Vector2 a, Vector2 b) => a.x != b.x || a.y != b.y;
        public static bool operator ==(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
        public override bool Equals(object o) => o is Vector2 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode();
    }
}
