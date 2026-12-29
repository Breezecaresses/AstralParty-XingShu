using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone official module <c>portrait-choice</c> (立绘版本): shows single characters, or single skins of them, in the angel
/// version (纯真天使) or in the usual one, whatever the switch of the game (直播模式) says. It changes the records of these skins
/// that the game holds in memory, and puts them back when it is switched off or unloaded. The switch itself is left alone:
/// the game saves it and tells its server.
/// </summary>
internal sealed class PortraitChoiceRuntime : MonoBehaviour
{
    private const float LookEvery = .25f;

    // Everybody follows the game.
    private static readonly PortraitChoiceList Nobody = new PortraitChoiceList();

    private static PortraitChoiceRuntime _instance;
    // The addresses that were found, and those the log already knows to be missing.
    private static readonly HashSet<string> Found = new HashSet<string>(), Told = new HashSet<string>();
    private static PropertyInfo _locators;
    private static MethodInfo _locate;
    private static bool _toldAddresses;

    private readonly PanelGuard _guard = new PanelGuard("PortraitChoice");
    private PortraitChoiceRecords _records;
    // The choices that are in the records, by their version.
    private int _put = -1;
    private float _next;
    private int _foreign;
    private bool _toldMissing;

    /// <summary>The pictures as the game has them. Null until it has read its tables.</summary>
    internal static PortraitChoiceRecords Records => _instance != null ? _instance._records : null;

    internal static void Install(GameObject host)
    {
        if (host == null) return;
        if (!LauncherModules.CanLoad(nameof(PortraitChoiceRuntime))) return;
        PortraitChoiceRuntime existing = host.GetComponent<PortraitChoiceRuntime>();
        if (existing == null) existing = host.AddComponent<PortraitChoiceRuntime>();
        _instance = existing;
    }

    private void Update()
    {
        if (Time.unscaledTime < _next || !_guard.Ready) return;
        _next = Time.unscaledTime + LookEvery;
        try
        {
            if (LauncherModules.CanLoad(nameof(PortraitChoiceRuntime))) Look();
            else PutBack();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            try
            {
                PutBack();
            }
            catch (Exception)
            {
                // It has been reported why. The next look tries again.
            }
        }
    }

    private void OnDestroy()
    {
        try
        {
            _records?.Put(Nobody, There, out _);
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
        if (_instance == this) _instance = null;
    }

    private void Look()
    {
        // The language comes after all tables.
        if (GameSettings.languageType == LanguageType.None || StaticConfigure.Skin == null || StaticConfigure.Character?.Infos == null) return;
        if (PortraitChoiceRecords.Missing.Length > 0)
        {
            if (_toldMissing) return;
            _toldMissing = true;
            XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] This version of the game does not have " + PortraitChoiceRecords.Missing + ". Nothing is changed.");
            return;
        }
        if (_records == null || _records.Table != StaticConfigure.Skin)
        {
            _records = new PortraitChoiceRecords(StaticConfigure.Skin, StaticConfigure.Character.Infos);
            _put = -1;
        }
        int version = PortraitChoice.Version;
        if (_put == version) return;
        // First, so that it is put back if something goes wrong halfway.
        _put = version;
        Put(PortraitChoice.Enabled ? PortraitChoice.Choices : Nobody);
    }

    private void PutBack()
    {
        if (_records == null || _put < 0) return;
        _put = -1;
        Put(Nobody);
    }

    private void Put(PortraitChoiceList choices)
    {
        bool changed = _records.Put(choices, There, out int foreign);
        if (foreign > 0 && foreign != _foreign)
            XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] " + foreign + " pictures were changed by something else and are left as they are.");
        _foreign = foreign;
        if (changed) Redraw();
    }

    // The player's own character in a match is all that would stay as it is for long. Other pages read the pictures when
    // they are opened, which is how the switch of the game works, too.
    private static void Redraw()
    {
        try
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.inst.battle;
            if (battle?.battleInfo?.IsOpen() != true) return;
            // It only draws the character again. The switch goes with it as it stands. This is called by its name, and nothing
            // here is declared with the type of the panel, so that a newer game without one of them does not cost the plugin
            // its other modules because of this. tools/check_runtime_compatibility.ps1 makes sure that it is there.
            MethodInfo draw = battle.battleInfo.GetType().GetMethod("AdultMode", new[] { typeof(bool) });
            if (draw == null) throw new MissingMethodException("BattleInfoPanel", "AdultMode");
            draw.Invoke(battle.battleInfo, new object[] { GameSettings.angelMode });
        }
        catch (Exception ex)
        {
            // The pictures are right all the same, the next page shows them.
            XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The match was not drawn again: " + ex);
        }
    }

    // ── Addresses ──

    // Whether the game finds something under an address. A match only begins once the skill videos of everybody in it are
    // loaded, so one that is missing would keep it from beginning. Where the game cannot be asked, the answer is no.
    private static bool There(string address)
    {
        if (string.IsNullOrEmpty(address)) return false;
        if (Found.Contains(address)) return true;
        try
        {
            if (Locate(address))
            {
                Found.Add(address);
                return true;
            }
            // Asked again when something else is chosen or the game reads its tables anew.
            if (Told.Add(address)) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The game has no " + address + ". This skill video follows its switch.");
        }
        catch (Exception ex)
        {
            if (!_toldAddresses) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The game cannot be asked for its skill videos. They follow its switch: " + ex);
            _toldAddresses = true;
        }
        return false;
    }

    // Without a reference: the runtime is built without this assembly.
    private static bool Locate(string address)
    {
        if (_locate == null)
        {
            Assembly library = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), one => one.GetName().Name == "Unity.Addressables");
            _locators = library?.GetType("UnityEngine.AddressableAssets.Addressables")?.GetProperty("ResourceLocators", BindingFlags.Static | BindingFlags.Public);
            _locate = library?.GetType("UnityEngine.AddressableAssets.ResourceLocators.IResourceLocator")?.GetMethod("Locate");
        }
        if (_locators == null || _locate == null) throw new MissingMemberException("Addressables.ResourceLocators, IResourceLocator.Locate");
        bool asked = false;
        foreach (object locator in (IEnumerable)_locators.GetValue(null, null))
        {
            // This one says yes to everything.
            if (locator == null || locator.GetType().Name == "LegacyResourcesLocator") continue;
            asked = true;
            if ((bool)_locate.Invoke(locator, new object[] { address, null, null })) return true;
        }
        if (!asked) throw new InvalidOperationException("The game has not read its catalogue.");
        return false;
    }
}
