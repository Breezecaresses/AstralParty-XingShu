using System;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

internal static class PraiseIconLayoutTests
{
    private static int _checks;
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); _checks++; }
    // The like button lies between the coins, the strip, the buffs and the card back.
    private static void Bounds(float scale, bool phone)
    {
        float size = PanelMedal.Size(scale, phone);
        PanelBox icon = PanelMedal.Around(PanelMedal.Picture * size), reach = PanelMedal.Reach(scale, phone);
        Check(reach.X <= icon.X && reach.Right >= icon.Right && reach.Y <= icon.Y && reach.Bottom >= icon.Bottom, "a click anywhere on the icon counts");
        Check(!phone || reach.W >= 64f && reach.H >= 64f, "phone button is large enough for a finger at every size");
        Check(reach.Bottom <= PanelGrid.Pitch && reach.Y >= 0f, "button never reaches into another row");
    }

    private static void Main()
    {
        for (int percent = 70; percent <= 140; percent += 5)
            foreach (bool phone in new bool[] { false, true }) Bounds(percent / 100f, phone);
        PanelBox icon = PanelMedal.Around(PanelMedal.Picture);
        Check(icon.Y >= PanelBuffs.Bottom, "default icon stays below the buffs");
        Check(icon.Right <= PanelHand.Card(1f, 1f).X, "default icon stays left of the card back");
        Check(icon.Bottom <= PanelChips.Middle(1f, 0f) - PanelChips.Radius, "default icon stays above the chips, even without a strip");
        Check(PanelMedal.Size(1f, true) > PanelMedal.Size(1f, false), "phone icon is larger than on a desktop");

        // PraiseSelection default-all-selected + click-to-cancel behavior
        PraiseSelection sel = new PraiseSelection();
        Check(sel.Begin("room/1", 100), "begin match session");
        Check(sel.EnsureDefaultSelected(201, true, true), "first teammate defaults to praised ON");
        Check(sel.EnsureDefaultSelected(202, true, true), "second teammate defaults to praised ON");
        Check(!sel.EnsureDefaultSelected(100, true, true), "self is never selected");
        Check(!sel.EnsureDefaultSelected(203, false, true), "ineligible bot is never selected");
        Check(sel.IsSelected(201) && sel.IsSelected(202) && sel.PendingCount == 2, "all eligible teammates start selected");
        Check(sel.Toggle(201, true) && !sel.IsSelected(201) && sel.IsSelected(202) && sel.PendingCount == 1, "clicking colored icon cancels praise for that teammate only");
        Check(!sel.EnsureDefaultSelected(201, true, true) && !sel.IsSelected(201), "subsequent ticks do not re-enable manually cancelled teammate");
        Check(sel.Toggle(201, true) && sel.IsSelected(201) && sel.PendingCount == 2, "clicking blue icon re-enables praise");
        Check(sel.Begin("room/2", 100) && sel.PendingCount == 0, "new match resets selection state");
        Check(!sel.EnsureDefaultSelected(201, true, false) && !sel.IsSelected(201), "defaultOn=false keeps teammates unselected initially");

        Console.WriteLine("PASS: " + _checks + " praise layout & selection checks");
    }
}
