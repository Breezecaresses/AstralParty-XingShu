using System;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Shared PR #13 opaque comic-sticker chrome helpers for FairyGUI in-game overlays.
/// Uses <see cref="PanelCanvas"/> + <see cref="PanelMesh"/> (single draw call, anti-aliased
/// rounded shapes, opaque <see cref="PanelInk"/> surfaces immune to linear-space greying,
/// thick ink outline / white die-cut edge, printed halftone dots, and native game font).
/// </summary>
internal static class ComicChrome
{
    // Opaque comic surfaces aligned with PanelInk & BadgeTape
    internal const int Plate = PanelInk.Plate;       // 0x332E46 main opaque purple-charcoal plate
    internal const int Face = PanelInk.Face;         // 0x2C273C deeper card / tray surface
    internal const int Card = 0x3B3552;              // interactive button / row card surface
    internal const int Header = 0x231F32;            // header strip surface
    internal const int ButtonIdle = 0x4A4460;        // matches BadgeTape.Face / MonsterHudToggle idle
    internal const int Ink = PanelInk.Ink;           // 0x17141F thick comic ink border
    internal const int Contour = PanelInk.Contour;   // 0x2B1F24 die-cut outer contour
    internal const int Edge = PanelInk.Edge;         // 0xFFFFFF white die-cut rim
    internal const int Black = PanelInk.Black;       // 0x0B0A10 crisp text stroke
    internal const int Text = PanelInk.Text;         // 0xFFFFFF primary ink
    internal const int Soft = PanelInk.Soft;         // 0xCBC5DB secondary ink
    internal const int InkText = PanelInk.Ink;       // 0x17141F dark ink on bright yellow/white stickers

    // Semantic comic accents (saturated, opaque, crisp in linear lighting)
    internal const int Lit = PanelInk.Lit;           // 0xFFC83D signature star-gold
    internal const int Up = PanelInk.Up;             // 0x92F78C bright mint green
    internal const int Mint = 0x1FB886;              // go / confirm / safe accent
    internal const int MintDeep = 0x1E4B43;          // opaque deep teal-green surface
    internal const int MintSoft = 0x92F7CE;          // readable mint text
    internal const int Sky = 0x2AA0EC;               // preview / defense / info accent
    internal const int SkyDeep = 0x234264;           // opaque deep sky surface
    internal const int SkySoft = 0x9BD9FF;           // readable sky text
    internal const int Crimson = PanelInk.Attack;    // 0xF0323C danger / monster / exit accent
    internal const int CrimsonDeep = 0x661E2C;       // opaque deep crimson surface
    internal const int CrimsonSoft = 0xFFD4D8;       // readable crimson text
    internal const int Amber = PanelInk.Many;        // 0xF27A1A hazard / warn accent
    internal const int AmberDeep = 0x5E3619;         // opaque deep amber surface
    internal const int AmberSoft = 0xFFE5A6;         // readable warm amber text
    internal const int Pink = 0xE62980;              // XingShu signature pink
    internal const int PinkSoft = 0xFF9AC8;          // readable pink text
    internal const int Violet = 0x7A4FD8;            // selected / color-name accent
    internal const int VioletDeep = 0x42306E;        // opaque deep violet surface
    internal const int VioletSoft = 0xE3CCFF;        // readable violet text
    internal const int Cyan = 0x24B8CE;              // candidate / shop accent
    internal const int CyanDeep = 0x1F4C5D;          // opaque deep cyan surface

    internal static int Rgb(Color c)
    {
        int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
        int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
        int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
        return (r << 16) | (g << 8) | b;
    }

    internal static int Mix(int rgbA, int rgbB, float t)
    {
        t = Mathf.Clamp01(t);
        int r = Mathf.RoundToInt(((rgbA >> 16) & 255) * (1f - t) + ((rgbB >> 16) & 255) * t);
        int g = Mathf.RoundToInt(((rgbA >> 8) & 255) * (1f - t) + ((rgbB >> 8) & 255) * t);
        int b = Mathf.RoundToInt((rgbA & 255) * (1f - t) + (rgbB & 255) * t);
        return (Mathf.Clamp(r, 0, 255) << 16) | (Mathf.Clamp(g, 0, 255) << 8) | Mathf.Clamp(b, 0, 255);
    }

