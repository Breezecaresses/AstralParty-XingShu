using System;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// Plates and notes follow the board, so they are written after FairyGUI has been through the
// stage. If the letters no longer fit into the texture of the font then, it is laid out anew, and
// every other text would show pieces of wrong letters until the next frame.
[DefaultExecutionOrder(200)]
internal sealed class LateTextKeeper : MonoBehaviour
{
    // New letters can move the others once more.
    private const int MostRounds = 3;

    // The mark that the font leaves for FairyGUI, which only classes of its own kind may read.
    private abstract class FontMark : BaseFont
    {
        internal static bool Set
        {
            get => textRebuildFlag;
            set => textRebuildFlag = value;
        }
    }

    private readonly PanelGuard _guard = new PanelGuard("late texts");

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            // FairyGUI removes the mark when it is done. What is here now has come after that.
            for (int round = 0; round < MostRounds && Moved(); round++) WriteAgain(Stage.inst);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
    }

    // If it has been set again after the last round, it stays for FairyGUI.
    private static bool Moved()
    {
        if (!FontMark.Set) return false;
        FontMark.Set = false;
        return true;
    }

    private static void WriteAgain(Container all)
    {
        if (all == null || all.isDisposed) return;
        for (int i = 0; i < all.numChildren; i++)
        {
            DisplayObject part = all.GetChildAt(i);
            if (part == null || part.isDisposed || !part.visible) continue;
            if (part is TextField text)
            {
                // One that has never been seen shows no wrong letters, and has no material yet.
                NGraphics graphics = text.graphics;
                if (graphics?.mesh != null && graphics.mesh.vertexCount > 0) text.Redraw();
            }
            else if (part is Container inner) WriteAgain(inner);
        }
    }
}
