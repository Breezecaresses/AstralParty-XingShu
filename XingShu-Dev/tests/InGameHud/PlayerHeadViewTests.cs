using System;
using System.Collections.Generic;
using System.Linq;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadView.cs, Utilities/PlayerHeadLayout.cs,
// Utilities/PlayerHeadShape.cs and Engine/MonsterBadgeModel.cs. The parts of
// FairyGUI it needs are stand-ins at the end of this file.
internal static class PlayerHeadViewTests
{
    private static readonly Color Red = new Color(.95f, .28f, .44f, 1f), Blue = new Color(.28f, .68f, .98f, 1f);
    private static readonly GComponent Panel = new GComponent();
    private static readonly PlayerHeadView View = new PlayerHeadView(Panel);
    private static readonly NGraphics Plate = ((GGraph)Panel.Kids[0]).shape.graphics;
    private static readonly GGraph Tip = (GGraph)Panel.Kids[1], Figure = (GGraph)Panel.Kids[2];
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static HeadReading Reading(int parts = 7, HeadTone tone = HeadTone.Cooling, int attack = 2, int defense = 0,
        int hp = 8) => new HeadReading
    {
        HasCooldown = (parts & 1) != 0, HasHealth = (parts & 2) != 0, HasStats = (parts & 4) != 0, HasMove = (parts & 8) != 0,
        Cooldown = tone, Remaining = tone == HeadTone.Muted ? -1 : tone == HeadTone.Ready ? 0 : 1, Rounds = 3,
        Hp = hp, MaxHp = 11, Attack = 1 + attack, AttackChange = attack, Defense = 1 + defense, DefenseChange = defense, Move = 1
    };

    private static List<GTextField> Texts => Panel.Kids.OfType<GTextField>().Where(t => t.visible).ToList();
    private static List<GImage> Icons => Panel.Kids.OfType<GImage>().Where(i => i.visible).ToList();
    private static string Sorted(IEnumerable<string> words) => string.Join(" ", words.OrderBy(w => w, StringComparer.Ordinal));
    private static string Said => Sorted(Texts.Select(t => t.text));
    private static GTextField Text(string text) => Texts.First(t => t.text == text);
    private static bool Has(NGraphics graph, int rgb) => graph.Draw().Colors.Any(c => (c.r << 16 | c.g << 8 | c.b) == rgb);

    public static void Main()
    {
        Check(Panel.fairyBatching && Panel.Kids.Count == 3 && !View.Initialized && !View.HasContent, "empty at first");
        Check(PlayerHeadView.DeviceScale == 1f, "normal size on a computer");
        View.Fit(1.09f, null);
        IconsMayComeLater();
        SizesAndColours();
        AnyCombination();
        StaysCurrent();
        FollowsTheOwner();
        SomebodyOnTop();
        FontAndResolution();
        InTheSameFrame();
        Console.WriteLine("PASS: " + _checks + " player head view checks");
    }

    private static void IconsMayComeLater()
    {
        View.Show(Reading(), Red, null);
        Check(View.Initialized && View.HasContent, "shown");
        Check(Said == Sorted(new[] { "1", "8", "/11", "3", "2", "1", "血", "攻", "防" }), "names until the icons are there: " + Said);
        Check(Texts.All(t => t.textFormat.bold && t.singleLine && !t.touchable), "bold, one line, no obstacle for clicks");
        int drawn = Plate.Dirtied;
        View.Show(Reading(), Red, null);
        Check(Plate.Dirtied == drawn + 1, "tried again with every refresh");
        PlayerHeadIcons.Loaded = true;
        View.Show(Reading(), Red, null);
        Check(Said == Sorted(new[] { "1", "8", "/11", "3", "2", "1" }) &&
            Sorted(Icons.Select(i => i.texture.Name)) == Sorted(new[] { "Health", "Attack", "Defense" }), "icons instead of names");
        drawn = Plate.Dirtied;
        for (int i = 0; i < 5; i++) View.Show(Reading(), Red, null);
        Check(Plate.Dirtied == drawn, "nothing is drawn again without a change");
    }