    /// <summary>
    /// Paints an opaque comic plate strictly inside [x, x+w] x [y, y+h] so layout &amp; hitboxes stay exact.
    /// Supports thick dark ink outline OR white die-cut rim, optional inner colored accent ring,
    /// optional opaque header band, optional left vertical accent stripe, and subtle printed halftone dots.
    /// </summary>
    internal static void PaintPlate(
        PanelCanvas canvas,
        float x,
        float y,
        float w,
        float h,
        int faceRgb = Plate,
        float corner = 10f,
        float rim = 2.6f,
        int borderRgb = Ink,
        bool dieCut = false,
        bool halftone = true,
        int accentRgb = -1,
        float accentLeftW = 0f,
        float headerH = 0f,
        int headerRgb = -1,
        int innerRingRgb = -1,
        float innerRingW = 1.6f)
    {
        if (canvas == null || w <= 2f || h <= 2f) return;

        float pixel = PlayerPanelRows.Pixel;
        PanelMesh mesh = canvas.Mesh;
        mesh.Clear(pixel);

        var outer = new PanelBox(x, y, w, h);
        float maxR = Math.Min(w, h) * 0.5f;
        float outerR = Math.Min(corner, maxR);
        PanelBox inner;

        if (dieCut)
        {
            float contourW = Math.Max(1.2f, rim * 0.45f);
            float whiteW = Math.Max(1.8f, rim * 0.85f);
            mesh.RoundRect(outer, outerR, Contour);
            PanelBox whiteBox = outer.Grow(-contourW);
            float whiteR = Math.Max(1f, outerR - contourW);
            if (whiteBox.W > 2f && whiteBox.H > 2f)
            {
                mesh.RoundRect(whiteBox, Math.Min(whiteR, Math.Min(whiteBox.W, whiteBox.H) * 0.5f), Edge);
            }
            inner = whiteBox.Grow(-whiteW);
            float innerR = Math.Max(1f, whiteR - whiteW);
            if (inner.W > 2f && inner.H > 2f)
            {
                mesh.RoundRect(inner, Math.Min(innerR, Math.Min(inner.W, inner.H) * 0.5f), faceRgb);
            }
        }
        else
        {
            mesh.RoundRect(outer, outerR, borderRgb);
            inner = outer.Grow(-rim);
            float innerR = Math.Max(1f, outerR - rim);
            if (innerRingRgb >= 0 && innerRingW > 0.2f && inner.W > innerRingW * 2f + 2f && inner.H > innerRingW * 2f + 2f)
            {
                mesh.RoundRect(inner, Math.Min(innerR, Math.Min(inner.W, inner.H) * 0.5f), innerRingRgb);
                inner = inner.Grow(-innerRingW);
                innerR = Math.Max(1f, innerR - innerRingW);
            }
            if (inner.W > 2f && inner.H > 2f)
            {
                mesh.RoundRect(inner, Math.Min(innerR, Math.Min(inner.W, inner.H) * 0.5f), faceRgb);
            }
        }

        if (inner.W <= 4f || inner.H <= 4f)
        {
            canvas.Paint(outer.Grow(pixel));
            return;
        }

        float effectiveCorner = Math.Min(Math.Max(1f, outerR - rim), Math.Min(inner.W, inner.H) * 0.5f);

        // Optional opaque header bar at top of plate
        if (headerH > 4f && headerRgb >= 0)
        {
            float clampedH = Math.Min(headerH, inner.H);
            if (clampedH >= inner.H - 1f)
            {
                mesh.RoundRect(inner, effectiveCorner, headerRgb);
            }
            else
            {
                float hr = Math.Min(effectiveCorner, clampedH * 0.5f);
                mesh.RoundRect(new PanelBox(inner.X, inner.Y, inner.W, clampedH), hr, headerRgb);
                // Square off the bottom corners of the header strip cleanly
                if (hr > 1f && clampedH > hr)
                {
                    mesh.RoundRect(new PanelBox(inner.X, inner.Y + clampedH - hr, inner.W, hr), 0f, headerRgb);
                }
                // Crisp ink divider line below header
                mesh.RoundRect(new PanelBox(inner.X, inner.Y + clampedH, inner.W, 1.5f), 0f, Ink);
            }
        }

        // Subtle printed halftone dots along lower edge (identical cadence to BadgeDraw.Button)
        if (halftone && inner.W >= 24f && inner.H >= 16f)
        {
            int dotRgb = PanelInk.Shade(faceRgb, faceRgb == Lit || faceRgb == Edge ? 0.85f : 0.76f);
            int lines = inner.H >= 36f ? 3 : 2;
            PaintHalftoneDots(mesh, inner.X + effectiveCorner * 0.55f, inner.Right - effectiveCorner * 0.55f, inner.Bottom, lines, dotRgb);
        }

        // Optional left vertical semantic stripe
        if (accentRgb >= 0 && accentLeftW > 0.5f && inner.H > 12f)
        {
            float padV = Math.Min(8f, inner.H * 0.16f);
            float stripeH = Math.Max(8f, inner.H - padV * 2f);
            float stripeX = inner.X + 4f;
            float stripeY = inner.Y + padV;
            mesh.RoundRect(new PanelBox(stripeX, stripeY, accentLeftW, stripeH), accentLeftW * 0.5f, accentRgb);
        }

        canvas.Paint(outer.Grow(pixel));
    }

