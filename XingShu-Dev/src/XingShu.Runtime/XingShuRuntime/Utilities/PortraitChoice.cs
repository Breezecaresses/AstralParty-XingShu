using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// The versions somebody has chosen for characters and their skins, and the editions of these. They are the same for all accounts.
internal static class PortraitChoice
{
    // Between both in Text. Neither of them has it.
    private const char And = '|';

    private static PortraitChoiceList _choices;
    private static PortraitEditionList _editions;
    private static bool _enabled;

    // Grows with every change.
    internal static int Version { get; private set; }

    internal static bool Enabled
    {
        get
        {
            Load();
            return _enabled;
        }
    }

    internal static PortraitChoiceList Choices
    {
        get
        {
            Load();
            return _choices;
        }
    }

    internal static PortraitEditionList Editions
    {
        get
        {
            Load();
            return _editions;
        }
    }

    // Everything at once. Without anything chosen it is empty.
    internal static string Text
    {
        get => Editions.Text.Length == 0 ? Choices.Text : Choices.Text + And + Editions.Text;
        set => Change(() =>
        {
            int and = value.IndexOf(And);
            Choices.Text = and < 0 ? value : value.Substring(0, and);
            Editions.Text = and < 0 ? "" : value.Substring(and + 1);
        });
    }

    // For all skins of a character. They have the pictures of the game then.
    internal static void Set(int character, int choice) => Change(() =>
    {
        Choices.Set(character, choice);
        Editions.Clear(character);
    });

    // For one of those that are seen, in an edition of that version (id), or in the one of the game.
    internal static void Set(int character, int skin, int choice, int[] seen, string id = "") => Change(() =>
    {
        Choices.Set(character, skin, choice, Editions.Alike(character, skin, id, seen));
        Editions.Set(character, skin, id);
    });

    // Remembers what was chosen for a character, and returns what puts it back.
    internal static Action Keep(int character)
    {
        Action back = Choices.Keep(character), editions = Editions.Keep(character);
        return () => Change(() =>
        {
            back();
            editions();
        });
    }

    internal static void SetEnabled(bool enabled)
    {
        Load();
        if (_enabled == enabled) return;
        _enabled = enabled;
        Save();
    }

    private static void Change(Action change)
    {
        string was = Text;
        change();
        if (Text != was) Save();
    }

    private static void Load()
    {
        if (_choices != null) return;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PortraitChoiceEnabled, XingShuConfigKeys.PortraitChoiceEnabledDefault);
        _choices = new PortraitChoiceList(XingShuConfigService.GetString(XingShuConfigKeys.PortraitChoices, XingShuConfigKeys.PortraitChoicesDefault));
        _editions = new PortraitEditionList(XingShuConfigService.GetString(XingShuConfigKeys.PortraitEditions, XingShuConfigKeys.PortraitEditionsDefault));
    }

    private static void Save()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PortraitChoiceEnabled, _enabled);
        XingShuConfigService.SetString(XingShuConfigKeys.PortraitChoices, _choices.Text);
        XingShuConfigService.SetString(XingShuConfigKeys.PortraitEditions, _editions.Text);
        XingShuConfigService.Save();
        Version++;
    }
}
