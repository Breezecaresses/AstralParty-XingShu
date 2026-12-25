using System;
using System.Text;
#if !XINGSHU_COLOR_NAME_UNIT_TEST
using XingShuRuntime.Core;
#endif

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Per-account custom nickname styling profile (pure C# data model + safe escaped KV serialization).
    /// </summary>
    internal sealed class ColorNameProfile
    {
        internal string CustomText = string.Empty;
        internal string SolidColor = string.Empty;
        internal string GradStart = string.Empty;
        internal string GradEnd = string.Empty;
        internal int GradDirection;
        internal int FontSize;
        internal int Pattern;
        internal string Effects = string.Empty;

        // Transient runtime fallback nick (not persisted inside UID blob).
        internal string FallbackPlainNick = string.Empty;

        internal bool HasCustomVisual =>
            !string.IsNullOrWhiteSpace(CustomText)
            || !string.IsNullOrEmpty(SolidColor)
            || (!string.IsNullOrEmpty(GradStart) && !string.IsNullOrEmpty(GradEnd))
            || FontSize > 0
            || Pattern > 0
            || !string.IsNullOrEmpty(Effects);

        internal void ResetVisual()
        {
            CustomText = string.Empty;
            SolidColor = string.Empty;
            GradStart = string.Empty;
            GradEnd = string.Empty;
            GradDirection = 0;
            FontSize = 0;
            Pattern = 0;
            Effects = string.Empty;
        }

        internal ColorNameProfile Clone()
        {
            return new ColorNameProfile
            {
                CustomText = CustomText ?? string.Empty,
                SolidColor = SolidColor ?? string.Empty,
                GradStart = GradStart ?? string.Empty,
                GradEnd = GradEnd ?? string.Empty,
                GradDirection = GradDirection,
                FontSize = FontSize,
                Pattern = Pattern,
                Effects = Effects ?? string.Empty,
                FallbackPlainNick = FallbackPlainNick ?? string.Empty,
            };
        }

        internal string Serialize()
        {
            var sb = new StringBuilder(128);
            sb.Append("v1")
              .Append("|t=").Append(Escape(CustomText))
              .Append("|c=").Append(Escape(SolidColor))
              .Append("|gs=").Append(Escape(GradStart))
              .Append("|ge=").Append(Escape(GradEnd))
              .Append("|gd=").Append(GradDirection)
              .Append("|sz=").Append(FontSize)
              .Append("|pt=").Append(Pattern)
              .Append("|fx=").Append(Escape(Effects));
            return sb.ToString();
        }

        internal static ColorNameProfile Deserialize(string raw)
        {
            var p = new ColorNameProfile();
            if (string.IsNullOrEmpty(raw)) return p;

            string[] tokens = raw.Split('|');
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i];
                int eq = tok.IndexOf('=');
                if (eq <= 0) continue;
                string key = tok.Substring(0, eq);
                string val = tok.Substring(eq + 1);
                switch (key)
                {
                    case "t":
                        p.CustomText = Unescape(val);
                        break;
                    case "c":
                        p.SolidColor = ColorNamePalettes.NormalizeHexRgb(Unescape(val));
                        break;
                    case "gs":
                        p.GradStart = ColorNamePalettes.NormalizeHexRgb(Unescape(val));
                        break;
                    case "ge":
                        p.GradEnd = ColorNamePalettes.NormalizeHexRgb(Unescape(val));
                        break;
                    case "gd":
                        if (int.TryParse(val, out int gd))
                        {
                            p.GradDirection = gd < 0 ? 0 : (gd > 2 ? 2 : gd);
                        }
                        break;
                    case "sz":
                        if (int.TryParse(val, out int sz))
                        {
                            p.FontSize = sz <= 0 ? 0 : (sz < ColorNameRenderer.MinSizePx ? ColorNameRenderer.MinSizePx : (sz > ColorNameRenderer.MaxSizePx ? ColorNameRenderer.MaxSizePx : sz));
                        }
                        break;
                    case "pt":
                        if (int.TryParse(val, out int pt))
                        {
                            p.Pattern = pt < 0 ? 0 : (pt > 5 ? 5 : pt);
                        }
                        break;
                    case "fx":
                        p.Effects = ColorNameRenderer.NormalizeEffects(Unescape(val));
                        break;
                }
            }
            return p;
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '%': sb.Append("%25"); break;
                    case '|': sb.Append("%7C"); break;
                    case '=': sb.Append("%3D"); break;
                    case '\r': sb.Append("%0D"); break;
                    case '\n': sb.Append("%0A"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('%') < 0) return s ?? string.Empty;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '%' && i + 2 < s.Length)
                {
                    string code = s.Substring(i + 1, 2).ToUpperInvariant();
                    switch (code)
                    {
                        case "25": sb.Append('%'); i += 2; continue;
                        case "7C": sb.Append('|'); i += 2; continue;
                        case "3D": sb.Append('='); i += 2; continue;
                        case "0D": sb.Append('\r'); i += 2; continue;
                        case "0A": sb.Append('\n'); i += 2; continue;
                    }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Per-UID profile persistence store backed by XingShuConfigService (PlayerPrefs/XingShuPreferences).
    /// Automatically switches profiles on account change/logout and maintains a monotonic Version counter.
    /// </summary>
    internal static class ColorNameProfileStore
    {
        private const string KeyPrefixFallback = "XINGSHU_COLOR_NAME_UID_";

        private static Func<string, string> _readString;
        private static Action<string, string> _writeString;
        private static Action<string> _deleteKey;
        private static Action _saveStore;

        private static long _activeUid;
        private static string _activePlainNick = string.Empty;
        private static ColorNameProfile _current = new ColorNameProfile();
        private static string _ubbFull = string.Empty;
        private static string _ubbCompact = string.Empty;
        private static int _version = 1;
        private static bool _hasLoadedInitial;

        internal static long ActiveUid => _activeUid;
        internal static string ActivePlainNick => _activePlainNick;
        internal static ColorNameProfile Current => _current;
        internal static string UbbFull => _ubbFull;
        internal static string UbbCompact => _ubbCompact;
        internal static int Version => _version;

        internal static bool HasActiveCustomStyle
        {
            get
            {
                if (_current == null || !_current.HasCustomVisual) return false;
                if (string.IsNullOrEmpty(_ubbFull)) return false;
                return !string.Equals(_ubbFull, _activePlainNick, StringComparison.Ordinal)
                    || ColorNamePolicy.ContainsRichTags(_ubbFull);
            }
        }

        internal static string BuildStorageKey(long uid)
        {
#if !XINGSHU_COLOR_NAME_UNIT_TEST
            string prefix = XingShuConfigKeys.ColorNameUidPrefix;
#else
            string prefix = KeyPrefixFallback;
#endif
            return prefix + (uid > 0L ? uid : 0L);
        }

        internal static void ConfigureStorageForTests(
            Func<string, string> readString,
            Action<string, string> writeString,
            Action<string> deleteKey,
            Action saveStore)
        {
            _readString = readString;
            _writeString = writeString;
            _deleteKey = deleteKey;
            _saveStore = saveStore;
            _activeUid = 0L;
            _activePlainNick = string.Empty;
            _current = new ColorNameProfile();
            _ubbFull = string.Empty;
            _ubbCompact = string.Empty;
            _hasLoadedInitial = false;
            _version++;
        }

        private static void EnsureDefaultStorage()
        {
            if (_readString != null) return;
#if !XINGSHU_COLOR_NAME_UNIT_TEST
            _readString = key => XingShuConfigService.GetString(key, string.Empty);
            _writeString = (key, val) => XingShuConfigService.SetString(key, val);
            _deleteKey = key => XingShuConfigService.ResetKey(key);
            _saveStore = () => XingShuConfigService.Save();
#else
            _readString = _ => string.Empty;
            _writeString = (_, __) => { };
            _deleteKey = _ => { };
            _saveStore = () => { };
#endif
        }

        /// <summary>
        /// Synchronizes active account identity (called from runtime tick).
        /// Automatically loads the new UID's saved profile when switching accounts or logging out.
        /// </summary>
        internal static bool SyncActiveAccount(long uid, string rawAccountNick)
        {
            EnsureDefaultStorage();
            long normalizedUid = uid > 0L ? uid : 0L;
            string plainNick = ColorNamePolicy.StripRichTags(rawAccountNick ?? string.Empty);

            bool uidChanged = !_hasLoadedInitial || normalizedUid != _activeUid;
            bool nickChanged = !string.Equals(plainNick, _activePlainNick, StringComparison.Ordinal);
            if (!uidChanged && !nickChanged)
            {
                return false;
            }

            _hasLoadedInitial = true;
            _activeUid = normalizedUid;
            _activePlainNick = plainNick;

            if (uidChanged)
            {
                if (_activeUid > 0L)
                {
                    string raw = _readString(BuildStorageKey(_activeUid));
                    _current = ColorNameProfile.Deserialize(raw);
                }
                else
                {
                    // Logged out -> reset to guest/default profile so previous UID's custom text never bleeds over.
                    _current = new ColorNameProfile();
                }
            }

            _current.FallbackPlainNick = _activePlainNick;
            RecompileAndBumpVersion();
            return true;
        }

        internal static void MutateAndSave(Action<ColorNameProfile> mutator)
        {
            EnsureDefaultStorage();
            if (_current == null) _current = new ColorNameProfile();
            mutator?.Invoke(_current);
            SaveCurrent();
        }

        internal static void SaveCurrent()
        {
            EnsureDefaultStorage();
            if (_current == null) _current = new ColorNameProfile();
            _current.FallbackPlainNick = _activePlainNick;

            string key = BuildStorageKey(_activeUid);
            if (_current.HasCustomVisual)
            {
                _writeString(key, _current.Serialize());
            }
            else
            {
                _deleteKey(key);
            }
            _saveStore();
            RecompileAndBumpVersion();
        }

        internal static void ResetCurrent()
        {
            EnsureDefaultStorage();
            if (_current == null) _current = new ColorNameProfile();
            _current.ResetVisual();
            _current.FallbackPlainNick = _activePlainNick;
            _deleteKey(BuildStorageKey(_activeUid));
            _saveStore();
            RecompileAndBumpVersion();
        }

        private static void RecompileAndBumpVersion()
        {
            if (_current == null)
            {
                _ubbFull = string.Empty;
                _ubbCompact = string.Empty;
            }
            else
            {
                ColorNameRenderer.ComposeUbb(_current, _activePlainNick, out _ubbFull, out _ubbCompact);
            }
            _version++;
        }
    }
}
