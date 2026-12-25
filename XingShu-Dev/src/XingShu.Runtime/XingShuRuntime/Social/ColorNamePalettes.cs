using System;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Curated local nickname color palettes, 2-stop gradients, flow presets,
    /// atomic UBB effects, font sizes, gradient directions, fancy patterns,
    /// and pure RGB/HSV math helpers (zero UnityEngine dependency).
    /// </summary>
    internal static class ColorNamePalettes
    {
        internal readonly struct SolidColorEntry
        {
            internal readonly string Name;
            internal readonly string Hex;

            internal SolidColorEntry(string name, string hex)
            {
                Name = name;
                Hex = hex;
            }
        }

        internal readonly struct GradientEntry
        {
            internal readonly string Name;
            internal readonly string StartHex;
            internal readonly string EndHex;

            internal GradientEntry(string name, string startHex, string endHex)
            {
                Name = name;
                StartHex = startHex;
                EndHex = endHex;
            }
        }

        internal readonly struct EffectEntry
        {
            internal readonly string Key;
            internal readonly string Label;
            internal readonly string OpenTag;
            internal readonly string CloseTag;

            internal EffectEntry(string key, string label, string openTag, string closeTag)
            {
                Key = key;
                Label = label;
                OpenTag = openTag;
                CloseTag = closeTag;
            }
        }

        internal const string ClearEntryLabel = "原色";

        internal static readonly SolidColorEntry ClearColorEntry = new SolidColorEntry(ClearEntryLabel, string.Empty);

        // 55 curated solid colors organized by hue family (neutrals -> pinks/reds -> oranges/golds -> greens -> cyans/blues -> purples -> earth tones).
        internal static readonly SolidColorEntry[] SolidColors =
        {
            new SolidColorEntry("白", "#FFFFFF"),
            new SolidColorEntry("象牙", "#FFF8E7"),
            new SolidColorEntry("银白", "#F2F2F7"),
            new SolidColorEntry("灰", "#C9C9D4"),
            new SolidColorEntry("银", "#8A8AA0"),
            new SolidColorEntry("烟灰", "#6B6B7B"),
            new SolidColorEntry("黑", "#2B2B33"),
            new SolidColorEntry("粉", "#FF6FAE"),
            new SolidColorEntry("桃", "#FFB3C7"),
            new SolidColorEntry("樱花", "#FFC2D1"),
            new SolidColorEntry("藕粉", "#F5C6D6"),
            new SolidColorEntry("玫红", "#FF3B6B"),
            new SolidColorEntry("红", "#FF4D4D"),
            new SolidColorEntry("正红", "#E8102A"),
            new SolidColorEntry("朱红", "#FF6A3C"),
            new SolidColorEntry("珊瑚", "#FF7F6B"),
            new SolidColorEntry("酒红", "#8E1B2E"),
            new SolidColorEntry("品红", "#FF2E93"),
            new SolidColorEntry("荧光粉", "#FF00A8"),
            new SolidColorEntry("橙", "#FF9A3C"),
            new SolidColorEntry("橘", "#FF7A18"),
            new SolidColorEntry("金", "#FFD54A"),
            new SolidColorEntry("黄金", "#FFC107"),
            new SolidColorEntry("香槟", "#F0D9A8"),
            new SolidColorEntry("玫瑰金", "#E8A87C"),
            new SolidColorEntry("柠檬", "#E8F542"),
            new SolidColorEntry("黄", "#FFEB3B"),
            new SolidColorEntry("黄绿", "#C6F24A"),
            new SolidColorEntry("草绿", "#7FE04B"),
            new SolidColorEntry("绿", "#4BE36B"),
            new SolidColorEntry("翡翠", "#2BE0A6"),
            new SolidColorEntry("薄荷", "#A8F0D0"),
            new SolidColorEntry("墨绿", "#1F6B45"),
            new SolidColorEntry("青", "#3CE0D8"),
            new SolidColorEntry("湖蓝", "#40C4E0"),
            new SolidColorEntry("天蓝", "#5AA9FF"),
            new SolidColorEntry("冰蓝", "#B3E0FF"),
            new SolidColorEntry("蓝", "#4C7DFF"),
            new SolidColorEntry("海蓝", "#2E7FD9"),
            new SolidColorEntry("深蓝", "#3A5BD9"),
            new SolidColorEntry("藏青", "#1B2A5B"),
            new SolidColorEntry("靛", "#6A6BFF"),
            new SolidColorEntry("紫", "#B173FF"),
            new SolidColorEntry("紫罗兰", "#9B5CFF"),
            new SolidColorEntry("洋紫", "#E06BFF"),
            new SolidColorEntry("淡紫", "#D9B3FF"),
            new SolidColorEntry("藕荷", "#C9A0DC"),
            new SolidColorEntry("雾紫", "#B6A6D9"),
            new SolidColorEntry("深紫", "#6A1B9A"),
            new SolidColorEntry("橄榄", "#8FBF3F"),
            new SolidColorEntry("芥末", "#C9A227"),
            new SolidColorEntry("砖红", "#D9553F"),
            new SolidColorEntry("咖啡", "#8D6E63"),
            new SolidColorEntry("肤色", "#FFD9B5"),
            new SolidColorEntry("靛青", "#2E9E9E"),
        };

        // 49 curated 2-stop gradients.
        internal static readonly GradientEntry[] Gradients =
        {
            new GradientEntry("粉紫", "#FF6FAE", "#B173FF"),
            new GradientEntry("金橙", "#FFD54A", "#FF6A3C"),
            new GradientEntry("青蓝", "#3CE0D8", "#5AA9FF"),
            new GradientEntry("白粉", "#FFFFFF", "#FF6FAE"),
            new GradientEntry("红金", "#FF3B3B", "#FFD54A"),
            new GradientEntry("绿青", "#4BE36B", "#3CE0D8"),
            new GradientEntry("紫蓝", "#E06BFF", "#4C7DFF"),
            new GradientEntry("彩虹", "#FF4D4D", "#B173FF"),
            new GradientEntry("夕阳", "#FF7A18", "#8E2DE2"),
            new GradientEntry("薄荷", "#7FE04B", "#3CE0D8"),
            new GradientEntry("樱花", "#FFC2D1", "#FFFFFF"),
            new GradientEntry("深海", "#1E3A8A", "#3CE0D8"),
            new GradientEntry("葡萄", "#5B2E9E", "#FF6FAE"),
            new GradientEntry("柑橘", "#E8F542", "#FF7A18"),
            new GradientEntry("玫瑰", "#FF2E93", "#FFD54A"),
            new GradientEntry("霓虹", "#3CE0D8", "#E06BFF"),
            new GradientEntry("血月", "#7A0B0B", "#FF6A3C"),
            new GradientEntry("森林", "#0F5132", "#7FE04B"),
            new GradientEntry("极光", "#3CE0D8", "#9B5CFF"),
            new GradientEntry("糖果", "#FF6FAE", "#5AA9FF"),
            new GradientEntry("星夜", "#1B1B4B", "#B173FF"),
            new GradientEntry("熔岩", "#FF2D2D", "#FFD54A"),
            new GradientEntry("湖水", "#2BE0A6", "#4C7DFF"),
            new GradientEntry("甜橙", "#FF9A3C", "#FF6FAE"),
            new GradientEntry("银蓝", "#E6F0FF", "#4C7DFF"),
            new GradientEntry("烈焰", "#FFEB3B", "#E8102A"),
            new GradientEntry("薄荷巧", "#A8F0D0", "#8D6E63"),
            new GradientEntry("紫金", "#9B5CFF", "#FFD54A"),
            new GradientEntry("蜜桃", "#FFD9B5", "#FF3B6B"),
            new GradientEntry("天空", "#B3E0FF", "#2E7FD9"),
            new GradientEntry("青柠", "#E8F542", "#2BE0A6"),
            new GradientEntry("樱花雨", "#FFC2D1", "#9B5CFF"),
            new GradientEntry("薄荷金", "#3CE0D8", "#FFD54A"),
            new GradientEntry("暗夜", "#2B2B33", "#6A6BFF"),
            new GradientEntry("火焰冰", "#FF7A18", "#40C4E0"),
            new GradientEntry("郁金香", "#FF2E93", "#FFD9B5"),
            new GradientEntry("奶油", "#FFF8E7", "#FFB3C7"),
            new GradientEntry("翠竹", "#4BE36B", "#0F5132"),
            new GradientEntry("晴空", "#FFFFFF", "#3CE0D8"),
            new GradientEntry("葡萄柚", "#FF7F6B", "#B173FF"),
            new GradientEntry("水蜜桃", "#FFB3C7", "#FF9A3C"),
            new GradientEntry("罗曼", "#FF6FAE", "#FFEB3B"),
            new GradientEntry("电光", "#FF00A8", "#3CE0D8"),
            new GradientEntry("熏衣草", "#D9B3FF", "#B3E0FF"),
            new GradientEntry("橙绿", "#FFC107", "#7FE04B"),
            new GradientEntry("宝蓝", "#1B2A5B", "#5AA9FF"),
            new GradientEntry("珊瑚礁", "#FF7F6B", "#FFD54A"),
            new GradientEntry("樱花蓝", "#FFC2D1", "#5AA9FF"),
            new GradientEntry("抹茶", "#C6F24A", "#1F6B45"),
        };

        // 5 XingShu animated flow presets (aligned with ColorNamePolicy.PresetNames).
        internal static readonly string[] FlowPresetNames =
        {
            "星虹流光",
            "星樱绯紫",
            "极光青蓝",
            "鎏金琥珀",
            "冰莓双色",
        };

        // 6 atomic multi-select UBB text effects.
        internal static readonly EffectEntry[] AtomicEffects =
        {
            new EffectEntry("b", "粗体", "[b]", "[/b]"),
            new EffectEntry("i", "斜体", "[i]", "[/i]"),
            new EffectEntry("u", "下划线", "[u]", "[/u]"),
            new EffectEntry("strike", "删除线", "[strike]", "[/strike]"),
            new EffectEntry("sup", "上标", "[sup]", "[/sup]"),
            new EffectEntry("sub", "下标", "[sub]", "[/sub]"),
        };

        // 11 font size presets (0 = default native size).
        internal static readonly int[] FontSizes =
        {
            0, 24, 36, 48, 60, 72, 88, 104, 120, 144, 180,
        };

        // 3 gradient directions.
        internal static readonly string[] GradientDirectionLabels =
        {
            "上下",
            "左右",
            "逐字",
        };

        // 6 fancy text patterns.
        internal static readonly string[] PatternLabels =
        {
            "无",
            "双色交替",
            "三段渐变",
            "彩虹循环",
            "波浪字号",
            "上下跳",
        };

        internal static readonly string[] RainbowHexes =
        {
            "#FF4D4D",
            "#FF9A3C",
            "#FFD54A",
            "#54E36B",
            "#3CE0D8",
            "#5AA9FF",
            "#B173FF",
        };

        internal static string SizeLabel(int px)
        {
            return px > 0 ? px.ToString() : "默认";
        }

        internal static string GradientDirectionHint(int dir)
        {
            switch (dir)
            {
                case 1: return "左右：四角渐变标签，每字左→右过渡";
                case 2: return "逐字：整串从左到右平滑渐变，层次最细腻";
                default: return "上下：单标签上→下过渡，短而稳定";
            }
        }

        internal static string PatternHint(int pattern)
        {
            switch (pattern)
            {
                case 1: return "双色交替：起止双色隔字跳色";
                case 2: return "三段渐变：起点 → 提亮色相中段 → 终点三段过渡";
                case 3: return "彩虹循环：七色逐字轮转";
                case 4: return "波浪字号：大小字号逐字交替如水波";
                case 5: return "上下跳：上标下标逐字错落起伏";
                default: return "标准模式：按所选纯色或渐变与字号呈现";
            }
        }

        internal static string FindSolidName(string hex)
        {
            string norm = NormalizeHexRgb(hex);
            if (string.IsNullOrEmpty(norm)) return ClearEntryLabel;
            for (int i = 0; i < SolidColors.Length; i++)
            {
                if (string.Equals(SolidColors[i].Hex, norm, StringComparison.OrdinalIgnoreCase))
                    return SolidColors[i].Name;
            }
            return norm;
        }

        internal static string FindGradientName(string startHex, string endHex)
        {
            string s = NormalizeHexRgb(startHex);
            string e = NormalizeHexRgb(endHex);
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(e)) return ClearEntryLabel;
            for (int i = 0; i < Gradients.Length; i++)
            {
                if (string.Equals(Gradients[i].StartHex, s, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Gradients[i].EndHex, e, StringComparison.OrdinalIgnoreCase))
                {
                    return Gradients[i].Name;
                }
            }
            return s + "→" + e;
        }

        internal static bool IsValidHexColor(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            int start = s.StartsWith("#", StringComparison.Ordinal) ? 1 : 0;
            int len = s.Length - start;
            if (len != 6 && len != 8) return false;
            for (int i = start; i < s.Length; i++)
            {
                if (!IsHexDigit(s[i])) return false;
            }
            return true;
        }

        internal static string NormalizeHexRgb(string raw)
        {
            if (!TryParseHexRgb(raw, out byte r, out byte g, out byte b)) return string.Empty;
            return FormatHexRgb(r, g, b);
        }

        internal static bool TryParseHexRgb(string raw, out byte r, out byte g, out byte b)
        {
            r = g = b = 255;
            if (!TryParseHexFairyArgb(raw, out _, out r, out g, out b)) return false;
            return true;
        }

        /// <summary>
        /// Parses #RRGGBB or FairyGUI #AARRGGBB into ARGB byte channels.
        /// </summary>
        internal static bool TryParseHexFairyArgb(string raw, out byte a, out byte r, out byte g, out byte b)
        {
            a = 255;
            r = g = b = 255;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            int idx = s.StartsWith("#", StringComparison.Ordinal) ? 1 : 0;
            int len = s.Length - idx;
            if (len != 6 && len != 8) return false;
            for (int i = idx; i < s.Length; i++)
            {
                if (!IsHexDigit(s[i])) return false;
            }
            if (len == 8)
            {
                a = ParseByteHex(s, idx);
                r = ParseByteHex(s, idx + 2);
                g = ParseByteHex(s, idx + 4);
                b = ParseByteHex(s, idx + 6);
            }
            else
            {
                r = ParseByteHex(s, idx);
                g = ParseByteHex(s, idx + 2);
                b = ParseByteHex(s, idx + 4);
            }
            return true;
        }

        internal static string FormatHexRgb(byte r, byte g, byte b)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
        }

        internal static string FormatHexFairyArgb(byte a, byte r, byte g, byte b)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", a, r, g, b);
        }

        internal static string FormatHexUnityRgba(byte r, byte g, byte b, byte a)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, a);
        }

        internal static double GetRelativeLuminance(byte r, byte g, byte b)
        {
            return (0.299d * r + 0.587d * g + 0.114d * b) / 255.0d;
        }

        internal static void LerpRgb(
            byte ar, byte ag, byte ab,
            byte br, byte bg, byte bb,
            double t01,
            out byte r, out byte g, out byte b)
        {
            double t = t01 < 0d ? 0d : (t01 > 1d ? 1d : t01);
            r = (byte)Math.Round(ar + (br - ar) * t);
            g = (byte)Math.Round(ag + (bg - ag) * t);
            b = (byte)Math.Round(ab + (bb - ab) * t);
        }

        /// <summary>
        /// Computes a genuinely distinct brightened &amp; hue-shifted midpoint for 3-stop gradients
        /// so A -> mid -> B visibly pops compared to a plain 2-stop linear blend.
        /// </summary>
        internal static void ComputeDistinctTriMidpoint(
            byte ar, byte ag, byte ab,
            byte br, byte bg, byte bb,
            out byte mr, out byte mg, out byte mb)
        {
            byte linR = (byte)((ar + br) / 2);
            byte linG = (byte)((ag + bg) / 2);
            byte linB = (byte)((ab + bb) / 2);

            RgbToHsv(ar, ag, ab, out double ah, out double asat, out double aval);
            RgbToHsv(br, bg, bb, out double bh, out double bsat, out double bval);

            double midH;
            if (asat < 0.08d && bsat < 0.08d)
            {
                // Both near neutral gray/white: infuse a crisp starlight gold/cyan highlight.
                midH = 0.54d;
            }
            else if (asat < 0.08d)
            {
                midH = bh + 0.11d;
            }
            else if (bsat < 0.08d)
            {
                midH = ah + 0.11d;
            }
            else
            {
                double diff = bh - ah;
                if (diff > 0.5d) diff -= 1.0d;
                else if (diff < -0.5d) diff += 1.0d;
                // Shift toward a brighter adjacent hue so the center glows instead of muddying.
                midH = ah + diff * 0.5d + (diff >= 0d ? 0.10d : -0.10d);
            }
            midH = midH - Math.Floor(midH);

            double avgSat = (asat + bsat) * 0.5d;
            double avgVal = (aval + bval) * 0.5d;
            double midSat = Clamp01(Math.Max(0.62d, avgSat + 0.14d));
            double midVal = Clamp01(Math.Max(0.96d, avgVal + 0.20d));

            // If both endpoints are already near-white pastel, lower value slightly and raise chroma so the midpoint stands out.
            if (avgVal > 0.90d && avgSat < 0.25d)
            {
                midSat = 0.72d;
                midVal = 0.96d;
            }

            HsvToRgb(midH, midSat, midVal, out mr, out mg, out mb);

            // Guarantee measurable separation from linear midpoint in RGB space.
            if (ColorDistanceSq(mr, mg, mb, linR, linG, linB) < 48 * 48)
            {
                double altH = (midH + 0.17d) % 1.0d;
                HsvToRgb(altH, Math.Max(0.76d, midSat), 1.0d, out mr, out mg, out mb);
            }
        }

        internal static int ColorDistanceSq(byte ar, byte ag, byte ab, byte br, byte bg, byte bb)
        {
            int dr = ar - br;
            int dg = ag - bg;
            int db = ab - bb;
            return dr * dr + dg * dg + db * db;
        }

        internal static void RgbToHsv(byte rByte, byte gByte, byte bByte, out double h, out double s, out double v)
        {
            double r = rByte / 255.0d;
            double g = gByte / 255.0d;
            double b = bByte / 255.0d;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            v = max;
            s = max <= 1e-6d ? 0d : delta / max;
            if (delta <= 1e-6d)
            {
                h = 0d;
                return;
            }
            if (Math.Abs(max - r) < 1e-9d) h = ((g - b) / delta) % 6.0d;
            else if (Math.Abs(max - g) < 1e-9d) h = (b - r) / delta + 2.0d;
            else h = (r - g) / delta + 4.0d;

            h /= 6.0d;
            if (h < 0d) h += 1.0d;
        }

        internal static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            double hh = h - Math.Floor(h);
            double sector = hh * 6.0d;
            int i = (int)Math.Floor(sector);
            double f = sector - i;
            double p = v * (1.0d - s);
            double q = v * (1.0d - f * s);
            double t = v * (1.0d - (1.0d - f) * s);
            double rr, gg, bb;
            switch (i % 6)
            {
                case 0: rr = v; gg = t; bb = p; break;
                case 1: rr = q; gg = v; bb = p; break;
                case 2: rr = p; gg = v; bb = t; break;
                case 3: rr = p; gg = q; bb = v; break;
                case 4: rr = t; gg = p; bb = v; break;
                default: rr = v; gg = p; bb = q; break;
            }
            r = (byte)Math.Round(Clamp01(rr) * 255.0d);
            g = (byte)Math.Round(Clamp01(gg) * 255.0d);
            b = (byte)Math.Round(Clamp01(bb) * 255.0d);
        }

        private static double Clamp01(double x)
        {
            if (x < 0d) return 0d;
            if (x > 1d) return 1d;
            return x;
        }

        private static bool IsHexDigit(char c)
        {
            return (c >= '0' && c <= '9')
                || (c >= 'a' && c <= 'f')
                || (c >= 'A' && c <= 'F');
        }

        private static byte ParseByteHex(string s, int offset)
        {
            return (byte)((HexVal(s[offset]) << 4) | HexVal(s[offset + 1]));
        }

        private static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            return c - 'A' + 10;
        }
    }
}
