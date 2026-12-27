using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>Something a plugin has put into the small panel of the ball.</summary>
internal sealed class CenterDeed
{
    internal string Name;
    internal bool On;
    internal Action Press;
}

/// <summary>What the window needs from outside: the settings, the keys, the pages of the full settings, and how wide words are.</summary>
internal abstract class CenterWorld
{
    internal readonly CenterStore Store = new CenterStore();

    // The module of the feature is loaded.
    internal abstract bool Available(CenterFeature feature);
    // The pages of the plugins that are installed.
    internal abstract List<CenterFeature> Plugins();
    // Something of the features is on the screen now.
    internal abstract bool InMatch { get; }

    internal abstract string KeyText(string shortcut);
    // The shortcut that waits for a key, or null.
    internal abstract string KeyWaiting { get; }
    // What came of the last change. Null when there is nothing to say.
    internal abstract string KeyNews { get; }
    internal abstract void ChangeKey(string shortcut);
    internal abstract void ClearKey(string shortcut);
    internal abstract void ResetKey(string shortcut);
    internal abstract void ResetKeys();
    internal abstract void CancelKey();

    internal abstract void OpenPage(int tab, object external);
    internal abstract void Close();
    // From the small panel to the whole window.
    internal abstract void OpenCenter();
    // The place mode has begun or ended. The window is not there meanwhile, so that the parts can be dragged.
    internal abstract void Placing(bool placing);

    // How the window was left: its look, its side, the features in the small panel.
    internal abstract int Look { get; set; }
    internal abstract int Side { get; set; }
    internal abstract string Quick { get; set; }
    internal abstract List<CenterDeed> QuickDeeds();

    // The version, and where the source is. Whoever reports a fault needs it.
    internal abstract string About { get; }

    internal abstract float WordsWidth(string text, float size, bool plain);
    internal abstract float WordsHeight(string text, float size, bool plain, float width);
}