    private static void SizesAndColours()
    {
        View.Show(Reading(attack: 2, defense: -1), Red, null);
        foreach (var (text, size, rgb) in new[]
        {
            ("8", 25, PlayerHeadInk.Text), ("/11", 18, PlayerHeadInk.Soft), ("3", 22, PlayerHeadInk.Up),
            ("2", 17, PlayerHeadInk.UpSoft), ("0", 22, PlayerHeadInk.Down)
        })
        {
            Color32 ink = Text(text).textFormat.color;
            Check(Text(text).textFormat.size == size && (ink.r << 16 | ink.g << 8 | ink.b) == rgb, "looks of " + text);
        }
        // Without the two units that FairyGUI keeps free on every side of a text.
        Check(Math.Abs(Text("/11").x - Text("8").x - GTextField.Advance("8", 25) - 1.2f) < .01f, "the maximum right behind the health");
        var numbers = new[] { "3", "2", "0" }.Select(t => Text(t).y + 2f + Text(t).textFormat.size).ToArray();
        Check(numbers.Max() - numbers.Min() < .01f, "one baseline for a value and its change");
    }

    private static void Tidy(string name, HeadReading reading)
    {
        // Every part is where the layout wants it.
        var widths = Enumerable.Range(0, PlayerHeadLayout.LabelCount).Select(i => (HeadLabel)i).Select(label => reading.Text(label))
            .Select((text, i) => text.Length == 0 ? 0f : GTextField.Advance(text, PlayerHeadLayout.FontSize((HeadLabel)i, text.Length))).ToArray();
        var layout = new PlayerHeadLayout();
        layout.Measure(reading, widths, 1.09f, false);
        Check(Panel.width == layout.Width && Panel.height == layout.Height, "size of the plate " + name);
        for (int i = 0; i < PlayerHeadLayout.LabelCount; i++)
        {
            string text = reading.Text((HeadLabel)i);
            Check(text.Length == 0 || Texts.Any(t => t.text == text && Math.Abs(t.x + 2f - layout.TextX[i]) < .01f &&
                Math.Abs(t.y + 2f + t.textFormat.size - layout.Baseline[i]) < .01f), $"place of {(HeadLabel)i} {name}");
        }
        foreach (var icon in Icons)
        {
            // The pictures are not square, and stay in proportion.
            var box = layout.Icons[(int)Enum.Parse(typeof(HeadIcon), icon.texture.Name)];
            Check(Math.Abs(icon.width - .9f * box.W) < .01f && Math.Abs(icon.height - .7f * box.H) < .01f, "shape of an icon " + name);
            Check(Math.Abs(icon.x + icon.width * .5f - box.X - box.W * .5f) < .01f &&
                Math.Abs(icon.y + icon.height * .5f - box.Y - box.H * .5f) < .01f, "middle of an icon " + name);
        }
        int lastIcon = Panel.Kids.FindLastIndex(k => k is GImage), firstText = Panel.Kids.FindIndex(k => k is GTextField);
        Check(Panel.Kids.Take(3).All(k => k is GGraph) && lastIcon < firstText, "plate, tip, figure, icons, digits " + name);
        foreach (var text in Texts)
        {
            float baseline = text.y + 2f + text.textFormat.size;
            Check(text.x + 2f >= 0f && text.x + text.width - 2f <= Panel.width + .01f && baseline <= Panel.height &&
                baseline - .76f * text.textFormat.size >= 0f, text.text + " inside " + name);
        }
        foreach (var icon in Icons)
            Check(icon.x >= 0f && icon.y >= 0f && icon.x + icon.width <= Panel.width && icon.y + icon.height <= Panel.height, "icon inside " + name);
        Check(Panel.Kids[0].width == Panel.width && Panel.Kids[0].height == Panel.height, "the graph is as large as the plate " + name);
    }