    internal static PanelCanvas AddPlate(
        GComponent parent,
        float x,
        float y,
        float w,
        float h,
        int faceRgb = Plate,
        float corner = 10f,
        float rim = 2.6f,
        int borderRgb = Ink,
        bool dieCut = false,
        bool halftone = true,
        int accentRgb = -1,
        float accentLeftW = 0f,
        float headerH = 0f,
        int headerRgb = -1,
        int innerRingRgb = -1,
        float innerRingW = 1.6f)
    {
        var canvas = new PanelCanvas(parent);
        PaintPlate(canvas, x, y, w, h, faceRgb, corner, rim, borderRgb, dieCut, halftone, accentRgb, accentLeftW, headerH, headerRgb, innerRingRgb, innerRingW);
        return canvas;
    }

    internal static void PaintPill(
        PanelCanvas canvas,
        float x,
        float y,
        float w,
        float h,
        int faceRgb = Plate,
        int borderRgb = Ink,
        float rim = 2.4f,
        bool dieCut = false,
        bool halftone = true,
        int innerRingRgb = -1,
        float innerRingW = 1.6f)
    {
        PaintPlate(canvas, x, y, w, h, faceRgb, h * 0.5f, rim, borderRgb, dieCut, halftone,
            accentRgb: -1, accentLeftW: 0f, headerH: 0f, headerRgb: -1, innerRingRgb: innerRingRgb, innerRingW: innerRingW);
    }

    internal static PanelCanvas AddPill(
        GComponent parent,
        float x,
        float y,
        float w,
        float h,
        int faceRgb = Plate,
        int borderRgb = Ink,
        float rim = 2.4f,
        bool dieCut = false,
        bool halftone = true,
        int innerRingRgb = -1,
        float innerRingW = 1.6f)
    {
        var canvas = new PanelCanvas(parent);
        PaintPill(canvas, x, y, w, h, faceRgb, borderRgb, rim, dieCut, halftone, innerRingRgb, innerRingW);
        return canvas;
    }

    /// <summary>
    /// Paints an opaque comic circular badge (outer ink rim + colored ring + solid center disc)
    /// centered at (cx, cy) with outer diameter <paramref name="diameter"/>.
    /// </summary>
    internal static PanelCanvas AddRingCircle(
        GComponent parent,
        float cx,
        float cy,
        float diameter,
        int faceRgb,
        int ringRgb,
        float ringWidth = 2.6f,
        bool outerInk = true)
    {
        var canvas = new PanelCanvas(parent);
        PaintRingCircle(canvas, cx, cy, diameter, faceRgb, ringRgb, ringWidth, outerInk);
        return canvas;
    }

    internal static void PaintRingCircle(
        PanelCanvas canvas,
        float cx,
        float cy,
        float diameter,
        int faceRgb,
        int ringRgb,
        float ringWidth = 2.6f,
        bool outerInk = true)
    {
        if (canvas == null || diameter <= 2f) return;
        float pixel = PlayerPanelRows.Pixel;
        float r = diameter * 0.5f;
        PanelMesh mesh = canvas.Mesh;
        mesh.Clear(pixel);

        float inkW = outerInk ? Math.Min(1.8f, r * 0.22f) : 0f;
        if (inkW > 0.2f)
        {
            mesh.Disc(cx, cy, r, Ink);
        }
        float ringR = Math.Max(1f, r - inkW);
        mesh.Disc(cx, cy, ringR, ringRgb);
        float innerR = Math.Max(1f, ringR - ringWidth);
        if (innerR > 1f)
        {
            mesh.Disc(cx, cy, innerR, faceRgb);
        }

        canvas.Paint(new PanelBox(cx - r, cy - r, diameter, diameter).Grow(pixel));
    }

