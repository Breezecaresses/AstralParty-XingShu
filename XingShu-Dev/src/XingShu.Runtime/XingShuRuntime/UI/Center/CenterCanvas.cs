using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// Shows a tree of nodes with the objects of Unity. Every drawing is a new tree; objects are kept as long as a node of
/// the same kind and name is in the same place, so that a slider can go on being dragged and a text being typed.
/// </summary>
internal sealed class CenterCanvas
{
    // Wrapped words have an object for every line, unlike the others.
    private const int Wrapped = 100;
    private const int MostSpare = 40;

    private sealed class Part
    {
        internal int Kind;
        internal string Key;
        internal CenterNode Node;
        internal bool Shown = true;
        internal GameObject Object;
        internal RectTransform Rect, Room;
        internal float X = float.NaN, Y, W, H, Scale = 1f;
        // The plate and the light under the mouse are the first children.
        internal int First;
        internal CenterPlate Plate, LightPlate;
        internal Image Back, Light;
        internal Button Button;
        internal bool Quiet;
        internal CanvasGroup Fade;
        internal RectMask2D Cut;
        internal Image Wall;
        internal Text Text;
        internal List<Text> Lines;
        internal Outline Outline;
        internal string Said, Glyph;
        internal float SaidWidth, SaidSize;
        internal int SaidIn;
        internal RawImage Picture;
        internal CenterMeshView Mesh;
        internal CenterHeadView Head;
        internal CenterBallView Ball;
        internal CenterShowView Show;
        internal CenterMedalView Medal;
        internal CenterMergeView Merge;
        internal CenterArtView Art;
        internal ScrollRect Scroll;
        internal Scrollbar Bar;
        internal string Context;
        internal float Top;
        internal InputField Input;
        internal Text Hint;
        internal XingShuUITextEntryBridge Entry;
        internal string Given;
        internal Slider Slider;
        internal Image Filled;
        internal readonly List<Part> Parts = new List<Part>();
    }

    private readonly Part _root;
    private readonly List<Part> _live = new List<Part>();
    // Set while a drawing is applied: what the controls report then did not come from the user.
    private bool _applying;
    private float _headsIn;

    internal CenterCanvas(RectTransform room)
    {
        _root = Make(new CenterNode(CenterShape.Group, 0f, 0f, 0f, 0f, "root"), room);
    }

    internal bool Typing
    {
        get
        {
            foreach (Part part in _live)
                if (part.Input != null && part.Shown && part.Input.isFocused) return true;
            return false;
        }
    }

    internal void SetActive(bool active)
    {
        if (_root.Object != null && _root.Object.activeSelf != active) _root.Object.SetActive(active);
    }