    private static void AnyCombination()
    {
        foreach (int step in new[] { 1, 7, 11 })
        {
            for (int i = 0; i < 16; i++)
            {
                int parts = i * step % 16;
                View.Show(parts == 0 ? new HeadReading() : Reading(parts), Red, null);
                Check(View.HasContent == (parts != 0), "content of " + parts);
                if (parts == 0) continue;
                Tidy("in " + parts, Reading(parts));
                var expected = new List<string>();
                if ((parts & 1) != 0) expected.Add("1");
                if ((parts & 2) != 0) expected.AddRange(new[] { "8", "/11" });
                if ((parts & 4) != 0) expected.AddRange(new[] { "3", "2", "1" });
                if ((parts & 8) != 0) expected.Add("+1");
                Check(Said == Sorted(expected), "no text left over in " + parts + ": " + Said);
                Check(Icons.Count == (parts >> 1 & 1) + 2 * (parts >> 2 & 1) + (parts >> 3 & 1), "no icon left over in " + parts);
            }
        }
        Check(Panel.Kids.Count <= 3 + 4 + 8 + 4, "parts are used again");
        foreach (var (tone, text) in new[] { (HeadTone.Ready, ""), (HeadTone.Muted, ""), (HeadTone.Used, "1"), (HeadTone.Cooling, "1") })
        {
            View.Show(Reading(1, tone), Red, null);
            Check(Said == text && Plate.Draw().Triangles.Count > 0, "stopwatch at " + tone);
        }
    }

    private static void StaysCurrent()
    {
        View.Show(Reading(hp: 2), Red, null);
        var mesh = Plate.Draw();
        Check(Has(Plate, PlayerHeadInk.PlateLow) && !Has(Plate, PlayerHeadInk.Plate), "another plate for low health");
        // Opaque, apart from the outer end of soft edges.
        Check(mesh.Colors.All(c => c.a == 255 || c.a == 0) && mesh.Colors.Count(c => c.a == 255) > 100, "nothing half transparent");
        Check(mesh.Colors.Any(c => c.a == 0), "soft edges");
        View.Show(Reading(hp: 3), Red, null);
        Check(Has(Plate, PlayerHeadInk.Plate) && !Has(Plate, PlayerHeadInk.PlateLow), "back again");
    }

    private static void FollowsTheOwner()
    {
        const int seat = 0x47ADFA;
        View.Show(Reading(), Blue, null);
        View.PointTo(60, 0);
        Check(!Tip.visible, "no tip above the own head");
        View.PointTo(60, 5);
        Check(!Tip.visible, "nor for a small distance");
        View.PointTo(60, 7);
        Check(Tip.visible && Has(Tip.shape.graphics, seat) && !Has(Plate, seat), "a tip in the colour of the seat");
        View.PointTo(60, 3);
        Check(Tip.visible, "does not flicker on the way back");
        // Walking under the plate moves the tip, but builds nothing.
        int tips = Tip.shape.graphics.Dirtied, plates = Plate.Dirtied;
        float before = Tip.x;
        View.PointTo(80, 30);
        Check(Tip.shape.graphics.Dirtied == tips && Plate.Dirtied == plates, "no new mesh for a step");
        Check(Math.Abs(Tip.x - before - 20f) < .01f && Math.Abs(Tip.x + PlayerHeadShape.TipWidth * .5f - 80f) < .01f, "right under it");
        Check(Tip.width == PlayerHeadShape.TipWidth && Tip.height == PlayerHeadShape.TipHeight &&
            Tip.y < Panel.height && Tip.y > Panel.height - 6f, "at the lower edge of the plate");
        // Beyond the end of the plate it leans, and no further than that.
        View.PointTo(-10, 30);
        Check(Tip.shape.graphics.Dirtied == tips + 1 && Tip.x + PlayerHeadShape.TipWidth * .5f > 20f, "leans towards the owner");
        float left = Tip.shape.graphics.Draw().Points.Min(p => p.x);
        Check(left < PlayerHeadShape.TipWidth * .5f - 15f, "to the left");
        View.PointTo(-90, 30);
        Check(Tip.shape.graphics.Dirtied == tips + 1, "the same tip, however far away");
        // The plate changes while the tip is there.
        View.Show(Reading(6), Blue, null);
        View.PointTo(-90, 30);
        Check(Tip.visible && Tip.shape.graphics.Dirtied == tips + 2, "a new tip for a new plate");
        View.Show(Reading(6), Red, null);
        View.PointTo(-90, 30);
        Check(!Has(Tip.shape.graphics, seat), "and for another seat");
        View.PointTo(60, 1);
        Check(!Tip.visible, "gone when the plate is back");
    }

