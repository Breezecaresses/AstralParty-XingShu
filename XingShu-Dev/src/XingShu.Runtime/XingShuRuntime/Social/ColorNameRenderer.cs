using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Pure UBB composer, raw UBB sanitizer, 1200-char graceful downgrader,
    /// size-tag stripper, and FairyGUI -> Unity UGUI rich-text preview converter.
    /// Zero UnityEngine dependency so standalone C# unit tests run directly.
    /// </summary>
    internal static class ColorNameRenderer
    {
        internal const int GradDirVertical = 0;
        internal const int GradDirHorizontal = 1;
        internal const int GradDirPerChar = 2;

        internal const int PatNone = 0;
        internal const int PatAltColor = 1;
        internal const int PatTriGradient = 2;
        internal const int PatRainbow = 3;
        internal const int PatWaveSize = 4;
        internal const int PatBounce = 5;

        internal const int MinSizePx = 8;
        internal const int MaxSizePx = 200;
        internal const int MaxLocalChars = 1200;

        private static readonly Regex SizeTagRegex = new Regex(
            @"\[/?size(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ImgBlockRegex = new Regex(
            @"\[img(?:=[^\]]*)?\][\s\S]*?\[/img\]|\[/?img(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UrlTagRegex = new Regex(
            @"\[/?url(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AnyUbbTokenRegex = new Regex(
            @"\[(?<close>/)?(?<tag>color|gradient|size|font|align|url|img|b|i|u|s|strike|sup|sub)(?:=(?<val>[^\]]*))?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RawUbbDetectRegex = new Regex(
            @"\[/?(?:color|size|url|img|b|i|u|s|strike|sup|sub)(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static bool ComposeUbb(ColorNameProfile profile, out string ubbFull, out string ubbCompact)
        {
            return ComposeUbb(profile, profile != null ? profile.FallbackPlainNick : string.Empty, out ubbFull, out ubbCompact);
        }

        internal static bool ComposeUbb(ColorNameProfile profile, string fallbackPlainNick, out string ubbFull, out string ubbCompact)
        {
            ubbFull = string.Empty;
            ubbCompact = string.Empty;
            if (profile == null) return false;

            string baseText = NormalizeInputText(profile.CustomText);
            if (string.IsNullOrEmpty(baseText))
            {
                baseText = NormalizeInputText(fallbackPlainNick);
            }
            if (string.IsNullOrEmpty(baseText)) return false;

            // Raw UBB pass-through mode: sanitize unsafe tags ([img]/[url]), clamp [size] to 8..200, and cap at 1200 chars.
            if (ContainsUserRawUbb(baseText))
            {
                string sanitized = SanitizeRawUbb(baseText);
                if (sanitized.Length > MaxLocalChars)
                {
                    sanitized = ColorNamePolicy.TruncatePreservingUbb(sanitized, 64);
                    if (sanitized.Length > MaxLocalChars)
                    {
                        string plain = ColorNamePolicy.StripRichTags(sanitized);
                        sanitized = plain.Length > MaxLocalChars ? plain.Substring(0, MaxLocalChars) : plain;
                    }
                }
                ubbFull = sanitized;
                ubbCompact = StripSizeTags(sanitized);
                return !string.IsNullOrEmpty(ubbFull);
            }

            string solid = ColorNamePalettes.NormalizeHexRgb(profile.SolidColor);
            string gStart = ColorNamePalettes.NormalizeHexRgb(profile.GradStart);
            string gEnd = ColorNamePalettes.NormalizeHexRgb(profile.GradEnd);
            int gradDir = ClampInt(profile.GradDirection, 0, 2);
            int sizePx = profile.FontSize > 0 ? ClampInt(profile.FontSize, MinSizePx, MaxSizePx) : 0;
            int pattern = ClampInt(profile.Pattern, 0, 5);
            string effects = NormalizeEffects(profile.Effects);

            ubbFull = ApplyWithBudget(baseText, solid, gStart, gEnd, effects, sizePx, gradDir, pattern, MaxLocalChars);
            ubbCompact = StripSizeTags(ubbFull);
            return !string.IsNullOrEmpty(ubbFull);
        }

        /// <summary>
        /// Composes an alias string for Dynamic Flow mode (Mode 0) without [color] tags so
        /// FairyGUI TextFormat.gradientColor continues to flow smoothly over the custom text.
        /// </summary>
        internal static bool ComposeFlowAlias(
            ColorNameProfile profile,
            string fallbackPlainNick,
            out string aliasFull,
            out string aliasCompact)
        {
            aliasFull = string.Empty;
            aliasCompact = string.Empty;
            if (profile == null) return false;

            string custom = NormalizeInputText(profile.CustomText);
            if (string.IsNullOrEmpty(custom)) return false;

            string plain = ContainsUserRawUbb(custom)
                ? ColorNamePolicy.StripRichTags(SanitizeRawUbb(custom))
                : StripSegmentMarks(custom);
            if (string.IsNullOrEmpty(plain))
            {
                plain = NormalizeInputText(fallbackPlainNick);
            }
            if (string.IsNullOrEmpty(plain)) return false;
            if (plain.Length > 64) plain = plain.Substring(0, 64);

            // Preserve safe structural effects (strike / sup / sub) without overriding TextFormat.gradientColor.
            string fx = FilterFlowSafeEffects(profile.Effects);
            aliasFull = WrapEffects(plain, fx);
            aliasCompact = StripSizeTags(aliasFull);
            return true;
        }

        internal static bool ContainsUserRawUbb(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return RawUbbDetectRegex.IsMatch(text);
        }

        /// <summary>
        /// Sanitizes user-supplied raw UBB:
        /// - Removes [img]...[/img] and standalone [img] tags completely.
        /// - Strips [url=...] / [/url] tags while retaining visible inner label text.
        /// - Strips disallowed tags ([font], [align], etc.).
        /// - Clamps [size=N] into 8..200 (drops invalid size tags).
        /// - Validates [color=...] hex stops and balances open/close tags cleanly.
        /// </summary>
        internal static string SanitizeRawUbb(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            string s = raw.Replace('\r', ' ').Replace('\n', ' ');
            // 1. Completely remove [img] blocks and standalone [img] tags.
            s = ImgBlockRegex.Replace(s, string.Empty);
            // 2. Strip [url=...] and [/url] wrappers, keeping link text.
            s = UrlTagRegex.Replace(s, string.Empty);

            // 3. Walk remaining UBB tokens, validate/clamp, and auto-balance open stack.
            var sb = new StringBuilder(s.Length + 16);
            var openTags = new List<string>(8);
            int skippedSizeDepth = 0;
            int idx = 0;

            MatchCollection matches = AnyUbbTokenRegex.Matches(s);
            for (int m = 0; m < matches.Count; m++)
            {
                Match match = matches[m];
                if (match.Index > idx)
                {
                    sb.Append(s, idx, match.Index - idx);
                }

                string tag = match.Groups["tag"].Value.ToLowerInvariant();
                bool isClose = match.Groups["close"].Success;
                string val = match.Groups["val"].Success ? match.Groups["val"].Value.Trim() : string.Empty;

                if (tag == "s") tag = "strike";

                if (tag == "b" || tag == "i" || tag == "u" || tag == "strike" || tag == "sup" || tag == "sub")
                {
                    if (!isClose)
                    {
                        sb.Append('[').Append(tag).Append(']');
                        openTags.Add(tag);
                    }
                    else if (RemoveLastTag(openTags, tag))
                    {
                        sb.Append("[/").Append(tag).Append(']');
                    }
                }
                else if (tag == "size")
                {
                    if (!isClose)
                    {
                        if (int.TryParse(val, out int parsed) && parsed > 0)
                        {
                            int clamped = ClampInt(parsed, MinSizePx, MaxSizePx);
                            sb.Append("[size=").Append(clamped).Append(']');
                            openTags.Add("size");
                        }
                        else
                        {
                            skippedSizeDepth++;
                        }
                    }
                    else
                    {
                        if (skippedSizeDepth > 0)
                        {
                            skippedSizeDepth--;
                        }
                        else if (RemoveLastTag(openTags, "size"))
                        {
                            sb.Append("[/size]");
                        }
                    }
                }
                else if (tag == "color")
                {
                    if (!isClose)
                    {
                        string normalizedStops = NormalizeColorTagValue(val);
                        if (!string.IsNullOrEmpty(normalizedStops))
                        {
                            sb.Append("[color=").Append(normalizedStops).Append(']');
                            openTags.Add("color");
                        }
                    }
                    else if (RemoveLastTag(openTags, "color"))
                    {
                        sb.Append("[/color]");
                    }
                }
                // All other tags (font, align, gradient, etc.) are dropped cleanly.

                idx = match.Index + match.Length;
            }

            if (idx < s.Length)
            {
                sb.Append(s, idx, s.Length - idx);
            }

            for (int k = openTags.Count - 1; k >= 0; k--)
            {
                sb.Append("[/").Append(openTags[k]).Append(']');
            }

            return sb.ToString();
        }

        internal static string StripSizeTags(string ubb)
        {
            if (string.IsNullOrEmpty(ubb)) return string.Empty;
            return SizeTagRegex.Replace(ubb, string.Empty);
        }

        internal static bool HasSegments(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            int idx = 0;
            while (idx < raw.Length)
            {
                int open = raw.IndexOf('{', idx);
                if (open < 0) return false;
                int close = raw.IndexOf('}', open + 1);
                if (close <= open) return false;
                if (ParseSegmentMark(raw.Substring(open + 1, close - open - 1), out _, out _))
                {
                    return true;
                }
                idx = open + 1;
            }
            return false;
        }

        internal static string StripSegmentMarks(string raw)
        {
            if (string.IsNullOrEmpty(raw) || !HasSegments(raw)) return raw ?? string.Empty;
            var sb = new StringBuilder(raw.Length);
            int i = 0;
            while (i < raw.Length)
            {
                if (raw[i] == '{')
                {
                    int close = raw.IndexOf('}', i + 1);
                    if (close > i && ParseSegmentMark(raw.Substring(i + 1, close - i - 1), out _, out _))
                    {
                        i = close + 1;
                        continue;
                    }
                }
                sb.Append(raw[i]);
                i++;
            }
            return sb.ToString();
        }

        internal static bool HasEffect(string effectsCsv, string key)
        {
            if (string.IsNullOrEmpty(effectsCsv) || string.IsNullOrEmpty(key)) return false;
            string target = CanonicalEffectKey(key);
            if (string.IsNullOrEmpty(target)) return false;
            string[] parts = effectsCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(CanonicalEffectKey(parts[i]), target, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        internal static string ToggleEffect(string effectsCsv, string key)
        {
            string target = CanonicalEffectKey(key);
            if (string.IsNullOrEmpty(target)) return NormalizeEffects(effectsCsv);
            bool currentlyHas = HasEffect(effectsCsv, target);
            var list = new List<string>(6);
            for (int i = 0; i < ColorNamePalettes.AtomicEffects.Length; i++)
            {
                string k = ColorNamePalettes.AtomicEffects[i].Key;
                bool keep = string.Equals(k, target, StringComparison.Ordinal)
                    ? !currentlyHas
                    : HasEffect(effectsCsv, k);
                if (keep) list.Add(k);
            }
            return string.Join(",", list.ToArray());
        }

        internal static string NormalizeEffects(string effectsCsv)
        {
            if (string.IsNullOrEmpty(effectsCsv)) return string.Empty;
            var list = new List<string>(6);
            for (int i = 0; i < ColorNamePalettes.AtomicEffects.Length; i++)
            {
                string k = ColorNamePalettes.AtomicEffects[i].Key;
                if (HasEffect(effectsCsv, k)) list.Add(k);
            }
            return string.Join(",", list.ToArray());
        }

        /// <summary>
        /// Converts FairyGUI UBB (including #AARRGGBB alpha, multi-stop [color=a,b], [b], [i], [size=N])
        /// into Unity UGUI rich text (moving #AARRGGBB -> #RRGGBBAA and scaling [size] cleanly for preview boxes).
        /// </summary>
        internal static string FormatPreviewForUnityRichText(string ubbFull, int basePreviewFontSize = 24)
        {
            if (string.IsNullOrEmpty(ubbFull)) return string.Empty;
            string cleaned = ubbFull.Replace('\r', ' ').Replace('\n', ' ');

            var sb = new StringBuilder(cleaned.Length + 48);
            var openHtml = new List<string>(8);
            string[] activeGradStops = null;
            int gradCharIdx = 0;
            int gradSpanTotal = 1;
            int idx = 0;

            MatchCollection matches = AnyUbbTokenRegex.Matches(cleaned);
            for (int m = 0; m < matches.Count; m++)
            {
                Match match = matches[m];
                if (match.Index > idx)
                {
                    AppendPreviewSlice(cleaned, idx, match.Index, ref gradCharIdx, gradSpanTotal, activeGradStops, sb);
                }

                string tag = match.Groups["tag"].Value.ToLowerInvariant();
                bool isClose = match.Groups["close"].Success;
                string val = match.Groups["val"].Success ? match.Groups["val"].Value.Trim() : string.Empty;

                if (tag == "b" || tag == "i")
                {
                    if (!isClose)
                    {
                        sb.Append('<').Append(tag).Append('>');
                        openHtml.Add(tag);
                    }
                    else if (RemoveLastTag(openHtml, tag))
                    {
                        sb.Append("</").Append(tag).Append('>');
                    }
                }
                else if (tag == "size")
                {
                    if (!isClose)
                    {
                        int mapped = MapPreviewSize(val, basePreviewFontSize);
                        sb.Append("<size=").Append(mapped).Append('>');
                        openHtml.Add("size");
                    }
                    else if (RemoveLastTag(openHtml, "size"))
                    {
                        sb.Append("</size>");
                    }
                }
                else if (tag == "sup" || tag == "sub")
                {
                    // UGUI Text does not support <sup>/<sub>; approximate with a compact size step.
                    if (!isClose)
                    {
                        int subSize = Math.Max(13, basePreviewFontSize - 6);
                        sb.Append("<size=").Append(subSize).Append('>');
                        openHtml.Add(tag);
                    }
                    else if (RemoveLastTag(openHtml, tag))
                    {
                        sb.Append("</size>");
                    }
                }
                else if (tag == "color")
                {
                    if (!isClose)
                    {
                        string[] unityStops = ParseFairyStopsToUnityHex(val);
                        if (unityStops.Length == 1)
                        {
                            activeGradStops = null;
                            sb.Append("<color=").Append(unityStops[0]).Append('>');
                            openHtml.Add("color");
                        }
                        else if (unityStops.Length >= 2)
                        {
                            activeGradStops = CollapseHorizontalQuadStops(unityStops);
                            gradCharIdx = 0;
                            gradSpanTotal = Math.Max(1, CountSpanGlyphsUntilClose(cleaned, match.Index + match.Length));
                        }
                    }
                    else
                    {
                        activeGradStops = null;
                        if (RemoveLastTag(openHtml, "color"))
                        {
                            sb.Append("</color>");
                        }
                    }
                }
                // [u] / [strike] / [s] are intentionally stripped in UGUI preview (UGUI Text lacks native underline/strike).

                idx = match.Index + match.Length;
            }

            if (idx < cleaned.Length)
            {
                AppendPreviewSlice(cleaned, idx, cleaned.Length, ref gradCharIdx, gradSpanTotal, activeGradStops, sb);
            }

            for (int k = openHtml.Count - 1; k >= 0; k--)
            {
                string t = openHtml[k];
                if (t == "sup" || t == "sub") sb.Append("</size>");
                else sb.Append("</").Append(t).Append('>');
            }

            return sb.ToString();
        }

        /// <summary>
        /// Renders a live animated flow preview for Mode 0 (动态流光) in Unity UGUI rich text.
        /// </summary>
        internal static string FormatFlowPreviewForUnityRichText(
            string displayText,
            int preset,
            double phase01,
            bool bold,
            bool italic)
        {
            string plain = ColorNamePolicy.StripRichTags(displayText ?? string.Empty);
            if (string.IsNullOrEmpty(plain)) return string.Empty;

            List<string> glyphs = SplitGlyphs(plain);
            var sb = new StringBuilder(glyphs.Count * 24 + 16);
            if (bold) sb.Append("<b>");
            if (italic) sb.Append("<i>");

            double denom = glyphs.Count <= 1 ? 1.0d : (glyphs.Count - 1);
            for (int i = 0; i < glyphs.Count; i++)
            {
                double t = phase01 + (i / denom) * 0.42d;
                ColorNamePolicy.EvaluatePresetColorAt(preset, t, out byte r, out byte g, out byte b);
                sb.Append("<color=")
                  .Append(ColorNamePalettes.FormatHexRgb(r, g, b))
                  .Append('>')
                  .Append(glyphs[i])
                  .Append("</color>");
            }

            if (italic) sb.Append("</i>");
            if (bold) sb.Append("</b>");
            return sb.ToString();
        }

        /// <summary>
        /// Converts a single FairyGUI color (#RRGGBB or #AARRGGBB) to Unity UGUI color (#RRGGBB or #RRGGBBAA).
        /// </summary>
        internal static string FairyColorToUnityHex(string fairyHex)
        {
            if (string.IsNullOrEmpty(fairyHex)) return string.Empty;
            string s = fairyHex.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal)) s = "#" + s;
            s = s.ToUpperInvariant();
            if (!ColorNamePalettes.IsValidHexColor(s)) return string.Empty;
            if (s.Length == 7) return s;
            if (s.Length == 9)
            {
                // #AARRGGBB -> #RRGGBBAA
                return "#" + s.Substring(3, 6) + s.Substring(1, 2);
            }
            return string.Empty;
        }

        private static string ApplyWithBudget(
            string raw,
            string solid,
            string gStart,
            string gEnd,
            string fx,
            int sizePx,
            int gradDir,
            int pattern,
            int maxChars)
        {
            string result = ComposeCore(raw, solid, gStart, gEnd, fx, sizePx, gradDir, pattern);
            if (result.Length <= maxChars) return result;

            // Graceful downgrade cascade (mirrors visual priority while preserving core readability).
            // 1. Simplify gradient direction & fancy pattern to compact vertical 2-stop.
            result = ComposeCore(raw, solid, gStart, gEnd, fx, sizePx, GradDirVertical, PatNone);
            if (result.Length <= maxChars) return result;

            // 2. Drop text effects.
            result = ComposeCore(raw, solid, gStart, gEnd, string.Empty, sizePx, GradDirVertical, PatNone);
            if (result.Length <= maxChars) return result;

            // 3. Drop gradient -> fall back to solid or gradient start color.
            string fallbackColor = !string.IsNullOrEmpty(solid) ? solid : gStart;
            result = ComposeCore(raw, fallbackColor, string.Empty, string.Empty, string.Empty, sizePx, GradDirVertical, PatNone);
            if (result.Length <= maxChars) return result;

            // 4. Strip {size:alpha} segment marks.
            string stripped = StripSegmentMarks(raw);
            result = ComposeCore(stripped, fallbackColor, string.Empty, string.Empty, string.Empty, sizePx, GradDirVertical, PatNone);
            if (result.Length <= maxChars) return result;

            // 5. Drop size tag.
            result = ComposeCore(stripped, fallbackColor, string.Empty, string.Empty, string.Empty, 0, GradDirVertical, PatNone);
            if (result.Length <= maxChars) return result;

            // 6. Plain text capped at maxChars.
            return stripped.Length <= maxChars ? stripped : stripped.Substring(0, maxChars);
        }

        private static string ComposeCore(
            string raw,
            string solid,
            string gStart,
            string gEnd,
            string fx,
            int sizePx,
            int gradDir,
            int pattern)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            if (HasSegments(raw))
            {
                string segBody = ComposeSegmented(raw, solid, gStart, gEnd, sizePx, gradDir, pattern);
                return WrapEffects(segBody, fx);
            }

            string patterned = ComposePatterned(raw, solid, gStart, gEnd, sizePx, pattern);
            bool sizeAlreadyApplied = false;
            string body;
            if (patterned != null)
            {
                body = patterned;
                sizeAlreadyApplied = pattern == PatWaveSize;
            }
            else if (!string.IsNullOrEmpty(gStart) && !string.IsNullOrEmpty(gEnd))
            {
                body = WrapGradient(raw, gStart, gEnd, gradDir);
            }
            else if (!string.IsNullOrEmpty(solid))
            {
                body = "[color=" + solid + "]" + raw + "[/color]";
            }
            else
            {
                body = raw;
            }

            body = WrapEffects(body, fx);
            return sizeAlreadyApplied ? body : WrapSize(body, sizePx, !string.IsNullOrEmpty(solid) ? solid : gStart);
        }

        private static string ComposeSegmented(
            string raw,
            string solid,
            string gStart,
            string gEnd,
            int defaultSizePx,
            int gradDir,
            int pattern)
        {
            var texts = new List<string>(4);
            var sizes = new List<int>(4);
            var alphas = new List<int>(4);
            SplitSegments(raw, texts, sizes, alphas);
            if (texts.Count == 0) return string.Empty;

            var sb = new StringBuilder(raw.Length * 3);
            for (int i = 0; i < texts.Count; i++)
            {
                int segSize = sizes[i] > 0 ? sizes[i] : defaultSizePx;
                int segAlpha = alphas[i];
                string piece = ComposeSegmentColor(texts[i], solid, gStart, gEnd, gradDir, pattern, segSize);
                if (segAlpha >= 0 && segAlpha < 100)
                {
                    piece = ApplyFairyAlpha(piece, segAlpha);
                }
                sb.Append(pattern == PatWaveSize
                    ? piece
                    : WrapSize(piece, segSize, !string.IsNullOrEmpty(solid) ? solid : gStart));
            }
            return sb.ToString();
        }

        private static string ComposeSegmentColor(
            string text,
            string solid,
            string gStart,
            string gEnd,
            int gradDir,
            int pattern,
            int segSize)
        {
            string patterned = ComposePatterned(text, solid, gStart, gEnd, segSize, pattern);
            if (patterned != null) return patterned;
            if (!string.IsNullOrEmpty(gStart) && !string.IsNullOrEmpty(gEnd))
            {
                return WrapGradient(text, gStart, gEnd, gradDir);
            }
            if (!string.IsNullOrEmpty(solid))
            {
                return "[color=" + solid + "]" + text + "[/color]";
            }
            return text;
        }

        private static void SplitSegments(string raw, List<string> texts, List<int> sizes, List<int> alphas)
        {
            var current = new StringBuilder();
            int curSize = 0;
            int curAlpha = -1;
            int i = 0;
            while (i < raw.Length)
            {
                if (raw[i] == '{')
                {
                    int close = raw.IndexOf('}', i + 1);
                    if (close > i && ParseSegmentMark(raw.Substring(i + 1, close - i - 1), out int parsedSize, out int parsedAlpha))
                    {
                        if (current.Length > 0)
                        {
                            bool hadPrefix = curSize > 0 || curAlpha >= 0;
                            texts.Add(current.ToString());
                            sizes.Add(hadPrefix ? curSize : parsedSize);
                            alphas.Add(hadPrefix ? curAlpha : parsedAlpha);
                            current.Length = 0;
                            if (hadPrefix)
                            {
                                curSize = parsedSize;
                                curAlpha = parsedAlpha;
                            }
                            else
                            {
                                curSize = 0;
                                curAlpha = -1;
                            }
                        }
                        else
                        {
                            curSize = parsedSize;
                            curAlpha = parsedAlpha;
                        }
                        i = close + 1;
                        continue;
                    }
                }
                current.Append(raw[i]);
                i++;
            }

            if (current.Length > 0)
            {
                texts.Add(current.ToString());
                sizes.Add(curSize);
                alphas.Add(curAlpha);
            }
        }

        private static bool ParseSegmentMark(string inner, out int size, out int alpha)
        {
            size = 0;
            alpha = -1;
            if (string.IsNullOrEmpty(inner)) return false;

            string sizePart = inner;
            string alphaPart = null;
            int colon = inner.IndexOf(':');
            if (colon >= 0)
            {
                sizePart = inner.Substring(0, colon).Trim();
                alphaPart = inner.Substring(colon + 1).Trim();
            }
            else
            {
                sizePart = inner.Trim();
            }

            bool ok = false;
            if (sizePart.Length > 0)
            {
                if (!int.TryParse(sizePart, out int sVal)) return false;
                size = ClampInt(sVal, MinSizePx, MaxSizePx);
                ok = true;
            }
            if (!string.IsNullOrEmpty(alphaPart))
            {
                if (!int.TryParse(alphaPart, out int aVal)) return false;
                alpha = ClampInt(aVal, 0, 100);
                ok = true;
            }
            return ok;
        }

        private static string ApplyFairyAlpha(string body, int alphaPct)
        {
            if (string.IsNullOrEmpty(body) || alphaPct < 0 || alphaPct >= 100) return body;
            int alphaByte = ClampInt((int)Math.Round(alphaPct * 255.0d / 100.0d, MidpointRounding.AwayFromZero), 0, 255);
            string aa = alphaByte.ToString("X2");

            if (body.IndexOf("[color=", StringComparison.OrdinalIgnoreCase) < 0)
            {
                // No color tag yet -> wrap with alpha-tinted white so {:alpha} works even without selecting a color.
                return "[color=#" + aa + "FFFFFF]" + body + "[/color]";
            }

            var sb = new StringBuilder(body.Length + 16);
            int pos = 0;
            while (pos < body.Length)
            {
                int start = body.IndexOf("[color=", pos, StringComparison.OrdinalIgnoreCase);
                if (start < 0)
                {
                    sb.Append(body, pos, body.Length - pos);
                    break;
                }
                sb.Append(body, pos, start - pos);
                int end = body.IndexOf(']', start + 7);
                if (end < 0)
                {
                    sb.Append(body, start, body.Length - start);
                    break;
                }

                string[] stops = body.Substring(start + 7, end - start - 7).Split(',');
                sb.Append("[color=");
                for (int i = 0; i < stops.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(TintFairyHexAlpha(stops[i].Trim(), aa));
                }
                sb.Append(']');
                pos = end + 1;
            }
            return sb.ToString();
        }

        private static string TintFairyHexAlpha(string hex, string aa)
        {
            if (string.IsNullOrEmpty(hex) || hex[0] != '#') return hex;
            string upper = hex.ToUpperInvariant();
            if (upper.Length == 7) return "#" + aa + upper.Substring(1);
            if (upper.Length == 9) return "#" + aa + upper.Substring(3);
            return upper;
        }

        private static string ComposePatterned(
            string raw,
            string solidHex,
            string startHex,
            string endHex,
            int sizePx,
            int pattern)
        {
            if (pattern == PatNone || string.IsNullOrEmpty(raw)) return null;

            List<string> glyphs = SplitGlyphs(raw);
            if (glyphs.Count == 0) return null;

            bool hasGrad = !string.IsNullOrEmpty(startHex) && !string.IsNullOrEmpty(endHex);
            bool hasSolid = !string.IsNullOrEmpty(solidHex);

            string effStart = hasGrad ? startHex : (hasSolid ? solidHex : "#FF6FAE");
            string effEnd = hasGrad ? endHex : (hasSolid ? DeriveSecondaryAccent(solidHex) : "#5AA9FF");

            ColorNamePalettes.TryParseHexRgb(effStart, out byte ar, out byte ag, out byte ab);
            ColorNamePalettes.TryParseHexRgb(effEnd, out byte br, out byte bg, out byte bb);
            ColorNamePalettes.ComputeDistinctTriMidpoint(ar, ag, ab, br, bg, bb, out byte mr, out byte mg, out byte mb);

            int bigSize = sizePx > 0 ? sizePx : 72;
            int smallSize = Math.Max(16, (int)Math.Round(bigSize * 0.62d));

            var sb = new StringBuilder(glyphs.Count * 28);
            double denom = glyphs.Count <= 1 ? 1.0d : (glyphs.Count - 1);

            for (int i = 0; i < glyphs.Count; i++)
            {
                string glyph = glyphs[i];
                double t = i / denom;
                string hex;

                switch (pattern)
                {
                    case PatAltColor:
                        hex = (i % 2 == 0) ? effStart : effEnd;
                        break;
                    case PatTriGradient:
                        if (t < 0.5d)
                        {
                            ColorNamePalettes.LerpRgb(ar, ag, ab, mr, mg, mb, t * 2.0d, out byte r, out byte g, out byte b);
                            hex = ColorNamePalettes.FormatHexRgb(r, g, b);
                        }
                        else
                        {
                            ColorNamePalettes.LerpRgb(mr, mg, mb, br, bg, bb, (t - 0.5d) * 2.0d, out byte r, out byte g, out byte b);
                            hex = ColorNamePalettes.FormatHexRgb(r, g, b);
                        }
                        break;
                    case PatRainbow:
                        hex = ColorNamePalettes.RainbowHexes[i % ColorNamePalettes.RainbowHexes.Length];
                        break;
                    default:
                        if (hasGrad)
                        {
                            ColorNamePalettes.LerpRgb(ar, ag, ab, br, bg, bb, t, out byte r, out byte g, out byte b);
                            hex = ColorNamePalettes.FormatHexRgb(r, g, b);
                        }
                        else
                        {
                            hex = hasSolid ? solidHex : "#FFFFFF";
                        }
                        break;
                }

                if (pattern == PatBounce)
                {
                    bool even = (i % 2) == 0;
                    sb.Append(even ? "[sup]" : "[sub]")
                      .Append("[color=").Append(hex).Append(']')
                      .Append(glyph)
                      .Append("[/color]")
                      .Append(even ? "[/sup]" : "[/sub]");
                }
                else if (pattern == PatWaveSize)
                {
                    int charSize = (i % 2 == 0) ? bigSize : smallSize;
                    sb.Append("[color=").Append(hex).Append(']')
                      .Append("[size=").Append(charSize).Append(']')
                      .Append(glyph)
                      .Append("[/size][/color]");
                }
                else
                {
                    sb.Append("[color=").Append(hex).Append(']')
                      .Append(glyph)
                      .Append("[/color]");
                }
            }

            return sb.ToString();
        }

        private static string DeriveSecondaryAccent(string solidHex)
        {
            if (!ColorNamePalettes.TryParseHexRgb(solidHex, out byte r, out byte g, out byte b))
            {
                return "#FF6FAE";
            }
            ColorNamePalettes.RgbToHsv(r, g, b, out double h, out double s, out double v);
            if (s < 0.12d)
            {
                return ColorNamePalettes.GetRelativeLuminance(r, g, b) > 0.6d ? "#FF6FAE" : "#B3E0FF";
            }
            double shiftedH = (h + 0.14d) % 1.0d;
            ColorNamePalettes.HsvToRgb(shiftedH, Math.Max(0.58d, s), Math.Min(1.0d, Math.Max(0.86d, v)), out byte nr, out byte ng, out byte nb);
            return ColorNamePalettes.FormatHexRgb(nr, ng, nb);
        }

        internal static string WrapGradient(string raw, string startHex, string endHex, int gradDir)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            switch (gradDir)
            {
                case GradDirHorizontal:
                    return "[color=" + startHex + "," + startHex + "," + endHex + "," + endHex + "]" + raw + "[/color]";
                case GradDirPerChar:
                    return BuildPerCharGradient(raw, startHex, endHex);
                default:
                    return "[color=" + startHex + "," + endHex + "]" + raw + "[/color]";
            }
        }

        private static string BuildPerCharGradient(string raw, string startHex, string endHex)
        {
            List<string> glyphs = SplitGlyphs(raw);
            if (glyphs.Count == 0) return string.Empty;
            ColorNamePalettes.TryParseHexRgb(startHex, out byte ar, out byte ag, out byte ab);
            ColorNamePalettes.TryParseHexRgb(endHex, out byte br, out byte bg, out byte bb);

            var sb = new StringBuilder(glyphs.Count * 24);
            double denom = glyphs.Count <= 1 ? 1.0d : (glyphs.Count - 1);
            for (int i = 0; i < glyphs.Count; i++)
            {
                ColorNamePalettes.LerpRgb(ar, ag, ab, br, bg, bb, i / denom, out byte r, out byte g, out byte b);
                sb.Append("[color=").Append(ColorNamePalettes.FormatHexRgb(r, g, b)).Append(']')
                  .Append(glyphs[i])
                  .Append("[/color]");
            }
            return sb.ToString();
        }

        private static string WrapSize(string body, int sizePx, string fallbackColor)
        {
            if (string.IsNullOrEmpty(body) || sizePx <= 0) return body;
            string openSize = "[size=" + sizePx + "]";
            int firstColor = body.IndexOf("[color=", StringComparison.OrdinalIgnoreCase);
            if (firstColor >= 0 && body.EndsWith("[/color]", StringComparison.OrdinalIgnoreCase))
            {
                int secondColor = body.IndexOf("[color=", firstColor + 7, StringComparison.OrdinalIgnoreCase);
                int closeBracket = body.IndexOf(']', firstColor);
                if (secondColor < 0 && closeBracket > firstColor)
                {
                    string prefix = body.Substring(0, closeBracket + 1);
                    string inner = body.Substring(closeBracket + 1, body.Length - closeBracket - 1 - 8);
                    return prefix + openSize + inner + "[/size][/color]";
                }
            }
            string col = string.IsNullOrEmpty(fallbackColor) ? "#FFFFFF" : fallbackColor;
            if (body.IndexOf("[color=", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return openSize + body + "[/size]";
            }
            return "[color=" + col + "]" + openSize + body + "[/size][/color]";
        }

        private static string WrapEffects(string body, string effectsCsv)
        {
            if (string.IsNullOrEmpty(body) || string.IsNullOrEmpty(effectsCsv)) return body;
            string result = body;
            for (int i = ColorNamePalettes.AtomicEffects.Length - 1; i >= 0; i--)
            {
                ColorNamePalettes.EffectEntry fx = ColorNamePalettes.AtomicEffects[i];
                if (HasEffect(effectsCsv, fx.Key))
                {
                    result = fx.OpenTag + result + fx.CloseTag;
                }
            }
            return result;
        }

        private static string FilterFlowSafeEffects(string effectsCsv)
        {
            if (string.IsNullOrEmpty(effectsCsv)) return string.Empty;
            var list = new List<string>(3);
            if (HasEffect(effectsCsv, "strike")) list.Add("strike");
            if (HasEffect(effectsCsv, "sup")) list.Add("sup");
            if (HasEffect(effectsCsv, "sub")) list.Add("sub");
            return string.Join(",", list.ToArray());
        }

        private static string CanonicalEffectKey(string rawKey)
        {
            if (string.IsNullOrEmpty(rawKey)) return string.Empty;
            string k = rawKey.Trim().ToLowerInvariant();
            if (k == "s") return "strike";
            for (int i = 0; i < ColorNamePalettes.AtomicEffects.Length; i++)
            {
                if (ColorNamePalettes.AtomicEffects[i].Key == k) return k;
            }
            return string.Empty;
        }

        private static string NormalizeColorTagValue(string rawVal)
        {
            if (string.IsNullOrEmpty(rawVal)) return string.Empty;
            string[] parts = rawVal.Split(',');
            var valid = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length && valid.Count < 4; i++)
            {
                string p = parts[i].Trim();
                if (!p.StartsWith("#", StringComparison.Ordinal)) p = "#" + p;
                p = p.ToUpperInvariant();
                if (ColorNamePalettes.IsValidHexColor(p))
                {
                    valid.Add(p);
                }
            }
            return valid.Count > 0 ? string.Join(",", valid.ToArray()) : string.Empty;
        }

        private static string[] ParseFairyStopsToUnityHex(string rawVal)
        {
            if (string.IsNullOrEmpty(rawVal)) return Array.Empty<string>();
            string[] parts = rawVal.Split(',');
            var stops = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string u = FairyColorToUnityHex(parts[i]);
                if (!string.IsNullOrEmpty(u)) stops.Add(u);
            }
            return stops.ToArray();
        }

        private static string[] CollapseHorizontalQuadStops(string[] stops)
        {
            // FairyGUI horizontal gradient uses [a, a, b, b]; collapse to [a, b] for clean left->right UGUI interpolation.
            if (stops.Length == 4
                && string.Equals(stops[0], stops[1], StringComparison.Ordinal)
                && string.Equals(stops[2], stops[3], StringComparison.Ordinal))
            {
                return new[] { stops[0], stops[2] };
            }
            return stops;
        }

        private static int CountSpanGlyphsUntilClose(string text, int startIndex)
        {
            int count = 0;
            for (int i = startIndex; i < text.Length; i++)
            {
                if (text[i] == '[')
                {
                    Match m = AnyUbbTokenRegex.Match(text, i);
                    if (m.Success && m.Index == i)
                    {
                        string tag = m.Groups["tag"].Value.ToLowerInvariant();
                        if (tag == "color" && m.Groups["close"].Success) break;
                        i = m.Index + m.Length - 1;
                        continue;
                    }
                }
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                }
                count++;
            }
            return count;
        }

        private static void AppendPreviewSlice(
            string text,
            int start,
            int end,
            ref int gradCharIdx,
            int gradSpanTotal,
            string[] gradStops,
            StringBuilder sb)
        {
            for (int i = start; i < end; i++)
            {
                string glyph;
                if (char.IsHighSurrogate(text[i]) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                {
                    glyph = text.Substring(i, 2);
                    i++;
                }
                else
                {
                    glyph = text[i].ToString();
                }

                if (gradStops != null && gradStops.Length >= 2)
                {
                    double t = gradSpanTotal <= 1 ? 0d : (double)gradCharIdx / (gradSpanTotal - 1);
                    string hex = SampleUnityStopsHex(gradStops, t);
                    sb.Append("<color=").Append(hex).Append('>').Append(glyph).Append("</color>");
                    gradCharIdx++;
                }
                else
                {
                    sb.Append(glyph);
                }
            }
        }

        private static string SampleUnityStopsHex(string[] unityStops, double t01)
        {
            if (unityStops.Length == 1) return unityStops[0];
            double clamped = t01 < 0d ? 0d : (t01 > 1d ? 1d : t01);
            double scaled = clamped * (unityStops.Length - 1);
            int idx = Math.Min(unityStops.Length - 2, (int)Math.Floor(scaled));
            double f = scaled - idx;

            ParseUnityRgba(unityStops[idx], out byte r0, out byte g0, out byte b0, out byte a0, out bool hasA0);
            ParseUnityRgba(unityStops[idx + 1], out byte r1, out byte g1, out byte b1, out byte a1, out bool hasA1);

            byte r = (byte)Math.Round(r0 + (r1 - r0) * f);
            byte g = (byte)Math.Round(g0 + (g1 - g0) * f);
            byte b = (byte)Math.Round(b0 + (b1 - b0) * f);
            byte a = (byte)Math.Round(a0 + (a1 - a0) * f);
            if (hasA0 || hasA1 || a < 255)
            {
                return ColorNamePalettes.FormatHexUnityRgba(r, g, b, a);
            }
            return ColorNamePalettes.FormatHexRgb(r, g, b);
        }

        private static void ParseUnityRgba(string unityHex, out byte r, out byte g, out byte b, out byte a, out bool hasAlpha)
        {
            r = g = b = a = 255;
            hasAlpha = false;
            if (string.IsNullOrEmpty(unityHex) || unityHex[0] != '#') return;
            if (unityHex.Length == 7)
            {
                r = Convert.ToByte(unityHex.Substring(1, 2), 16);
                g = Convert.ToByte(unityHex.Substring(3, 2), 16);
                b = Convert.ToByte(unityHex.Substring(5, 2), 16);
            }
            else if (unityHex.Length == 9)
            {
                hasAlpha = true;
                r = Convert.ToByte(unityHex.Substring(1, 2), 16);
                g = Convert.ToByte(unityHex.Substring(3, 2), 16);
                b = Convert.ToByte(unityHex.Substring(5, 2), 16);
                a = Convert.ToByte(unityHex.Substring(7, 2), 16);
            }
        }

        private static int MapPreviewSize(string rawVal, int basePreviewSize)
        {
            if (!int.TryParse(rawVal, out int fairyPx) || fairyPx <= 0)
            {
                return basePreviewSize;
            }
            int clamped = ClampInt(fairyPx, MinSizePx, MaxSizePx);
            // Map FairyGUI 24..180 nicely into readable UGUI preview sizes 14..38 around basePreviewSize (~24).
            double ratio = (clamped - 24.0d) / (180.0d - 24.0d);
            if (ratio < 0d) ratio = 0d;
            if (ratio > 1d) ratio = 1d;
            int minPx = Math.Max(12, basePreviewSize - 10);
            int maxPx = Math.Min(42, basePreviewSize + 14);
            return ClampInt((int)Math.Round(minPx + (maxPx - minPx) * ratio), minPx, maxPx);
        }

        private static List<string> SplitGlyphs(string s)
        {
            var list = new List<string>(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    list.Add(s.Substring(i, 2));
                    i++;
                }
                else
                {
                    list.Add(s[i].ToString());
                }
            }
            return list;
        }

        private static bool RemoveLastTag(List<string> openTags, string tag)
        {
            for (int i = openTags.Count - 1; i >= 0; i--)
            {
                if (openTags[i] == tag)
                {
                    openTags.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        private static string NormalizeInputText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            return raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
