using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// The versions somebody has chosen for characters and their skins. They are the same for all accounts.
internal static class PortraitChoice
{
    private static PortraitChoiceList _choices;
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

    // All of them at once, as they are saved.
    internal static string Text
    {
        get => Choices.Text;
        set => Change(() => Choices.Text = value);
    }

    // For all skins of a character.
    internal static void Set(int character, int choice) => Change(() => Choices.Set(character, choice));

    // For one of those that are seen.
    internal static void Set(int character, int skin, int choice, int[] seen) => Change(() => Choices.Set(character, skin, choice, seen));

    // Remembers what was chosen for a character, and returns what puts it back.
    internal static Action Keep(int character)
    {
        Action back = Choices.Keep(character);
        return () => Change(back);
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
        string was = Choices.Text;
        change();
        if (_choices.Text != was) Save();
    }

    private static void Load()
    {
        if (_choices != null) return;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PortraitChoiceEnabled, XingShuConfigKeys.PortraitChoiceEnabledDefault);
        _choices = new PortraitChoiceList(XingShuConfigService.GetString(XingShuConfigKeys.PortraitChoices, XingShuConfigKeys.PortraitChoicesDefault));
    }

    private static void Save()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PortraitChoiceEnabled, _enabled);
        XingShuConfigService.SetString(XingShuConfigKeys.PortraitChoices, _choices.Text);
        XingShuConfigService.Save();
        Version++;
    }
}