    private static void SomebodyOnTop()
    {
        const int coat = 0x123456, hat = 0x654321;
        int[] Ink(int rgb) => Enumerable.Range(0, 256).Select(i => i % 16 > 3 && i % 16 < 12 ? rgb : -1).ToArray();
        int[] first = Ink(coat), second = Ink(hat);
        View.Fit(1f, null);
        View.Show(Reading(), Red, null);
        View.Crop(1f);
        float height = Panel.height, width = Panel.width, digits = Text("8").y;
        Check(!Figure.visible && View.Crest == 0f, "nobody at first");
        View.Show(Reading(), Red, first);
        View.Crop(1f);
        Check(Figure.visible && Has(Figure.shape.graphics, coat) && !Has(Plate, coat), "there with the next refresh");
        Check(Panel.width == width && View.Crest > 20f && Math.Abs(Panel.height - height - View.Crest) < .01f &&
            Math.Abs(Text("8").y - digits - View.Crest) < .01f, "above the plate, which stays as it was");
        // The graph has to cover all of it: overlapping plates are found by size.
        var points = Figure.shape.graphics.Draw().Points;
        Check(points.All(p => p.x >= 0f && p.y >= 0f && p.x <= Figure.width && p.y <= Figure.height), "inside its graph");
        Check(Figure.x >= 0f && Figure.y >= 0f && Figure.x + Figure.width <= Panel.width, "and on the panel");
        Check(Figure.x == Math.Round(Figure.x) && Figure.y == Math.Round(Figure.y), "on whole pixels");
        // Values change all the time. The figure moves along, but is not drawn again.
        int drawn = Figure.shape.graphics.Dirtied;
        float right = Panel.width - Figure.x;
        View.Show(Reading(attack: 0, defense: 0), Red, first);
        Check(Panel.width < width - 20f && Math.Abs(Panel.width - Figure.x - right) < .01f, "stays at the right end");
        View.Show(Reading(15), Red, first);
        Check(Figure.shape.graphics.Dirtied == drawn, "the same mesh all the time");
        // As good as gone at the edge of the screen, without flickering there.
        foreach (var (share, shown) in new[] { (1f, true), (.5f, true), (.4f, false), (.55f, false), (.65f, true), (0f, false), (-3f, false), (1f, true) })
        {
            View.Crop(share);
            Check(Figure.visible == shown, $"{share:0.00} of it on the screen");
            View.Show(Reading(share > .5f ? 7 : 15), Red, first);
            Check(Figure.visible == shown, "a refresh changes nothing about it");
        }
        View.Show(Reading(), Red, second);
        Check(Figure.shape.graphics.Dirtied == drawn + 1 && Has(Figure.shape.graphics, hat) && !Has(Figure.shape.graphics, coat), "somebody else");
        View.Fit(.5f, null);
        Check(Figure.shape.graphics.Dirtied == drawn + 2, "sharp in another resolution");
        View.Fit(1f, null);
        // Off again, and nobody on a stopwatch alone.
        View.Show(Reading(), Red, null);
        View.Crop(1f);
        Check(!Figure.visible && View.Crest == 0f && Math.Abs(Panel.height - height) < .01f, "gone when switched off");
        View.Show(Reading(1), Red, second);
        View.Crop(1f);
        Check(!Figure.visible && View.Crest == 0f, "no room on a stopwatch");
        View.Show(Reading(), Red, second);
        View.Crop(1f);
        Check(Figure.visible && Has(Figure.shape.graphics, hat), "back on the plate");
        View.Show(Reading(), Red, null);
        View.Fit(1.09f, null);
    }

    private static void FontAndResolution()
    {
        View.Show(Reading(), Red, null);
        Check(Texts.All(t => t.textFormat.font == UIConfig.defaultFont), "the default font for a start");
        View.Fit(1.09f, "digits");
        Check(Texts.All(t => t.textFormat.font == "digits"), "the number font as soon as it is known");
        int drawn = Plate.Dirtied;
        View.Fit(1.09f, "digits");
        View.Fit(1.0901f, "digits");
        View.Fit(1.09f, null);
        Check(Plate.Dirtied == drawn && Texts.All(t => t.textFormat.font == "digits"), "kept while it cannot be found");
        float width = Panel.width;
        View.Fit(.55f, "digits");
        Check(Plate.Dirtied == drawn + 1 && Math.Abs(Panel.width - width) < 4f, "sharp again in another resolution");
        View.Show(new HeadReading(), Red, null);
        drawn = Plate.Dirtied;
        View.Fit(1.3f, "digits");
        Check(Plate.Dirtied == drawn, "nothing to draw without content");
        View.Show(Reading(), Red, null);
        Check(Plate.Dirtied > drawn, "content brings it back");
    }

