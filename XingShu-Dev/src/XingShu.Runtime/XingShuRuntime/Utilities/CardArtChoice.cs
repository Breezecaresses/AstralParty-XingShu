using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Persisted settings store for per-card custom artwork replacement (<c>card-art-choice</c>).
/// Mirrors <see cref="PortraitChoice"/>: every mutation saves immediately and bumps <see cref="Version"/>.
/// </summary>
internal static class CardArtChoice
{
    private static CardArtChoiceList _choices;
    private static bool _enabled;
    private static int _cropMode;

    /// <summary>Monotonic revision counter incremented on every persisted change.</summary>
    internal static int Version { get; private set; }

    internal static bool Enabled
    {
        get
        {
            Load();
            return _enabled;
        }
    }

    internal static int CropMode
    {
        get
        {
            Load();
            return _cropMode;
        }
    }

    internal static CardArtChoiceList Choices
    {
        get
        {
            Load();
            return _choices;
        }
    }

    internal static string Text
    {
        get => Choices.Text;
        set => Change(() => Choices.Text = value);
    }

    internal static void SetEnabled(bool enabled)
    {
        Load();
        if (_enabled == enabled) return;
        _enabled = enabled;
        Save();
    }

    internal static void SetCropMode(int mode)
    {
        Load();
        int clamped = mode == 1 ? 1 : 0;
        if (_cropMode == clamped) return;
        _cropMode = clamped;
        Save();
    }

    internal static void SetFollow(string imageKey) => Change(() => Choices.SetFollow(imageKey));

    internal static void SetVanilla(string imageKey) => Change(() => Choices.SetVanilla(imageKey));

    internal static void SetCustom(string imageKey, string relativeFile, int crop = CardArtChoicePolicy.CropFollow) =>
        Change(() => Choices.SetCustom(imageKey, relativeFile, crop));

    internal static void SetCrop(string imageKey, int crop) => Change(() => Choices.SetCrop(imageKey, crop));

    internal static void ClearAll() => Change(() => Choices.ClearAll());

    /// <summary>Applies an external sidecar update from XingShu Hub in one save without triggering echo loops.</summary>
    internal static bool ApplyFromSidecar(bool enabled, int cropMode, string choicesText)
    {
        Load();
        int clampedCrop = cropMode == 1 ? 1 : 0;
        var parsed = new CardArtChoiceList(choicesText ?? "");
        string normalized = parsed.Text;
        if (_enabled == enabled && _cropMode == clampedCrop && string.Equals(_choices.Text, normalized, StringComparison.Ordinal))
            return false;
        _enabled = enabled;
        _cropMode = clampedCrop;
        _choices.Text = normalized;
        Save();
        return true;
    }

    internal static Action Keep(string imageKey)
    {
        Action back = Choices.Keep(imageKey);
        return () => Change(back);
    }

    internal static Action KeepAll()
    {
        string snapshot = Choices.Text;
        return () => Text = snapshot;
    }

    private static void Change(Action change)
    {
        Load();
        string was = _choices.Text;
        change();
        if (_choices.Text != was) Save();
    }

    private static void Load()
    {
        if (_choices != null) return;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.CardArtChoiceEnabled, XingShuConfigKeys.CardArtChoiceEnabledDefault);
        _cropMode = XingShuConfigService.GetInt(XingShuConfigKeys.CardArtCropMode, XingShuConfigKeys.CardArtCropModeDefault) == 1 ? 1 : 0;
        _choices = new CardArtChoiceList(XingShuConfigService.GetString(XingShuConfigKeys.CardArtChoices, XingShuConfigKeys.CardArtChoicesDefault));
    }

    private static void Save()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CardArtChoiceEnabled, _enabled);
        XingShuConfigService.SetInt(XingShuConfigKeys.CardArtCropMode, _cropMode);
        XingShuConfigService.SetString(XingShuConfigKeys.CardArtChoices, _choices.Text);
        XingShuConfigService.Save();
        Version++;
    }
}