    internal void Show(CenterNode tree)
    {
        _applying = true;
        try
        {
            Apply(_root, tree);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>What has to be watched between two drawings.</summary>
    internal void Tick(float seconds)
    {
        bool heads = (_headsIn -= seconds) <= 0f;
        // Not all of them are read at once, so ask often.
        if (heads) _headsIn = .05f;
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            Part part = _live[i];
            if (part.Object == null)
            {
                _live.RemoveAt(i);
                continue;
            }
            if (!part.Shown || !part.Object.activeInHierarchy) continue;
            if (part.Input != null)
            {
                if (part.Input.isFocused) part.Entry.Acquire();
                else part.Entry.Release();
            }
            else if (part.Scroll != null)
            {
                float top = part.Room.anchoredPosition.y;
                if (Mathf.Abs(top - part.Top) < .5f) continue;
                part.Top = top;
                part.Node?.Scrolled?.Invoke(top);
            }
            else if (heads && part.Head != null)
            {
                part.Head.Retry();
            }
            else if (part.Art != null)
            {
                part.Art.Tick();
            }
            else if (part.Ball != null)
            {
                part.Ball.Tick();
            }
            else if (part.Show != null)
            {
                part.Show.Tick();
            }
            else if (part.Medal != null)
            {
                part.Medal.Tick();
            }
            else if (part.Merge != null)
            {
                part.Merge.Tick();
            }
        }
    }

    // ── The tree ──

    private static int KindOf(CenterNode node)
    {
        if (node.Shape == CenterShape.Text && node.Wrap) return Wrapped;
        if (node.Shape == CenterShape.Plate && (node.Press != null || node.Solid || node.Children.Count > 0)) return (int)CenterShape.Group;
        return (int)node.Shape;
    }

    private void Children(Part part, CenterNode node)
    {
        List<Part> parts = part.Parts;
        int count = node.Children.Count;
        for (int i = 0; i < count; i++)
        {
            CenterNode child = node.Children[i];
            int kind = KindOf(child), at = -1;
            for (int k = i; k < parts.Count; k++)
            {
                if (parts[k].Kind != kind || parts[k].Key != child.Key) continue;
                at = k;
                break;
            }
            Part own;
            if (at < 0)
            {
                own = Make(child, part.Room);
                parts.Insert(i, own);
                own.Rect.SetSiblingIndex(part.First + i);
            }
            else
            {
                own = parts[at];
                if (at != i)
                {
                    parts.RemoveAt(at);
                    parts.Insert(i, own);
                    own.Rect.SetSiblingIndex(part.First + i);
                }
            }
            Apply(own, child);
        }
        for (int i = parts.Count - 1; i >= count; i--)
        {
            Part spare = parts[i];
            if (i >= count + MostSpare)
            {
                UnityEngine.Object.Destroy(spare.Object);
                spare.Shown = false;
                parts.RemoveAt(i);
            }
            else if (spare.Shown)
            {
                spare.Shown = false;
                spare.Node = null;
                spare.Object.SetActive(false);
            }
        }
    }

    private Part Make(CenterNode node, RectTransform into)
    {
        var part = new Part { Kind = KindOf(node), Key = node.Key, Object = XingShuUIFactory.CreateUIObject(node.Key ?? node.Shape.ToString(), into.gameObject) };
        part.Rect = Corner(part.Object);
        part.Room = part.Rect;
        switch (part.Kind)
        {
            case (int)CenterShape.Plate:
                part.Back = AddImage(part.Object);
                break;
            case (int)CenterShape.Text:
                part.Text = AddText(part.Object);
                break;
            case Wrapped:
                part.Lines = new List<Text>();
                break;
            case (int)CenterShape.Glyph:
            case (int)CenterShape.Dots:
                part.Picture = part.Object.AddComponent<RawImage>();
                part.Picture.raycastTarget = false;
                break;
            case (int)CenterShape.Mesh:
                part.Mesh = part.Object.AddComponent<CenterMeshView>();
                part.Mesh.raycastTarget = false;
                break;
            case (int)CenterShape.Head:
                part.Head = part.Object.AddComponent<CenterHeadView>();
                part.Head.raycastTarget = false;
                _live.Add(part);
                break;
            case (int)CenterShape.Ball:
                part.Ball = part.Object.AddComponent<CenterBallView>();
                _live.Add(part);
                break;
            case (int)CenterShape.Show:
                part.Show = part.Object.AddComponent<CenterShowView>();
                _live.Add(part);
                break;
            case (int)CenterShape.Medal:
                part.Medal = part.Object.AddComponent<CenterMedalView>();
                _live.Add(part);
                break;
            case (int)CenterShape.Merge:
                part.Merge = part.Object.AddComponent<CenterMergeView>();
                _live.Add(part);
                break;
            case (int)CenterShape.Art:
                part.Art = part.Object.AddComponent<CenterArtView>();
                part.Room = Corner(part.Art.Begin().gameObject);
                _live.Add(part);
                break;
            case (int)CenterShape.Scroll:
                MakeScroll(part);
                _live.Add(part);
                break;
            case (int)CenterShape.Input:
                MakeInput(part);
                _live.Add(part);
                break;
            case (int)CenterShape.Slider:
                MakeSlider(part);
                break;
        }
        return part;
    }

    private void Apply(Part part, CenterNode node)
    {
        if (!part.Shown)
        {
            part.Shown = true;
            part.Object.SetActive(true);
        }
        // A picture that is drawn once and then only shown.
        bool same = part.Node == node;
        part.Node = node;
        Put(part, node);
        if (same) return;
        switch (part.Kind)
        {
            case (int)CenterShape.Plate:
                Dress(part.Back, ref part.Plate, node.Plate);
                Tint(part.Back, 0xFFFFFF, node.Alpha);
                return;
            case (int)CenterShape.Text:
                Say(part, node);
                return;
            case Wrapped:
                SayLines(part, node);
                return;
            case (int)CenterShape.Glyph:
                if (part.Glyph != node.Text)
                {
                    part.Glyph = node.Text;
                    part.Picture.texture = CenterPaint.Glyph(node.Text);
                }
                Tint(part.Picture, node.Color, node.Alpha);
                return;
            case (int)CenterShape.Dots:
                part.Picture.texture = CenterPaint.Dots();
                part.Picture.uvRect = new Rect(0f, 0f, node.W / CenterRaster.DotTile, node.H / CenterRaster.DotTile);
                Tint(part.Picture, node.Color, node.Alpha);
                return;
            case (int)CenterShape.Mesh:
                part.Mesh.Show(node.Mesh);
                Tint(part.Mesh, 0xFFFFFF, node.Alpha);
                return;
            case (int)CenterShape.Head:
                part.Head.Show((int)node.Value, node.Hidden ? node.Color : -1);
                Tint(part.Head, 0xFFFFFF, node.Alpha);
                return;
            case (int)CenterShape.Ball:
                part.Ball.Show(node);
                return;
            case (int)CenterShape.Show:
                part.Show.Show(node);
                return;
            case (int)CenterShape.Medal:
                part.Medal.Show(node);
                return;
            case (int)CenterShape.Merge:
                part.Merge.Show(node);
                return;
            case (int)CenterShape.Art:
                part.Art.Show(node);
                Children(part, node);
                return;
            case (int)CenterShape.Input:
                Type(part, node);
                return;
            case (int)CenterShape.Slider:
                Slide(part, node);
                return;
            case (int)CenterShape.Scroll:
                Children(part, node);
                Scroll(part, node);
                return;
        }
        Frame(part, node);
        Children(part, node);
    }

    private static void Put(Part part, CenterNode node)
    {
        // The plate reaches out of its box, for the rings and the smooth edge.
        float reach = part.Kind == (int)CenterShape.Plate ? CenterRaster.Reach(node.Plate) : 0f, x = node.X - reach, y = node.Y - reach, w = node.W + reach * 2f, h = node.H + reach * 2f;
        if (part.X != x || part.Y != y)
        {
            part.X = x;
            part.Y = y;
            part.Rect.anchoredPosition = new Vector2(x, -y);
        }
        if (part.W != w || part.H != h)
        {
            part.W = w;
            part.H = h;
            part.Rect.sizeDelta = new Vector2(w, h);
        }
        if (part.Scale == node.Scale) return;
        part.Scale = node.Scale;
        part.Rect.localScale = new Vector3(node.Scale, node.Scale, 1f);
    }

    // What a group has besides the things in it.
    private static void Frame(Part part, CenterNode node)
    {
        if (node.Plate != null || part.Back != null)
        {
            if (part.Back == null)
            {
                part.Back = AddImage(XingShuUIFactory.CreateUIObject("plate", part.Object));
                part.Back.rectTransform.SetSiblingIndex(0);
                part.First++;
            }
            part.Back.enabled = node.Plate != null;
            if (part.Plate != node.Plate && node.Plate != null)
            {
                Dress(part.Back, ref part.Plate, node.Plate);
                Fill(part.Back.rectTransform, CenterRaster.Reach(node.Plate));
            }
        }
        if (node.Press != null || part.Light != null)
        {
            if (part.Light == null) MakeLight(part);
            part.Light.enabled = part.Button.enabled = node.Press != null;
            if (node.Press != null)
            {
                Dress(part.Light, ref part.LightPlate, CenterPaint.Light(node.Plate?.Radius ?? 8f));
                if (part.Quiet != node.Quiet)
                {
                    part.Quiet = node.Quiet;
                    part.Button.colors = CenterPaint.Lights(node.Quiet);
                }
            }
        }
        if (node.Solid && node.Press == null && part.Wall == null)
        {
            part.Wall = part.Object.AddComponent<Image>();
            part.Wall.color = Color.clear;
        }
        if (part.Wall != null) part.Wall.enabled = node.Solid;
        if (node.Alpha < 1f || node.Holds || part.Fade != null)
        {
            if (part.Fade == null) part.Fade = part.Object.AddComponent<CanvasGroup>();
            part.Fade.alpha = node.Alpha;
            part.Fade.ignoreParentGroups = node.Holds;
        }
        if (node.Clip || part.Cut != null)
        {
            if (part.Cut == null) part.Cut = part.Object.AddComponent<RectMask2D>();
            part.Cut.enabled = node.Clip;
        }
    }

    private static void MakeLight(Part part)
    {
        GameObject light = XingShuUIFactory.CreateUIObject("light", part.Object);
        part.Light = AddImage(light);
        part.Light.raycastTarget = true;
        Fill(part.Light.rectTransform, (float)CenterRaster.Rim / CenterRaster.Density);
        part.Light.rectTransform.SetSiblingIndex(part.Back != null ? 1 : 0);
        part.First++;
        part.Button = light.AddComponent<Button>();
        // It begins unseen. Otherwise it would fade there from white.
        part.Light.canvasRenderer.SetColor(new Color(1f, 1f, 1f, 0f));
        part.Button.targetGraphic = part.Light;
        // No button is left selected, or the space bar would press it again in the game.
        part.Button.navigation = new Navigation { mode = Navigation.Mode.None };
        part.Button.colors = CenterPaint.Lights(false);
        part.Button.onClick.AddListener(new UnityAction(() => part.Node?.Press?.Invoke()));
    }

    // ── Words ──

    private static void Say(Part part, CenterNode node)
    {
        if (part.Said != node.Text || part.SaidSize != node.Size || part.SaidIn != CenterType.Revision)
        {
            part.SaidIn = CenterType.Revision;
            part.Said = node.Text;
            part.SaidSize = node.Size;
            Write(part.Text, node.Text ?? "", node);
        }
        part.Text.alignment = Anchor(node.Align);
        Tint(part.Text, node.Color, node.Alpha);
        if (!node.Outlined && part.Outline == null) return;
        if (part.Outline == null) part.Outline = part.Object.AddComponent<Outline>();
        part.Outline.enabled = node.Outlined;
        part.Outline.effectColor = CenterPaint.Of(CenterInk.Ink, node.Alpha);
        float line = Mathf.Max(1.4f, node.Size * .09f);
        part.Outline.effectDistance = new Vector2(line, line);
    }

    private static void SayLines(Part part, CenterNode node)
    {
        float step = CenterType.LineHeight(node.Size, node.Plain);
        if (part.Said != node.Text || part.SaidWidth != node.W || part.SaidSize != node.Size || part.SaidIn != CenterType.Revision)
        {
            part.SaidIn = CenterType.Revision;
            part.Said = node.Text;
            part.SaidWidth = node.W;
            part.SaidSize = node.Size;
            List<string> lines = CenterType.Lines(node.Text, node.Size, node.Plain, node.W);
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == part.Lines.Count) part.Lines.Add(AddText(XingShuUIFactory.CreateUIObject("line", part.Object)));
                if (!part.Lines[i].enabled) part.Lines[i].enabled = true;
                Write(part.Lines[i], lines[i], node);
            }
            for (int i = lines.Count; i < part.Lines.Count; i++)
            {
                part.Lines[i].text = "";
                part.Lines[i].enabled = false;
            }
        }
        int count = 0;
        foreach (Text line in part.Lines)
            if (line.enabled) count++;
        float top = node.Centered ? (node.H - count * step) * .5f : 0f;
        for (int i = 0; i < count; i++)
        {
            RectTransform rect = part.Lines[i].rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top - i * step);
            rect.sizeDelta = new Vector2(node.W, step);
            part.Lines[i].alignment = Anchor(node.Align);
            Tint(part.Lines[i], node.Color, node.Alpha);
        }
    }

    private static void Write(Text text, string words, CenterNode node)
    {
        Font font = CenterType.FontOf(words, node.Plain);
        if (text.font != font) text.font = font;
        int size = CenterType.SizeOf(node.Size);
        if (text.fontSize != size) text.fontSize = size;
        text.text = words;
    }

    private static TextAnchor Anchor(CenterAlign align) =>
        align == CenterAlign.Left ? TextAnchor.MiddleLeft : align == CenterAlign.Right ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;

    // ── A part that scrolls ──

    private static void MakeScroll(Part part)
    {
        // Catches the wheel between the things in it.
        Image back = part.Object.AddComponent<Image>();
        back.color = Color.clear;
        GameObject view = XingShuUIFactory.CreateUIObject("view", part.Object), content = XingShuUIFactory.CreateUIObject("content", view), bar = XingShuUIFactory.CreateUIObject("bar", part.Object), handle = XingShuUIFactory.CreateUIObject("handle", bar);
        view.AddComponent<RectMask2D>();
        Fill((RectTransform)view.transform, 0f);
        part.Room = Corner(content);

        var barRect = (RectTransform)bar.transform;
        barRect.anchorMin = new Vector2(1f, 0f);
        barRect.anchorMax = barRect.pivot = Vector2.one;
        barRect.sizeDelta = new Vector2(XingShuMobileUIHelper.IsMobile ? 20f : 16f, 0f);
        barRect.anchoredPosition = Vector2.zero;
        bar.AddComponent<Image>().color = Color.clear;
        var handleRect = (RectTransform)handle.transform;
        handleRect.sizeDelta = Vector2.zero;
        Image thumb = AddImage(XingShuUIFactory.CreateUIObject("thumb", handle));
        CenterPlate none = null;
        Dress(thumb, ref none, CenterPlate.Thumb);
        RectTransform thumbRect = thumb.rectTransform;
        thumbRect.anchorMin = new Vector2(1f, 0f);
        thumbRect.anchorMax = Vector2.one;
        thumbRect.pivot = new Vector2(1f, .5f);
        thumbRect.anchoredPosition = new Vector2(-3f, 0f);
        thumbRect.sizeDelta = new Vector2(7f, 0f);
        part.Bar = bar.AddComponent<Scrollbar>();
        part.Bar.handleRect = handleRect;
        part.Bar.targetGraphic = thumb;
        part.Bar.direction = Scrollbar.Direction.BottomToTop;
        part.Bar.navigation = new Navigation { mode = Navigation.Mode.None };

        part.Scroll = part.Object.AddComponent<ScrollRect>();
        part.Scroll.viewport = (RectTransform)view.transform;
        part.Scroll.content = part.Room;
        part.Scroll.horizontal = false;
        part.Scroll.movementType = ScrollRect.MovementType.Clamped;
        part.Scroll.scrollSensitivity = 46f;
        part.Scroll.decelerationRate = XingShuMobileUIHelper.IsMobile ? .135f : .08f;
        part.Scroll.verticalScrollbar = part.Bar;
        // It hides the bar itself when everything fits. Told to keep it, it would switch it on again in every frame.
        part.Scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    private static void Scroll(Part part, CenterNode node)
    {
        float high = Mathf.Max(node.Content, node.H), last = high - node.H, top = part.Room.anchoredPosition.y;
        var size = new Vector2(node.W, high);
        if (part.Room.sizeDelta != size) part.Room.sizeDelta = size;
        bool jump = part.Context != node.Context;
        if (jump)
        {
            part.Context = node.Context;
            top = 0f;
        }
        if (node.ScrollTo.HasValue)
        {
            top = node.ScrollTo.Value;
            jump = true;
        }
        if (node.KeepTo > 0f)
        {
            jump = true;
            if (node.KeepTo > top + node.H) top = node.KeepTo - node.H;
            if (node.KeepFrom < top) top = node.KeepFrom;
        }
        float to = Mathf.Clamp(top, 0f, last);
        if (Mathf.Abs(to - part.Room.anchoredPosition.y) > .01f) part.Room.anchoredPosition = new Vector2(0f, to);
        if (jump) part.Scroll.velocity = Vector2.zero;
    }

    // ── A line to type in ──

    private void MakeInput(Part part)
    {
        part.Object.AddComponent<Image>().color = Color.clear;
        Text words = AddText(XingShuUIFactory.CreateUIObject("text", part.Object));
        words.alignment = TextAnchor.MiddleLeft;
        words.color = Color.white;
        words.horizontalOverflow = HorizontalWrapMode.Wrap;
        words.verticalOverflow = VerticalWrapMode.Truncate;
        words.font = CenterType.Plain;
        Fill(words.rectTransform, 0f);
        part.Hint = AddText(XingShuUIFactory.CreateUIObject("hint", part.Object));
        part.Hint.alignment = TextAnchor.MiddleLeft;
        part.Hint.color = CenterPaint.Of(CenterInk.Faint, 1f);
        part.Hint.font = CenterType.Plain;
        Fill(part.Hint.rectTransform, 0f);
        part.Input = part.Object.AddComponent<InputField>();
        part.Input.transition = Selectable.Transition.None;
        part.Input.textComponent = words;
        part.Input.placeholder = part.Hint;
        part.Input.lineType = InputField.LineType.SingleLine;
        part.Input.customCaretColor = true;
        part.Input.caretColor = CenterPaint.Of(CenterInk.Yellow, 1f);
        part.Input.caretWidth = 2;
        part.Input.selectionColor = CenterPaint.Of(CenterInk.Pink, .45f);
        part.Entry = part.Object.AddComponent<XingShuUITextEntryBridge>();
        part.Input.onValueChanged.AddListener(new UnityAction<string>(text =>
        {
            if (_applying) return;
            part.Given = text;
            part.Node?.Typed?.Invoke(text);
        }));
        part.Input.onEndEdit.AddListener(new UnityAction<string>(text =>
        {
            // It ends, too, when something else is clicked.
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) part.Node?.Entered?.Invoke(text);
        }));
    }

    private static void Type(Part part, CenterNode node)
    {
        if (part.Context != node.Context)
        {
            part.Entry.Release();
            part.Context = part.Entry.ContextId = node.Context;
            part.Given = null;
        }
        int size = CenterType.SizeOf(node.Size);
        if (part.Hint.fontSize != size) part.Hint.fontSize = part.Input.textComponent.fontSize = size;
        if (part.Hint.text != node.Hint) part.Hint.text = node.Hint ?? "";
        string text = node.Text ?? "";
        // What is being typed stays, unless it was changed from somewhere else.
        if (part.Given == text && part.Input.isFocused) return;
        part.Given = text;
        if (part.Input.text != text) part.Input.text = text;
    }

    // ── A slider ──

    private void MakeSlider(Part part)
    {
        const float Half = 13f;
        part.Object.AddComponent<Image>().color = Color.clear;
        CenterPlate none = null;
        Image groove = AddImage(XingShuUIFactory.CreateUIObject("groove", part.Object));
        Dress(groove, ref none, CenterPlate.Groove);
        Middle(groove.rectTransform, 12f + 2f * CenterRaster.Reach(CenterPlate.Groove), CenterRaster.Reach(CenterPlate.Groove));

        // The filled part ends under the middle of the handle.
        GameObject room = XingShuUIFactory.CreateUIObject("fill", part.Object), track = XingShuUIFactory.CreateUIObject("track", part.Object);
        var roomRect = (RectTransform)room.transform;
        roomRect.anchorMin = Vector2.zero;
        roomRect.anchorMax = Vector2.one;
        roomRect.offsetMin = Vector2.zero;
        roomRect.offsetMax = new Vector2(-2f * Half, 0f);
        GameObject filled = XingShuUIFactory.CreateUIObject("part", room);
        var filledRect = (RectTransform)filled.transform;
        filledRect.pivot = new Vector2(0f, .5f);
        filledRect.sizeDelta = new Vector2(Half, 0f);
        filledRect.anchoredPosition = Vector2.zero;
        part.Filled = AddImage(XingShuUIFactory.CreateUIObject("plate", filled));
        Dress(part.Filled, ref part.Plate, CenterPlate.Filled);
        Middle(part.Filled.rectTransform, 12f + 2f * CenterRaster.Reach(CenterPlate.Filled), CenterRaster.Reach(CenterPlate.Filled));

        var trackRect = (RectTransform)track.transform;
        trackRect.anchorMin = Vector2.zero;
        trackRect.anchorMax = Vector2.one;
        trackRect.offsetMin = new Vector2(Half, 0f);
        trackRect.offsetMax = new Vector2(-Half, 0f);
        GameObject handle = XingShuUIFactory.CreateUIObject("handle", track);
        var handleRect = (RectTransform)handle.transform;
        handleRect.sizeDelta = new Vector2(2f * Half, 0f);
        Image knob = AddImage(XingShuUIFactory.CreateUIObject("knob", handle));
        none = null;
        Dress(knob, ref none, CenterPlate.Handle);
        Middle(knob.rectTransform, 2f * (Half + CenterRaster.Reach(CenterPlate.Handle)), CenterRaster.Reach(CenterPlate.Handle));

        part.Slider = part.Object.AddComponent<Slider>();
        part.Slider.transition = Selectable.Transition.None;
        part.Slider.navigation = new Navigation { mode = Navigation.Mode.None };
        part.Slider.fillRect = filledRect;
        part.Slider.handleRect = handleRect;
        part.Slider.onValueChanged.AddListener(new UnityAction<float>(value =>
        {
            CenterNode node = part.Node;
            if (_applying || node?.Slide == null) return;
            node.Slide(value);
            float step = node.Step > 0f ? Mathf.Clamp(node.Least + Mathf.Round((value - node.Least) / node.Step) * node.Step, node.Least, node.Most) : value;
            part.Slider.SetValueWithoutNotify(step);
        }));
        if (XingShuMobileUIHelper.IsMobile) XingShuMobileSliderInput.Bind(part.Slider);
    }

    private static void Slide(Part part, CenterNode node)
    {
        if (part.Slider.minValue != node.Least) part.Slider.minValue = node.Least;
        if (part.Slider.maxValue != node.Most) part.Slider.maxValue = node.Most;
        part.Slider.SetValueWithoutNotify(node.Value);
        Dress(part.Filled, ref part.Plate, node.Idle ? CenterPlate.FilledIdle : CenterPlate.Filled);
    }

    // ── Small things ──

    private static RectTransform Corner(GameObject thing)
    {
        var rect = (RectTransform)thing.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    private static void Fill(RectTransform rect, float reach)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-reach, -reach);
        rect.offsetMax = new Vector2(reach, reach);
    }

    // As wide as what it is in, and as high as it has to be, in the middle.
    private static void Middle(RectTransform rect, float high, float reach)
    {
        rect.anchorMin = new Vector2(0f, .5f);
        rect.anchorMax = new Vector2(1f, .5f);
        rect.offsetMin = new Vector2(-reach, -high * .5f);
        rect.offsetMax = new Vector2(reach, high * .5f);
    }

    private static Image AddImage(GameObject thing)
    {
        Image image = thing.AddComponent<Image>();
        image.raycastTarget = false;
        image.type = Image.Type.Sliced;
        return image;
    }

    private static Text AddText(GameObject thing)
    {
        Text text = thing.AddComponent<Text>();
        text.raycastTarget = false;
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    private static void Dress(Image image, ref CenterPlate now, CenterPlate plate)
    {
        if (now == plate) return;
        now = plate;
        image.sprite = CenterPaint.Plate(plate);
        image.fillCenter = plate.Fill != CenterPlate.None;
    }

    private static void Tint(Graphic graphic, int color, float alpha)
    {
        Color tint = CenterPaint.Of(color, alpha);
        if (graphic.color != tint) graphic.color = tint;
    }
}