    /// <summary>
    /// Paints a slanted comic sticker ribbon centered at (cx, cy) matching PR #13 BadgeNote/BadgePaper.
    /// </summary>
    internal static void PaintSlantedSticker(
        PanelCanvas canvas,
        float cx,
        float cy,
        float w,
        float h,
        int faceRgb,
        float slant = 5.5f,
        float rim = 2.6f,
        bool dieCut = false,
        bool halftone = true,
        int innerRingRgb = -1)
    {
        if (canvas == null || w <= 4f || h <= 4f) return;
        float pixel = PlayerPanelRows.Pixel;
        PanelMesh mesh = canvas.Mesh;
        mesh.Clear(pixel);

        float halfW = Math.Max(2f, w * 0.5f - slant * 0.5f - rim);
        float halfH = Math.Max(2f, h * 0.5f - rim);
        float lean = slant * 0.5f;
        float[] corners =
        {
            cx - halfW + lean, cy - halfH,
            cx + halfW + lean, cy - halfH,
            cx + halfW - lean, cy + halfH,
            cx - halfW - lean, cy + halfH,
        };

        if (dieCut)
        {
            mesh.Rounded(corners, rim + 1.2f, Contour);
            mesh.Rounded(corners, rim, Edge);
        }
        else
        {
            mesh.Rounded(corners, rim, Ink);
        }

        if (innerRingRgb >= 0)
        {
            mesh.Rounded(corners, Math.Max(0.8f, rim * 0.45f), innerRingRgb);
        }
        mesh.Rounded(corners, 0f, faceRgb);

        if (halftone && halfW >= 10f && halfH >= 6f)
        {
            int dotRgb = PanelInk.Shade(faceRgb, faceRgb == Lit || faceRgb == Edge ? 0.84f : 0.76f);
            PaintHalftoneDots(mesh, cx - halfW - lean + 4f, cx + halfW - lean - 4f, cy + halfH, halfH >= 14f ? 3 : 2, dotRgb);
        }

        float pad = rim + 2f + pixel;
        canvas.Paint(new PanelBox(cx - halfW - lean - pad, cy - halfH - pad, (halfW + lean + pad) * 2f, (halfH + pad) * 2f));
    }

    internal static void ApplyLabelStyle(
        GTextField field,
        int size,
        int rgb,
        bool bold = true,
        float stroke = 1.5f,
        bool useGameFont = true)
    {
        if (field == null) return;
        TextFormat tf = field.textFormat;
        if (useGameFont) tf.font = PanelLabel.Words;
        tf.size = size;
        tf.bold = bold;
        tf.color = PanelParts.Color(rgb);
        field.textFormat = tf;
        if (stroke > 0f)
        {
            field.stroke = stroke;
            field.strokeColor = PanelParts.Color(Black);
        }
        else
        {
            field.stroke = 0f;
        }
    }

    internal static GTextField CreateComicLabel(
        string text,
        int size,
        int rgb = Text,
        bool bold = true,
        bool ubb = false,
        float stroke = 1.5f)
    {
        var field = new GTextField
        {
            touchable = false,
            UBBEnabled = ubb,
        };
        ApplyLabelStyle(field, size, rgb, bold, stroke, useGameFont: true);
        field.text = text ?? "";
        return field;
    }

    private static void PaintHalftoneDots(PanelMesh mesh, float fromX, float toX, float bottomY, int lines, int dotRgb)
    {
        if (toX <= fromX + 4f) return;
        const float step = 6.4f;
        for (int line = 0; line < lines; line++)
        {
            float radius = 2.0f * (1f - line * 0.22f);
            float y = bottomY - 2.8f - line * step * 0.5f;
            float start = toX - radius - (line % 2) * step * 0.5f;
            float stop = fromX + radius;
            for (float x = start; x > stop; x -= step)
            {
                mesh.Dot(x, y, radius, dotRgb);
            }
        }
    }
}
