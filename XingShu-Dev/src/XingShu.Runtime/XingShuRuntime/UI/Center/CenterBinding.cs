using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// What one item of the catalogue reads and writes. A switch is 0 or 1, a choice or a colour the number of the option,
/// a slider the value as it is shown (80 for 80%).
/// </summary>
internal sealed class CenterBinding
{
    internal Func<float> Read;
    internal Action<float> Write;
    internal float Normal;
    // One of several options. Below 0 it reads as none of them.
    internal bool Picks;
    // Where writing also starts something: only keeps the value. For putting back the defaults, and undoing that.
    internal Action<float> Put;
    // The text is not a setting but is sent somewhere.
    internal bool Sent;
    // One switch for every option of a Many. In a Cast one for every character, and in each of these one for every skin.
    internal CenterBinding[] Each;
    internal Func<string> ReadText;
    internal Action<string> WriteText;
    // The button, or the button beside the text.
    internal Action<string> Press;
    // Words that change: the name of a line, the text of a note, the label of a button. Null keeps those of the catalogue.
    internal Func<string> Says, Label;
    // Not shown while this is false.
    internal Func<bool> Shown;
    // Where one press can change more than the value says: remembers all of it, and returns what puts it back.
    internal Func<Action> Keep;

    internal bool On => Read != null && Read() > .5f;

    internal CenterBinding SaysNow(Func<string> says) { Says = says; return this; }
    internal CenterBinding LabelNow(Func<string> label) { Label = label; return this; }
    internal CenterBinding ShownIf(Func<bool> shown) { Shown = shown; return this; }

    internal bool CanGoBack => Read != null && Write != null || Each != null || ReadText != null && Press != null && !Sent;
}

/// <summary>A part of a feature that can be put somewhere else. X grows to the right and Y downwards, whatever it is stored as.</summary>
internal sealed class CenterPlace
{
    internal string Name;
    internal Func<float> Scale, X, Y;
    internal Action<float> SetScale, SetX, SetY;
    internal float LeastScale, MostScale, LeastX, MostX, LeastY, MostY;
    // How far one press of an arrow goes.
    internal float StepX = 4f, StepY = 4f;
    // Instead of that, for a part that does not always follow its numbers: it keeps clear of others, or stops at the edge.
    internal Action<float, float> Step;
    internal Func<bool> Locked;
    internal Action<bool> SetLocked;
    internal Action Reset;
    // For a part that is only there now and then: shows how it will look while it is being put in place.
    internal Action<bool> Show;
    // Where size and place are not all there is: remembers it, and returns what puts it back.
    internal Func<Action> Keep;
    // Not offered while this is false, as nothing would be seen.
    internal Func<bool> There;
}

/// <summary>All bindings by "feature/item". The switch of a feature itself is "feature/on".</summary>
internal sealed class CenterStore
{
    private readonly Dictionary<string, CenterBinding> _items = new Dictionary<string, CenterBinding>();
    private readonly Dictionary<string, CenterPlace> _places = new Dictionary<string, CenterPlace>();
    private readonly Dictionary<string, Func<Action>> _also = new Dictionary<string, Func<Action>>();

    internal IEnumerable<string> ItemKeys => _items.Keys;
    internal IEnumerable<string> PlaceKeys => _places.Keys;

    internal CenterBinding Item(string feature, string id) => _items.TryGetValue(feature + "/" + id, out CenterBinding found) ? found : null;
    internal CenterPlace Place(string feature, string id) => _places.TryGetValue(feature + "/" + id, out CenterPlace found) ? found : null;

    internal CenterBinding Switch(string key, Func<bool> read, Action<bool> write, bool normal) =>
        _items[key] = SwitchOf(read, write, normal);

    internal static CenterBinding SwitchOf(Func<bool> read, Action<bool> write, bool normal) =>
        new CenterBinding { Read = () => read() ? 1f : 0f, Write = v => write(v > .5f), Normal = normal ? 1f : 0f };

    internal CenterBinding Choice(string key, Func<int> read, Action<int> write, int normal) =>
        _items[key] = new CenterBinding { Read = () => read(), Write = v => write((int)Math.Round(v)), Normal = normal, Picks = true };

    // As it is shown: a share of 0.8 is read and written as 80.
    internal CenterBinding Slide(string key, Func<float> read, Action<float> write, float normal) =>
        _items[key] = new CenterBinding { Read = read, Write = write, Normal = normal };

    internal CenterBinding Percent(string key, Func<float> read, Action<float> write, float normal) =>
        _items[key] = new CenterBinding { Read = () => read() * 100f, Write = v => write(v / 100f), Normal = normal * 100f };

    internal CenterBinding Many(string key, params CenterBinding[] each) => _items[key] = new CenterBinding { Each = each };

    internal CenterBinding Press(string key, Action press) => _items[key] = new CenterBinding { Press = _ => press() };

    internal CenterBinding Text(string key, Func<string> read, Action<string> press) =>
        _items[key] = new CenterBinding { ReadText = read, Press = press };

    internal CenterBinding Note(string key, Func<string> says) => _items[key] = new CenterBinding { Says = says };

    internal void Place(string key, CenterPlace place) => _places[key] = place;

    /// <summary>What else goes back with a feature, although it is not to be seen here. Returns what undoes it, or null when there was nothing to do.</summary>
    internal void Also(string feature, Func<Action> back) => _also[feature] = back;
    internal Func<Action> Also(string feature) => _also.TryGetValue(feature, out Func<Action> back) ? back : null;
}