/// <summary>The shapes of a picture. They are laid out in the units of the window, down from the upper left corner.</summary>
internal sealed class CenterMeshView : MaskableGraphic
{
    private static readonly PanelMesh Shape = new PanelMesh();

    private CenterMesh _mesh;

    internal void Show(CenterMesh mesh)
    {
        if (_mesh == mesh) return;
        _mesh = mesh;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_mesh == null) return;
        float scale = Mathf.Abs(rectTransform.lossyScale.x);
        if (scale < .0001f) return;
        _mesh.Fill(Shape, 1f / scale);
        float alpha = color.a;
        UIVertex point = UIVertex.simpleVert;
        foreach (PanelVertex vertex in Shape.Vertices)
        {
            point.position = new Vector3(vertex.X, -vertex.Y, 0f);
            point.color = CenterPaint.Of(vertex.Color, vertex.Clear ? 0f : alpha);
            vh.AddVert(point);
        }
        List<int> triangles = Shape.Triangles;
        for (int i = 0; i < triangles.Count; i += 3) vh.AddTriangle(triangles[i], triangles[i + 1], triangles[i + 2]);
    }
}

/// <summary>The small figure of a character, from the game itself. It is empty until the game has loaded it.</summary>
internal sealed class CenterHeadView : MaskableGraphic
{
    private const int Cells = 16, FirstMonster = 1000;
    private static readonly Dictionary<int, int[]> Figures = new Dictionary<int, int[]>();

