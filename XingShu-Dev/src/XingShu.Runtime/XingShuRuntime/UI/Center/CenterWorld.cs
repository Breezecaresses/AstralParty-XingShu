using System;
using System.Collections.Generic;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>Something a plugin has put into the small panel of the ball.</summary>
internal sealed class CenterDeed
{
    internal string Name;
    internal bool On;
    internal Action Press;
}

/// <summary>A character that comes in two versions.</summary>
internal sealed class CenterPortrait
{
    internal int Id;
    internal string Name;
    // How many skins there are, and those of them that come in two versions. There is always one.
    internal int Skins;
    internal List<CenterSkin> Both = new List<CenterSkin>();
}

/// <summary>A skin that comes in two versions.</summary>
internal sealed class CenterSkin
{
    internal int Id;
    internal string Name;
    // The addresses of its little picture, which does not tell the versions apart, and of two pictures to tell these apart by.
    internal string Icon, Angel, Usual;
    // It only looks different when it is attacked. The two pictures are those of that moment, and much wider.
    internal bool Fight;
}

/// <summary>A hand card or event card that can be assigned custom artwork.</summary>
internal sealed class CenterCard
{
    internal const int Attack = 0, Defense = 1, Effect = 2, Dedicated = 3, Event = 4;

    internal int Id;
    internal string ImageKey;
    internal string ImageSfw;
    internal string Name;
    internal string Desc;
    internal int Kind;
    internal int Cost;
    internal bool HasModImg;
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
    // Touch screen / phone layout adjustments (safe area, larger touch scale, no PC keyboard hotkeys).
    internal virtual bool IsMobile => false;
    // Insets from the four screen edges in 1080-height logical units (notches, camera cutouts, gesture bar).
    internal virtual void SafeMargins(out float left, out float top, out float right, out float bottom) { left = top = right = bottom = 0f; }
    // Optional badge shown in the header when there is a newer plugin. A phone updates it in the game, a computer in the launcher.
    internal virtual string UpdateBadge => null;
    internal virtual void OpenUpdate() { }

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

    // Who can sit in the ball, the characters first. Empty as long as the game has not read its tables.
    internal abstract List<BallSitter> Sitters { get; }
    // The character that is played most, or one that everybody has while that is not known.
    internal abstract int UsualSitter { get; }
    internal abstract bool UsualKnown { get; }
    // The player has logged in. If it is not known then, there was no match yet.
    internal abstract bool UsualAsked { get; }
    // How much larger the ball has to be set for it to grow. It is made of cells of whole pixels.
    internal abstract float BallStep { get; }

    // The characters that come in two versions. What was chosen for them is in Store "portrait-choice/who", one of Each for
    // every one of these, which has one of its own Each for every skin in Both: 0 follows the switch of the game, 1 is the
    // angel version, 2 the usual one. It is below 0 for a character whose skins do not have the same.
    internal virtual List<CenterPortrait> Portraits { get; } = new List<CenterPortrait>();
    // Why there are none.
    internal virtual string PortraitsNote => "游戏还没有准备好，进入大厅后再来看看。";
    // The switch of the game itself. It decides for everybody who has no version of their own.
    internal virtual bool AngelNow => false;
    // The game has not found the picture at this address.
    internal virtual bool ArtLost(string address) => false;

    // The credit of the players and what can be done about it. Null while that is not loaded.
    internal virtual CenterCreditSource Credit => null;

    // Hand cards & event cards for per-card custom artwork replacement (card-art-choice).
    internal virtual List<CenterCard> Cards { get; } = new List<CenterCard>();
    internal virtual string CardsNote => "游戏还没有准备好，进入大厅后再来看看。";
    internal virtual List<string> CardCustomFiles { get; } = new List<string>();
    internal virtual string CardCustomDir => "";
    internal virtual CardArtChoiceList CardChoices => null;
    internal virtual int CardCropMode => 0;
    internal virtual void SetCardChoiceFollow(string imageKey) { }
    internal virtual void SetCardChoiceVanilla(string imageKey) { }
    internal virtual void SetCardChoiceCustom(string imageKey, string relativeFile, int crop) { }
    internal virtual void SetCardChoiceCrop(string imageKey, int crop) { }
    internal virtual Action KeepCardChoice(string imageKey) => null;
    internal virtual Action KeepAllCardChoices() => null;
    internal virtual void RefreshCardFiles() { }
    internal virtual string OpenCardFolder() => "";

    // The version, and where the source is. Whoever reports a fault needs it.
    internal abstract string About { get; }

    // Opens the form for reporting a problem. Nothing to press where there is none.
    internal virtual Action Report => null;

    internal abstract float WordsWidth(string text, float size, bool plain);
    internal abstract float WordsHeight(string text, float size, bool plain, float width);
}
