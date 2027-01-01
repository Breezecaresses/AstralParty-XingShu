using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Features;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Takes over what was set in the launcher, and lets it know what was set in the game. The launcher writes while the game
/// runs in the background, so looking again when the game comes back to the front is enough.
/// </summary>
internal static class SpeedLauncher
{
    private const double Quiet = 1d;
    private static readonly XingShuShortcut[] Shortcuts = { XingShuShortcut.Acceleration, XingShuShortcut.SpeedFaster, XingShuShortcut.SpeedSlower, XingShuShortcut.SpeedHold };

    private static int _seen, _seenKeys;
    private static double _writeAt = -1d;
    private static string _written;
    private static bool _failed;

    private static string PathOf => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", SpeedLink.FileName);

    // On a phone there is no launcher beside the game.
    private static bool Off => _failed || !XingShuSpeedEngineCoordinator.SupportsNativeEngine;

    internal static void Take()
    {
        if (Off) return;
        try
        {
            string path = PathOf;
            string text = File.Exists(path) ? File.ReadAllText(path) : null;
            SpeedLink link = SpeedLink.Read(text);
            if (link.FromLauncher) Apply(link);
            else if (text != null && text == Now().Write())
            {
                _written = text;
                Remember();
                return;
            }
            // What was taken over is confirmed, also when a key could not be.
            _written = null;
            Write();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private static void Apply(SpeedLink link)
    {
        if (link.System is bool system) XingShuSpeedEngineCoordinator.SwitchEngine(system ? XingShuSpeedEngineMode.NativeHook : XingShuSpeedEngineMode.ManagedXingShu);
        if (link.Step is float step) SpeedSettings.StepSize = step;
        if (link.Speed is float speed) SpeedControls.SetSpeed(Mathf.Max(speed, SpeedControls.Least));
        if (link.On is bool on && on != SpeedControls.Switched)
        {
            if (on && SpeedRules.IsNormal(SpeedControls.Chosen)) SpeedControls.SetSpeed(SpeedRules.Usual);
            SpeedControls.Switch(on);
            SpeedPad.Tell(on && !SpeedControls.CanChange ? SpeedControls.NoComponent : null);
        }

        // Two keys may have changed places, so all of them are let go first.
        var wanted = new List<(XingShuShortcut action, KeyCode key, XingShuHotkeyModifiers modifiers)>();
        for (int i = 0; i < Shortcuts.Length; i++)
        {
            if (link.Keys[i] == null || !TryRead(link.Keys[i], out KeyCode key, out XingShuHotkeyModifiers modifiers)) continue;
            XingShuHotkeys.Binding now = XingShuHotkeys.Get(Shortcuts[i]);
            if (now.Key != key || now.Modifiers != modifiers) wanted.Add((Shortcuts[i], key, modifiers));
        }
        var before = new List<(KeyCode key, XingShuHotkeyModifiers modifiers)>();
        foreach (var each in wanted)
        {
            XingShuHotkeys.Binding now = XingShuHotkeys.Get(each.action);
            before.Add((now.Key, now.Modifiers));
            XingShuHotkeys.TrySet(each.action, KeyCode.None, XingShuHotkeyModifiers.None, out _);
        }
        for (int i = 0; i < wanted.Count; i++)
        {
            if (XingShuHotkeys.TrySet(wanted[i].action, wanted[i].key, wanted[i].modifiers, out string problem)) continue;
            Debug.LogWarning("[XingShu GameSpeed] 启动器里设的按键没有用上: " + problem);
            XingShuHotkeys.TrySet(wanted[i].action, before[i].key, before[i].modifiers, out _);
        }
    }

    private static bool TryRead(string binding, out KeyCode key, out XingShuHotkeyModifiers modifiers)
    {
        key = KeyCode.None;
        modifiers = XingShuHotkeyModifiers.None;
        if (!SpeedLink.Split(binding, out string name, out List<string> with)) return false;
        if (name.Length == 0) return true;
        // Numbers would be taken for the number of a key.
        if (char.IsDigit(name[0]) || !Enum.TryParse(name, false, out key)) return false;
        foreach (string each in with) modifiers |= each == "Ctrl" ? XingShuHotkeyModifiers.Ctrl : each == "Shift" ? XingShuHotkeyModifiers.Shift : XingShuHotkeyModifiers.Alt;
        return true;
    }

    private static string Name(XingShuHotkeys.Binding binding)
    {
        if (binding.Key == KeyCode.None) return "";
        XingShuHotkeyModifiers with = binding.Modifiers;
        return ((with & XingShuHotkeyModifiers.Ctrl) != 0 ? "Ctrl+" : "") + ((with & XingShuHotkeyModifiers.Shift) != 0 ? "Shift+" : "") + ((with & XingShuHotkeyModifiers.Alt) != 0 ? "Alt+" : "") + binding.Key;
    }

    private static SpeedLink Now()
    {
        var link = new SpeedLink { On = SpeedControls.Switched, System = SpeedControls.Native, Speed = SpeedControls.Chosen, Step = SpeedSettings.StepSize };
        for (int i = 0; i < Shortcuts.Length; i++) link.Keys[i] = Name(XingShuHotkeys.Get(Shortcuts[i]));
        return link;
    }

    /// <summary>The slider changes the speed in every frame, so this waits until it has been still for a moment.</summary>
    internal static void Tick(double real)
    {
        if (Off) return;
        if (_seen != SpeedControls.Revision || _seenKeys != XingShuHotkeys.Revision)
        {
            Remember();
            _writeAt = real + Quiet;
        }
        if (_writeAt < 0d || real < _writeAt) return;
        try { Write(); }
        catch (Exception ex) { Fail(ex); }
    }

    internal static void Leave()
    {
        if (Off || _writeAt < 0d) return;
        try { Write(); }
        catch (Exception ex) { Fail(ex); }
    }

    private static void Write()
    {
        _writeAt = -1d;
        Remember();
        string text = Now().Write();
        if (text == _written) return;
        string path = PathOf;
        // Without this folder the launcher has not set the game up.
        if (!Directory.Exists(Path.GetDirectoryName(path))) return;
        File.WriteAllText(path, text);
        _written = text;
    }

    private static void Remember()
    {
        _seen = SpeedControls.Revision;
        _seenKeys = XingShuHotkeys.Revision;
    }

    private static void Fail(Exception ex)
    {
        _failed = true;
        Debug.LogWarning("[XingShu GameSpeed] 不再与启动器同步加速设置: " + ex.Message);
    }
}
