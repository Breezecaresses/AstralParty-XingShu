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
/// the game saves it and tells its server. A skin can also be shown in an older edition of either version
/// (<see cref="PortraitEditions"/>), once <see cref="PortraitEditionArt"/> has read the pictures of it.
/// </summary>
internal sealed class PortraitChoiceRuntime : MonoBehaviour
{
    private const float LookEvery = .25f;

    // Everybody follows the game.
    private static readonly PortraitChoiceList Nobody = new PortraitChoiceList();

    private static PortraitChoiceRuntime _instance;
    // The addresses that were found, and those the log already knows to be missing.
    private static readonly HashSet<string> Found = new HashSet<string>(), Told = new HashSet<string>();
    // The editions that were asked about, and whether the game shows them by itself.
    private static readonly Dictionary<PortraitEdition, bool> Shows = new Dictionary<PortraitEdition, bool>();
    private static PropertyInfo _locators, _needs, _data;
    private static MethodInfo _locate;
    private static bool _toldAddresses, _toldSizes;

    private readonly PanelGuard _guard = new PanelGuard("PortraitChoice");
    private PortraitChoiceRecords _records;
    // What is in the records, by the versions of the choices and of the pictures that have come.
    private int _put = -1;
    private float _next;
    private int _foreign;
    private bool _toldMissing;

    /// <summary>The pictures as the game has them. Null until it has read its tables.</summary>
    internal static PortraitChoiceRecords Records => _instance != null ? _instance._records : null;

    /// <summary>Whether the game shows an edition by itself.</summary>
    internal static bool Runs(PortraitEdition one)
    {
        if (Shows.TryGetValue(one, out bool shows)) return shows;
        bool read = true;
        // The pictures of the game for phones are packed in another way.
        shows = PortraitEditions.Shown(one, Application.version, Application.platform == RuntimePlatform.Android ? (Func<string, int>)null : address =>
        {
            if (!read) return 0;
            try
            {
                return Packed(address);
            }
            catch (Exception ex)
            {
                read = false;
                if (!_toldSizes) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The game cannot be asked how large its pictures are. Its version tells which editions it has: " + ex);
                _toldSizes = true;
                return 0;
            }
        });
        if (read) Shows[one] = shows;
        return shows;
    }

    /// <summary>The edition that was chosen for a skin in one of its versions, if it is not the one that the game shows by itself.</summary>
    internal static PortraitEdition Edition(PortraitChoiceRecords.Skin skin, int version)
    {
        PortraitEdition one = PortraitEditions.Find(PortraitChoice.Editions.Of(skin.Character, skin.ItemId));
        return one == null || Runs(one) || Array.IndexOf(skin.Editions(version), one) < 0 ? null : one;
    }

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
        try
        {
            PortraitEditionArt.Tick();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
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
            PortraitEditionArt.End();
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
            Shows.Clear();
            _put = -1;
        }
        int version = PortraitChoice.Version + PortraitEditionArt.Version;
        if (_put == version && !PortraitEditionArt.Owed) return;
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
        PortraitEditionArt.WantNothing();
        bool changed = _records.Put(choices, There, out int foreign, choices == Nobody ? null : (Func<PortraitChoiceRecords.Skin, int, PortraitEdition>)Older);
        if (foreign > 0 && foreign != _foreign)
            XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] " + foreign + " pictures were changed by something else and are left as they are.");
        _foreign = foreign;
        if (changed) Redraw();
    }

    // Until its pictures have come the skin has those of the game.
    private static PortraitEdition Older(PortraitChoiceRecords.Skin skin, int version)
    {
        PortraitEdition one = Edition(skin, version);
        return one != null && PortraitEditionArt.Want(one) ? one : null;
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
            if (Locate(address, out _))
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

    // How many bytes the bundle of a picture takes, as the catalogue of the game says. 0 if there is none. Every picture of a
    // person has one of its own, and it is the first of what it needs.
    private static int Packed(string address)
    {
        if (!Locate(address, out object found) || !(found is IEnumerable places)) return 0;
        if (_needs == null)
        {
            Type place = _locate.GetParameters()[2].ParameterType.GetElementType()?.GetGenericArguments()[0];
            _data = place?.GetProperty("Data");
            _needs = place?.GetProperty("Dependencies");
        }
        if (_needs == null || _data == null) throw new MissingMemberException("IResourceLocation.Dependencies, IResourceLocation.Data");
        foreach (object place in places)
        {
            if (place == null || !(_needs.GetValue(place, null) is IEnumerable needs)) continue;
            foreach (object bundle in needs)
            {
                object about = bundle == null ? null : _data.GetValue(bundle, null);
                object size = about?.GetType().GetProperty("BundleSize")?.GetValue(about, null);
                if (size != null) return (int)Math.Min(int.MaxValue, Convert.ToInt64(size));
                break;
            }
        }
        return 0;
    }

    // Without a reference: the runtime is built without this assembly.
    private static bool Locate(string address, out object found)
    {
        found = null;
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
            var asks = new object[] { address, null, null };
            if (!(bool)_locate.Invoke(locator, asks)) continue;
            found = asks[2];
            return true;
        }
        if (!asked) throw new InvalidOperationException("The game has not read its catalogue.");
        return false;
    }
}