    // The plates are laid out when FairyGUI is already through with its objects.
    private static void InTheSameFrame()
    {
        var panel = new GComponent();
        var view = new PlayerHeadView(panel);
        int[] ink = Enumerable.Range(0, 256).Select(i => i % 16 > 3 && i % 16 < 12 ? 0x123456 : -1).ToArray();
        IEnumerable<GObject> Seen() => panel.Kids.Where(k => k.visible);
        // What it does once per frame.
        void Pass()
        {
            int order = 0;
            foreach (GObject part in Seen())
            {
                part.displayObject.renderingOrder = ++order;
                if (part.displayObject is TextField text) text.Redraw();
                else part.displayObject.graphics.UpdateMesh();
            }
        }
        bool Current(GObject part) => part.displayObject is TextField text
            ? text.Shown == ((GTextField)part).text : part.displayObject.graphics.Current;
        void Frame(HeadReading reading, int[] figure, float pushed)
        {
            view.Show(reading, Red, figure);
            view.PointTo(60, pushed);
            view.Crop(1f);
        }

        view.Fit(1.09f, "digits");
        Frame(Reading(6), null, 0);
        Check(Seen().All(part => !Current(part)), "new parts wait for their place in the drawing order");
        Pass();
        Check(Seen().All(Current), "and get it in the next frame");
        Frame(Reading(6, attack: -1, hp: 2), null, 0);
        Check(Seen().All(Current), "new digits, colours and places at once");
        Frame(Reading(6, attack: 2, hp: 11), null, 0);
        Check(Seen().All(Current), "wider again");
        // A stopwatch, a tip and a figure join in.
        Frame(Reading(7), ink, 30);
        Check(Seen().Where(part => part.displayObject.renderingOrder > 0).All(Current) &&
            Seen().Count(part => part.displayObject.renderingOrder == 0) == 3 &&
            Seen().Where(part => part.displayObject.renderingOrder == 0).All(part => !Current(part)), "only what is new has to wait");
        Pass();
        view.Fit(.55f, "digits");
        view.PointTo(-90, 30);
        Check(Seen().Count() == 2 + 1 + 3 + 6 && Seen().All(Current), "all of it in another resolution");
        view.PointTo(60, 30);
        Check(Seen().All(Current), "a tip that leans the other way");
    }
}

namespace UnityEngine
{
    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) { this.x = x; this.y = y; }
        internal static Vector2 zero => default;
    }

    internal struct Vector3
    {
        internal float x, y, z;
        internal Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    internal struct Color
    {
        internal float r, g, b, a;
        internal Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        internal static Color white => new Color(1f, 1f, 1f, 1f);
    }

    internal struct Color32
    {
        internal byte r, g, b, a;
        internal Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        private static byte Whole(float f) => (byte)Math.Round(f * 255f);
        public static implicit operator Color32(Color c) => new Color32(Whole(c.r), Whole(c.g), Whole(c.b), Whole(c.a));
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
    }

    internal static class Mathf
    {
        internal static float Abs(float a) => Math.Abs(a);
        internal static float Round(float a) => (float)Math.Round(a);
        internal static float Clamp(float a, float low, float high) => Math.Max(low, Math.Min(a, high));
    }

    internal static class Application
    {
        internal static bool isMobilePlatform => false;
    }
}

namespace FairyGUI
{
    internal enum AlignType { Left, Center, Right }

    internal interface IMeshFactory
    {
        void OnPopulateMesh(VertexBuffer vb);
    }

    internal sealed class VertexBuffer
    {
        internal readonly List<Vector3> Points = new List<Vector3>();
        internal readonly List<Color32> Colors = new List<Color32>();
        internal readonly List<int> Triangles = new List<int>();

        internal void AddVert(Vector3 position, Color32 color, Vector2 uv)
        {
            Points.Add(position);
            Colors.Add(color);
        }

