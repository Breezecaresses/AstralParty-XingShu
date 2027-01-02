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

/// <summary>A character that comes in more than one version.</summary>
internal sealed class CenterPortrait
{
    internal int Id;
    internal string Name;
    // How many skins there are, and those of them that come in two versions or in older editions. There is always one.
    internal int Skins;
    internal List<CenterSkin> Both = new List<CenterSkin>();

    // Those that say which version the character has: the ones with both. One without an angel version looks the same with
    // either. Only where there are no others it is that one.
    private bool Tells(CenterSkin skin) => !skin.Single || Both.TrueForAll(one => one.Single);

    /// <summary>The numbers of the skins whose version is that of the character once they all have the same.</summary>
    internal int[] Told => Both.FindAll(Tells).ConvertAll(one => one.Id).ToArray();

    /// <summary>What all of the skins have, out of what each has (<paramref name="chosen"/>), or -1. An older edition is only that of its skin.</summary>
    internal float Common(Func<int, float> chosen)
    {
        if (Both.Count == 1) return chosen(0);
        float all = chosen(Both.FindIndex(Tells));
        for (int i = 0; i < Both.Count; i++)
        {
            float one = chosen(i);
            if (one >= CenterEdition.Step || one != all && Tells(Both[i])) return -1f;
        }
        return all;
    }
}

/// <summary>A skin that comes in two versions, or in older editions of the only one.</summary>
internal sealed class CenterSkin
{
    internal int Id;
    internal string Name;
    // The addresses of its little picture, which does not tell the versions apart, and of two pictures to tell these apart by.
    internal string Icon, Angel, Usual;
    // It only looks different when it is attacked. The two pictures are those of that moment, and much wider.
    internal bool Fight;
    // That is only so because an older edition has no other pictures. It looks different in other places, too.
    internal bool Elsewhere;
    // There is no angel version. Its place has the usual picture then.
    internal bool Single;
    // Every edition of a version whose pictures were replaced, the oldest first, with the one of the game among them. First those
    // of the angel version. Without older ones there is nothing in it for a version.
    internal List<CenterEdition> Editions = new List<CenterEdition>();

    /// <summary>
    /// What was chosen as one number: the version, and which edition of it unless that is the one of the game. Without an
    /// angel version it cannot have that, also if the character does. It is as the game has it then.
    /// </summary>
    internal int Numbered(int version, string id) =>
        Editions.Find(one => one.Older && one.Id == id && one.Version == version)?.Choice ?? (Single && version == 1 ? 0 : version);

    /// <summary>The edition that is meant by such a number. Empty for the one of the game.</summary>
    internal string IdOf(int choice) => Editions.Find(one => one.Older && one.Choice == choice)?.Id ?? "";
}

/// <summary>One edition of the pictures of a skin in one of its versions.</summary>
internal sealed class CenterEdition
{
    // Below this a choice is only a version, with the pictures that the game has. Above it is the number of the edition.
    internal const int Step = 10;

    // The version alone, or with the number of the edition: 21 is the second one of the angel version.
    internal int Choice;
    // The name says which one it is. When is the month in which the wiki got it, another word for the time, or nothing.
    internal string Id = "", Name, When = "", Note = "";
    // The picture to know it by.
    internal string Art;

    internal int Version => Choice % Step;
    // The game no longer has it.
    internal bool Older => Choice >= Step;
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
    // The first height from y downwards where a box of this size covers nothing of ours, or y where there is none.
    internal virtual float Below(float x, float y, float w, float h) => y;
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

    // When this show of the ball was seen first, or 0. The name is as in BallAlbum, the moment as in BallMoment. And which day it is (20270101).
    internal virtual long EggSeen(string id) => 0;
    internal virtual int Today => 0;
    // The medals for them, or null where there are none. And what has to be told: a show was played here, and the medals were looked at.
    internal virtual BallCase Medals => null;
    internal virtual void EggPlayed(string id) { }
    internal virtual void MedalsLookedAt() { }

    // The characters that come in two versions or in older editions. What was chosen for them is in Store "portrait-choice/who", one of Each for
    // every one of these, which has one of its own Each for every skin in Both: 0 follows the switch of the game, 1 is the
    // angel version, 2 the usual one, and with an older edition it is the Choice of that. It is below 0 for a character whose
    // skins do not have the same.
    internal virtual List<CenterPortrait> Portraits { get; } = new List<CenterPortrait>();
    // Why there are none.
    internal virtual string PortraitsNote => "游戏还没有准备好，进入大厅后再来看看。";
    // The switch of the game itself. It decides for everybody who has no version of their own.
    internal virtual bool AngelNow => false;
    // The game has not found the picture at this address.
    internal virtual bool ArtLost(string address) => false;
    // The older editions are read from the wiki once they are chosen: whether one has come, and whether it cannot be read.
    internal virtual bool EditionReady(string id) => true;
    internal virtual bool EditionLost(string id) => false;
    // A newer game may keep its pictures in a way that is not known yet. Then it shows none of the older editions.
    internal virtual bool EditionsFit => true;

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