    private int _id;
    private int[] _ink;
    private int _flat = -1;

    /// <summary>flat: all of it in this one colour, or -1.</summary>
    internal void Show(int id, int flat = -1)
    {
        if (_id == id && _flat == flat && _ink != null) return;
        _id = id;
        _flat = flat;
        _ink = Find(id);
        SetVerticesDirty();
    }

    internal void Retry()
    {
        if (_ink != null || _id == 0) return;
        _ink = Find(_id);
        if (_ink != null) SetVerticesDirty();
    }

    private static int[] Find(int id)
    {
        if (Figures.TryGetValue(id, out int[] ink)) return ink;
        if (BallFigures.Find(id) != null) return BallFigures.Get(id)?.Ink;
        try
        {
            string url = CharacterHandle.GetCharacterMap(id, id < FirstMonster ? CharacterType.Hero : CharacterType.Monster);
            ink = string.IsNullOrEmpty(url) ? null : PlayerHeadFigure.Get(url);
        }
        catch (Exception)
        {
            // The tables of the game are not there yet.
            return null;
        }
        if (ink != null && ink.Length >= Cells * Cells) return Figures[id] = ink;
        return null;
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_ink == null) return;
        Rect rect = rectTransform.rect;
        float cell = rect.width / Cells;
        for (int row = 0; row < Cells; row++)
        {
            for (int from = 0, to; from < Cells; from = to)
            {
                int ink = _ink[row * Cells + from];
                for (to = from + 1; to < Cells && _ink[row * Cells + to] == ink; to++) { }
                if (ink < 0) continue;
                if (_flat >= 0) ink = _flat;
                float left = rect.xMin + from * cell, right = rect.xMin + to * cell, top = rect.yMax - row * cell, bottom = top - cell;
                Color32 tint = CenterPaint.Of(ink, color.a);
                int first = vh.currentVertCount;
                vh.AddVert(new Vector3(left, top), tint, Vector2.zero);
                vh.AddVert(new Vector3(right, top), tint, Vector2.zero);
                vh.AddVert(new Vector3(right, bottom), tint, Vector2.zero);
                vh.AddVert(new Vector3(left, bottom), tint, Vector2.zero);
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first, first + 2, first + 3);
            }
        }
    }
}
