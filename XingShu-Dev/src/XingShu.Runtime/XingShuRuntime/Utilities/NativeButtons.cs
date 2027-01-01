using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>What can be pressed in the windows of the game. Only looks at what is on the screen.</summary>
internal static class NativeButtons
{
    // Something that covers most of the screen closes the window wherever one clicks, and has room for that elsewhere.
    private const float Whole = .5f;

    // box: in units of GRoot. below: only in windows that lie below this sortingOrder, the others cover us anyway.
    internal static bool At(PanelBox box, int below)
    {
        GRoot root = GRoot.inst;
        for (int i = root.numChildren - 1; i >= 0; i--)
        {
            if (root.GetChildAt(i) is BaseWindow window && window.sortingOrder < below && window.isShowing && window.contentPane != null &&
                Seen(window) && Seen(window.contentPane) && Within(window.contentPane, box, root)) return true;
        }
        return false;
    }

    private static bool Within(GComponent parts, PanelBox box, GRoot root)
    {
        for (int i = parts.numChildren - 1; i >= 0; i--)
        {
            GObject part = parts.GetChildAt(i);
            if (!Seen(part)) continue;
            if (part is GButton)
            {
                PanelBox at = On(part, root);
                if ((at.W < root.width * Whole || at.H < root.height * Whole) && at.Meets(box)) return true;
            }
            // What is outside of a list that scrolls cannot be seen.
            else if (part is GComponent more && (more.scrollPane == null || On(more, root).Meets(box)) && Within(more, box, root)) return true;
        }
        return false;
    }

    // A part of a group that is hidden goes on saying that it is visible itself.
    private static bool Seen(GObject part) => part != null && !part.isDisposed && part.visible && part.touchable && part.alpha > 0f && part.onStage &&
        part.displayObject.visible;

    private static PanelBox On(GObject part, GRoot root)
    {
        Rect rect = part.displayObject.TransformRect(new Rect(0f, 0f, part.width, part.height), root.displayObject);
        return new PanelBox(rect.x, rect.y, rect.width, rect.height);
    }
}
