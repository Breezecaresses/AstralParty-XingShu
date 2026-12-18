using System;

namespace XingShuRuntime.MatchPort
{
    /// <summary>
    /// Pure, engine-independent layout, bounds clamping, and auto-hide timing math
    /// for draggable Chip &amp; Shop selection showcase overlays.
    /// </summary>
    internal static class SelectionShowcaseLayoutPolicy
    {
        internal const int AutoHideSecondsMin = 1;
        internal const int AutoHideSecondsMax = 60;
        internal const int AutoHideSecondsDefault = 10;

        internal const float ScaleMin = 0.50f;
        internal const float ScaleMax = 1.35f;
        internal const float ScaleDefault = 0.92f;

        internal static int ClampAutoHideSeconds(int seconds)
        {
            if (seconds < AutoHideSecondsMin) return AutoHideSecondsMin;
            if (seconds > AutoHideSecondsMax) return AutoHideSecondsMax;
            return seconds;
        }

        internal static float ClampScale(float scale)
        {
            if (float.IsNaN(scale) || float.IsInfinity(scale)) return ScaleDefault;
            if (scale < ScaleMin) return ScaleMin;
            if (scale > ScaleMax) return ScaleMax;
            return scale;
        }

        internal static float ClampRatio(float ratio, float fallback)
        {
            if (float.IsNaN(ratio) || float.IsInfinity(ratio)) return fallback;
            if (ratio < 0.0f) return 0.0f;
            if (ratio > 1.0f) return 1.0f;
            return ratio;
        }

        internal static void ClampDragPosition(
            float rootW,
            float rootH,
            float groupW,
            float groupH,
            float margin,
            ref float x,
            ref float y)
        {
            float safeMargin = Math.Max(0f, margin);
            float minX = safeMargin;
            float maxX = Math.Max(minX, rootW - safeMargin - Math.Max(0f, groupW));
            float minY = safeMargin;
            float maxY = Math.Max(minY, rootH - safeMargin - Math.Max(0f, groupH));

            if (float.IsNaN(x) || float.IsInfinity(x)) x = minX;
            if (float.IsNaN(y) || float.IsInfinity(y)) y = minY;
            if (x < minX) x = minX;
            else if (x > maxX) x = maxX;
            if (y < minY) y = minY;
            else if (y > maxY) y = maxY;
        }

        internal static void ComputeGroupOrigin(
            float rootW,
            float rootH,
            float groupW,
            float groupH,
            float defaultX,
            float defaultY,
            bool hasCustomPosition,
            float posRatioX,
            float posRatioY,
            float margin,
            out float x,
            out float y)
        {
            if (hasCustomPosition)
            {
                float rx = ClampRatio(posRatioX, 0.50f);
                float ry = ClampRatio(posRatioY, 0.48f);
                x = rx * rootW - groupW * 0.5f;
                y = ry * rootH - groupH * 0.5f;
            }
            else
            {
                x = defaultX;
                y = defaultY;
            }

            ClampDragPosition(rootW, rootH, groupW, groupH, margin, ref x, ref y);
        }

        internal static void ComputeNormalizedCenter(
            float rootW,
            float rootH,
            float groupX,
            float groupY,
            float groupW,
            float groupH,
            float margin,
            out float ratioX,
            out float ratioY)
        {
            float cx = groupX;
            float cy = groupY;
            ClampDragPosition(rootW, rootH, groupW, groupH, margin, ref cx, ref cy);

            float safeW = Math.Max(1f, rootW);
            float safeH = Math.Max(1f, rootH);
            ratioX = ClampRatio((cx + groupW * 0.5f) / safeW, 0.50f);
            ratioY = ClampRatio((cy + groupH * 0.5f) / safeH, 0.48f);
        }

        internal static int ComputeRemainingCountdownSeconds(double autoHideSeconds, double elapsedSinceFinalize)
        {
            double remain = autoHideSeconds - elapsedSinceFinalize;
            int ceil = (int)Math.Ceiling(remain);
            return ceil < 1 ? 1 : ceil;
        }
    }
}
