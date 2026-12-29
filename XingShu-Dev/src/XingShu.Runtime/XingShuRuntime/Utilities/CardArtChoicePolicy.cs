using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Pure rules and serialization for per-card custom artwork replacement (<c>card-art-choice</c>).
/// Pure C# (no engine or game-table references) so unit tests run standalone without the game.
/// </summary>
internal static class CardArtChoicePolicy
{
    internal const int Follow = 0, Vanilla = 1, Custom = 2;
    internal const int CropFollow = 0, CropCover = 1, CropFit = 2;

    internal static bool KnownMode(int mode) => mode == Follow || mode == Vanilla || mode == Custom;

    internal static bool KnownCrop(int crop) => crop == CropFollow || crop == CropCover || crop == CropFit;

    internal static int EffectiveCrop(int cardCrop, int globalCrop)
    {
        if (cardCrop == CropCover || cardCrop == CropFit) return cardCrop;
        return globalCrop == 1 ? CropFit : CropCover;
    }

    /// <summary>
    /// Normalizes a card texture URL into a canonical card key
    /// (e.g. <c>UT_HandCard_10001</c> or <c>UT_Event_30001</c>, stripping path, query, extension, and <c>_sfw</c>).
    /// </summary>
    internal static string CanonicalKey(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        string clean = url.Replace('\\', '/').Trim();
        int query = clean.IndexOfAny(new[] { '?', '#' });
        if (query >= 0) clean = clean.Substring(0, query);
        int slash = clean.LastIndexOf('/');
        if (slash >= 0) clean = clean.Substring(slash + 1);
        int dot = clean.LastIndexOf('.');
        if (dot > 0) clean = clean.Substring(0, dot);
        if (clean.EndsWith("_sfw", StringComparison.OrdinalIgnoreCase) && clean.Length > 4)
            clean = clean.Substring(0, clean.Length - 4);
        return clean.Trim();
    }