        internal void AddTriangle(int a, int b, int c) => Triangles.AddRange(new[] { a, b, c });
    }

    internal sealed class NGraphics
    {
        private IMeshFactory _factory;
        internal int Dirtied;
        // Whether the mesh on the screen is the latest one.
        internal bool Current;

        internal T GetMeshFactory<T>() where T : class, IMeshFactory, new()
        {
            if (!(_factory is T)) _factory = new T();
            return (T)_factory;
        }

        internal void SetMeshDirty()
        {
            Dirtied++;
            Current = false;
        }

        internal bool UpdateMesh()
        {
            bool dirty = !Current;
            Current = true;
            return dirty;
        }

        internal VertexBuffer Draw()
        {
            var vb = new VertexBuffer();
            _factory.OnPopulateMesh(vb);
            return vb;
        }
    }

    internal class DisplayObject
    {
        // 0 until FairyGUI has gone through its objects for the first time.
        internal int renderingOrder;
        internal readonly NGraphics graphics = new NGraphics();
    }

    internal sealed class Shape : DisplayObject { }

    internal sealed class TextField : DisplayObject
    {
        internal GTextField Owner;
        internal string Shown;

        internal bool Redraw()
        {
            Shown = Owner.text;
            return true;
        }
    }

    internal sealed class NTexture
    {
        internal string Name;
    }

    internal class GObject
    {
        internal string name;
        internal bool touchable = true, visible = true;
        internal float x, y;
        internal GComponent parent;
        internal DisplayObject displayObject = new DisplayObject();
        internal virtual float width { get; set; }
        internal virtual float height { get; set; }
        internal void SetXY(float x, float y) { this.x = x; this.y = y; }
        internal void SetSize(float width, float height) { this.width = width; this.height = height; }
    }

    internal sealed class GComponent : GObject
    {
        internal readonly List<GObject> Kids = new List<GObject>();
        internal bool fairyBatching;
        internal void AddChild(GObject child) => AddChildAt(child, Kids.Count);

        internal void AddChildAt(GObject child, int index)
        {
            if (index < 0 || index > Kids.Count) throw new Exception("Invalid child index: " + index);
            Kids.Insert(index, child);
            child.parent = this;
        }
    }

    internal sealed class GGraph : GObject
    {
        internal readonly Shape shape = new Shape();
        internal GGraph() => displayObject = shape;
    }

    internal sealed class GImage : GObject
    {
        private NTexture _texture;
        internal NTexture texture
        {
            get => _texture;
            set
            {
                if (_texture != value) displayObject.graphics.SetMeshDirty();
                _texture = value;
            }
        }
    }

    internal sealed class TextFormat
    {
        internal string font = UIConfig.defaultFont;
        internal int size = 12;
        internal bool bold;
        internal Color color;
    }

    // Measures like FairyGUI: whole units, and two more on every side.
    internal sealed class GTextField : GObject
    {
        private static readonly float[] Digits = { .631f, .444f, .492f, .526f, .606f, .535f, .572f, .575f, .587f, .589f };
        internal string text = "";
        internal bool singleLine;
        internal AlignType align;
        internal TextFormat textFormat = new TextFormat();
        internal GTextField() => displayObject = new TextField { Owner = this };

        internal static float Advance(string text, int size) => (float)Math.Round(size *
            text.Sum(c => c >= '0' && c <= '9' ? Digits[c - '0'] : c == '/' ? .455f : c == '+' ? .579f : c == '-' ? .444f : 1f));

        internal override float width => text.Length == 0 ? 0f : Advance(text, textFormat.size) + 4f;
        internal override float height => (float)Math.Round(1.25f * textFormat.size) + 4f;
    }

    internal static class UIConfig
    {
        internal static string defaultFont = "default";
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class PlayerHeadIcons
    {
        internal static bool Loaded;
        private static readonly NTexture[] Pictures =
            Enum.GetNames(typeof(HeadIcon)).Select(name => new NTexture { Name = name }).ToArray();

        internal static NTexture Get(int icon, out Vector2 share)
        {
            share = new Vector2(.9f, .7f);
            return Loaded ? Pictures[icon] : null;
        }
    }
}
