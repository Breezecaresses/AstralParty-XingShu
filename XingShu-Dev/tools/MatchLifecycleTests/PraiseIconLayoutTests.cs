using System;
using XingShuRuntime.Social;

internal static class PraiseIconLayoutTests
{
    private static int _checks;
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); _checks++; }
    private static void Main()
    {
        // PraiseSelection default-all-selected + click-to-cancel behavior
        PraiseSelection sel = new PraiseSelection();
        Check(sel.Begin("room/1", 100), "begin match session");
        Check(sel.EnsureDefaultSelected(201, true, true), "first teammate defaults to praised ON");
        Check(sel.EnsureDefaultSelected(202, true, true), "second teammate defaults to praised ON");
        Check(!sel.EnsureDefaultSelected(100, true, true), "self is never selected");
        Check(!sel.EnsureDefaultSelected(203, false, true), "ineligible bot is never selected");
        Check(sel.IsSelected(201) && sel.IsSelected(202) && sel.PendingCount == 2, "all eligible teammates start selected");
        Check(sel.Toggle(201, true) && !sel.IsSelected(201) && sel.IsSelected(202) && sel.PendingCount == 1, "clicking a lit button cancels praise for that teammate only");
        Check(!sel.EnsureDefaultSelected(201, true, true) && !sel.IsSelected(201), "subsequent ticks do not re-enable manually cancelled teammate");
        Check(sel.Toggle(201, true) && sel.IsSelected(201) && sel.PendingCount == 2, "clicking it again re-enables praise");
        Check(sel.Begin("room/2", 100) && sel.PendingCount == 0, "new match resets selection state");
        Check(!sel.EnsureDefaultSelected(201, true, false) && !sel.IsSelected(201), "defaultOn=false keeps teammates unselected initially");

        Console.WriteLine("PASS: " + _checks + " praise selection checks");
    }
}