    internal static bool IsCardOrEventKey(string url)
    {
        string key = CanonicalKey(url);
        return key.StartsWith("UT_HandCard_", StringComparison.OrdinalIgnoreCase)
            || key.StartsWith("UT_Event_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Validates and normalizes a relative custom image path inside <c>custom_cards/</c>.
    /// Rejects absolute paths, drive prefixes, and <c>..</c> traversal segments.
    /// </summary>
    internal static string SanitizeRelativeFile(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        string clean = path.Replace('\\', '/').Trim();
        while (clean.StartsWith("/", StringComparison.Ordinal)) clean = clean.Substring(1);
        if (clean.Length == 0 || clean.IndexOf(':') >= 0) return "";
        string[] parts = clean.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "";
        for (int i = 0; i < parts.Length; i++)
        {
            string seg = parts[i].Trim();
            if (seg.Length == 0 || seg == "." || seg == "..") return "";
            parts[i] = seg;
        }
        return string.Join("/", parts);
    }

    internal static string EncodeToken(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        byte[] bytes = Encoding.UTF8.GetBytes(raw);
        var sb = new StringBuilder(bytes.Length + 8);
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            bool safe = (b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || (b >= '0' && b <= '9')
                || b == '-' || b == '_' || b == '.' || b == '/';
            if (safe) sb.Append((char)b);
            else sb.Append('%').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    internal static string DecodeToken(string encoded)
    {
        if (string.IsNullOrEmpty(encoded)) return "";
        var bytes = new List<byte>(encoded.Length);
        for (int i = 0; i < encoded.Length; i++)
        {
            char c = encoded[i];
            if (c == '%' && i + 2 < encoded.Length
                && TryHex(encoded[i + 1], out int hi) && TryHex(encoded[i + 2], out int lo))
            {
                bytes.Add((byte)((hi << 4) | lo));
                i += 2;
            }
            else if (c < 128)
            {
                bytes.Add((byte)c);
            }
            else
            {
                byte[] utf = Encoding.UTF8.GetBytes(new[] { c });
                bytes.AddRange(utf);
            }
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static bool TryHex(char c, out int value)
    {
        if (c >= '0' && c <= '9') { value = c - '0'; return true; }
        if (c >= 'a' && c <= 'f') { value = 10 + (c - 'a'); return true; }
        if (c >= 'A' && c <= 'F') { value = 10 + (c - 'A'); return true; }
        value = 0;
        return false;
    }

    /// <summary>
    /// Computes normalized source rectangle and destination placement for square card normalization.
    /// </summary>
    internal static void ComputeSquareResample(
        int srcW, int srcH, int cropMode, int maxSide,
        out int outSide, out int cropX, out int cropY, out int cropW, out int cropH,
        out int dstX, out int dstY, out int dstW, out int dstH)
    {
        srcW = Math.Max(1, srcW);
        srcH = Math.Max(1, srcH);
        maxSide = Math.Max(64, maxSide);
        if (cropMode == CropFit)
        {
            int longest = Math.Max(srcW, srcH);
            outSide = Math.Min(longest, maxSide);
            cropX = 0;
            cropY = 0;
            cropW = srcW;
            cropH = srcH;
            double scale = (double)outSide / longest;
            dstW = Math.Max(1, (int)Math.Round(srcW * scale));
            dstH = Math.Max(1, (int)Math.Round(srcH * scale));
            dstX = (outSide - dstW) / 2;
            dstY = (outSide - dstH) / 2;
            return;
        }

        int shortest = Math.Min(srcW, srcH);
        outSide = Math.Min(shortest, maxSide);
        cropW = shortest;
        cropH = shortest;
        cropX = (srcW - shortest) / 2;
        cropY = (srcH - shortest) / 2;
        dstX = 0;
        dstY = 0;
        dstW = outSide;
        dstH = outSide;
    }

    /// <summary>
    /// Matches a local image filename stem against a card's canonical image key, card ID, or localized card name.
    /// </summary>
    internal static bool MatchesAutoBind(string relativeFile, string imageKey, int cardId, string cardName)
    {
        string clean = SanitizeRelativeFile(relativeFile);
        if (clean.Length == 0 || string.IsNullOrEmpty(imageKey)) return false;
        int slash = clean.LastIndexOf('/');
        string name = slash >= 0 ? clean.Substring(slash + 1) : clean;
        int dot = name.LastIndexOf('.');
        string stem = dot > 0 ? name.Substring(0, dot).Trim() : name.Trim();
        if (stem.Length == 0) return false;
        if (string.Equals(CanonicalKey(stem), CanonicalKey(imageKey), StringComparison.OrdinalIgnoreCase)) return true;
        if (cardId > 0 && string.Equals(stem, cardId.ToString(), StringComparison.Ordinal)) return true;
        string bareName = NormalizeCardTitle(cardName);
        if (bareName.Length > 0 && string.Equals(NormalizeCardTitle(stem), bareName, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static string NormalizeCardTitle(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) continue;
            if (c == '（') c = '(';
            else if (c == '）') c = ')';
            sb.Append(c);
        }
        return sb.ToString();
    }
}

internal readonly struct CardArtEntry
{
    internal readonly int Mode;
    internal readonly int Crop;
    internal readonly string File;

    internal CardArtEntry(int mode, int crop, string file)
    {
        Mode = mode;
        Crop = crop;
        File = file ?? "";
    }

    internal bool IsDefault => Mode == CardArtChoicePolicy.Follow;
}

/// <summary>
/// Persisted per-card custom artwork map keyed by canonical card image key (e.g. <c>UT_HandCard_10001</c>).
/// Unknown keys from other game versions are preserved untouched across saves.
/// </summary>
internal sealed class CardArtChoiceList
{
    private static readonly char[] EntrySeparators = { ';', '\r', '\n' };

    private readonly Dictionary<string, CardArtEntry> _entries = new Dictionary<string, CardArtEntry>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _canonicalCase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    internal CardArtChoiceList(string saved = "") => Text = saved;

    internal int Count => _entries.Count;

    /// <summary>
    /// Stable serialized format:
    /// <c>UT_HandCard_10001=V;UT_HandCard_10002=C:0:cat.png</c>
    /// </summary>
    internal string Text
    {
        get
        {
            if (_entries.Count == 0) return "";
            var keys = new List<string>(_entries.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            var parts = new List<string>(keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                CardArtEntry e = _entries[key];
                string displayKey = _canonicalCase.TryGetValue(key, out string c) ? c : key;
                if (e.Mode == CardArtChoicePolicy.Vanilla)
                {
                    parts.Add(CardArtChoicePolicy.EncodeToken(displayKey) + "=V");
                }
                else if (e.Mode == CardArtChoicePolicy.Custom && !string.IsNullOrEmpty(e.File))
                {
                    parts.Add(CardArtChoicePolicy.EncodeToken(displayKey) + "=C:" + e.Crop + ":" + CardArtChoicePolicy.EncodeToken(e.File));
                }
            }
            return string.Join(";", parts.ToArray());
        }
        set
        {
            _entries.Clear();
            _canonicalCase.Clear();
            if (string.IsNullOrEmpty(value)) return;
            string[] items = value.Split(EntrySeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < items.Length; i++)
            {
                string raw = items[i].Trim();
                int eq = raw.IndexOf('=');
                if (eq <= 0 || eq >= raw.Length - 1) continue;
                string key = CardArtChoicePolicy.CanonicalKey(CardArtChoicePolicy.DecodeToken(raw.Substring(0, eq)));
                if (string.IsNullOrEmpty(key)) continue;
                string val = raw.Substring(eq + 1).Trim();
                if (val == "V")
                {
                    _entries[key] = new CardArtEntry(CardArtChoicePolicy.Vanilla, CardArtChoicePolicy.CropFollow, "");
                    _canonicalCase[key] = key;
                }
                else if (val.StartsWith("C:", StringComparison.Ordinal))
                {
                    string rest = val.Substring(2);
                    int colon = rest.IndexOf(':');
                    if (colon <= 0 || colon >= rest.Length - 1) continue;
                    if (!int.TryParse(rest.Substring(0, colon), out int crop) || !CardArtChoicePolicy.KnownCrop(crop))
                        crop = CardArtChoicePolicy.CropFollow;
                    string file = CardArtChoicePolicy.SanitizeRelativeFile(CardArtChoicePolicy.DecodeToken(rest.Substring(colon + 1)));
                    if (string.IsNullOrEmpty(file)) continue;
                    _entries[key] = new CardArtEntry(CardArtChoicePolicy.Custom, crop, file);
                    _canonicalCase[key] = key;
                }
            }
        }
    }

    internal CardArtEntry Of(string imageKey)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        if (string.IsNullOrEmpty(key)) return new CardArtEntry(CardArtChoicePolicy.Follow, CardArtChoicePolicy.CropFollow, "");
        return _entries.TryGetValue(key, out CardArtEntry found)
            ? found
            : new CardArtEntry(CardArtChoicePolicy.Follow, CardArtChoicePolicy.CropFollow, "");
    }

    internal int ModeOf(string imageKey) => Of(imageKey).Mode;

    internal string FileOf(string imageKey) => Of(imageKey).File;

    internal int CropOf(string imageKey) => Of(imageKey).Crop;

    internal void SetFollow(string imageKey)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        if (string.IsNullOrEmpty(key)) return;
        _entries.Remove(key);
        _canonicalCase.Remove(key);
    }

    internal void SetVanilla(string imageKey)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        if (string.IsNullOrEmpty(key)) return;
        _entries[key] = new CardArtEntry(CardArtChoicePolicy.Vanilla, CardArtChoicePolicy.CropFollow, "");
        _canonicalCase[key] = key;
    }

    internal void SetCustom(string imageKey, string relativeFile, int crop = CardArtChoicePolicy.CropFollow)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        string file = CardArtChoicePolicy.SanitizeRelativeFile(relativeFile);
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(file)) return;
        if (!CardArtChoicePolicy.KnownCrop(crop)) crop = CardArtChoicePolicy.CropFollow;
        _entries[key] = new CardArtEntry(CardArtChoicePolicy.Custom, crop, file);
        _canonicalCase[key] = key;
    }

    internal void SetCrop(string imageKey, int crop)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        if (string.IsNullOrEmpty(key) || !CardArtChoicePolicy.KnownCrop(crop)) return;
        if (_entries.TryGetValue(key, out CardArtEntry cur) && cur.Mode == CardArtChoicePolicy.Custom)
        {
            _entries[key] = new CardArtEntry(CardArtChoicePolicy.Custom, crop, cur.File);
        }
    }

    internal void ClearAll()
    {
        _entries.Clear();
        _canonicalCase.Clear();
    }

    internal Action Keep(string imageKey)
    {
        string key = CardArtChoicePolicy.CanonicalKey(imageKey);
        CardArtEntry prev = Of(key);
        return () =>
        {
            if (prev.Mode == CardArtChoicePolicy.Follow) SetFollow(key);
            else if (prev.Mode == CardArtChoicePolicy.Vanilla) SetVanilla(key);
            else SetCustom(key, prev.File, prev.Crop);
        };
    }

    internal string[] Keys()
    {
        var keys = new List<string>(_entries.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        return keys.ToArray();
    }
}
