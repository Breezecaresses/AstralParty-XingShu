using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/QuickPhrasePolicy.cs: which sentences are added, how tall the list is, and when a finger has rested.
internal static class QuickPhraseTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Marks();
        Sentences();
        Heights();
        Fingers();
        Console.WriteLine("PASS: " + _checks + " quick phrase checks");
    }

    private static void Marks()
    {
        Check(QuickPhrasePolicy.MarkFor(false) == 40013, "monsters and teammates are to be focused");
        Check(QuickPhrasePolicy.MarkFor(true) == 40005, "oneself asks to be healed");
    }

    private static QuickPhrase One(int id, string text, bool elsewhere = false) => new QuickPhrase(id, text, elsewhere);

    private static void Sentences()
    {
        var listed = new[] { One(20001, "Great"), One(20004, " Sorry"), One(10006, "OK") };
        var all = new List<QuickPhrase>
        {
            One(10001, "Ready"), One(10006, "OK"), One(20004, " Sorry"), One(20001, "Great"), One(23001, "Elsewhere", true),
            One(30001, "Great"), One(30002, "Well played"), One(30010, "Ready"), One(30011, ""), One(30012, null), One(23002, "Well played", true)
        };
        List<int> missing = QuickPhrasePolicy.Missing(listed, all);
        Check(missing.SequenceEqual(new[] { 0, 6, 4 }), "each sentence once, those of other maps last: " + string.Join(",", missing));
        Check(QuickPhrasePolicy.Missing(all, all).Count == 0, "nothing is added to a list that has everything");
        Check(QuickPhrasePolicy.Missing(new QuickPhrase[0], all).Count == 6, "an empty list gets every sentence once");
    }

    private static void Heights()
    {
        // On a desktop there is room for what the game shows, and for half a row more.
        Check(QuickPhrasePolicy.Height(16, 31, 42f, 5f, 1000f) == 16 * 47f + 21f, "half of the next row is seen");
        // On a phone there is not.
        float phone = QuickPhrasePolicy.Height(16, 31, 80f, 4f, 1000f);
        Check(phone <= 1000f && phone == 11 * 84f + 40f, "it ends above the edge of the screen: " + phone);
        Check(QuickPhrasePolicy.Height(16, 16, 42f, 5f, 1000f) == 16 * 47f - 5f, "a whole list has no half row");
        Check(QuickPhrasePolicy.Height(16, 31, 42f, 5f, 10f) == 47f + 21f, "one row is always there");
        Check(QuickPhrasePolicy.Height(0, 0, 42f, 5f, 1000f) == 0f, "nothing has no height");
        for (float room = 100f; room < 2000f; room += 7f)
            Check(QuickPhrasePolicy.Height(16, 17, 80f, 4f, room) <= Math.Max(room, 124f), "never beyond the room of " + room);
    }

    private static void Fingers()
    {
        var finger = new RestingFinger();
        Check(!finger.Step(true, true, 10f, 10f, 0f) && !finger.Step(true, true, 12f, 9f, .4f), "not yet");
        Check(finger.Step(true, true, 12f, 9f, .5f), "rested, though it trembled");
        Check(!finger.Step(true, true, 12f, 9f, 2f), "once for each touch");
        finger.Step(false, false, 0f, 0f, 2.1f);
        finger.Step(true, true, 10f, 10f, 3f);
        Check(!finger.Step(true, true, 60f, 10f, 3.2f) && !finger.Step(true, true, 10f, 10f, 4f), "one that has moved the board does not rest any more");
        finger.Step(false, false, 0f, 0f, 4.1f);
        finger.Step(true, false, 10f, 10f, 5f);
        Check(!finger.Step(true, true, 10f, 10f, 6f), "one that was put on a card does not count");
        finger.Step(false, false, 0f, 0f, 6.1f);
        finger.Step(true, true, 10f, 10f, 7f);
        finger.Forget();
        Check(!finger.Step(true, true, 10f, 10f, 9f), "nor what is left of two fingers");
        finger.Step(false, false, 0f, 0f, 9.1f);
        finger.Step(true, true, 10f, 10f, 10f);
        Check(finger.Step(true, true, 10f, 10f, 10.5f), "the next touch counts again");
    }
}
