// SDK public signatures for /refonly. Never load or redistribute the output.
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
// The client's stripped mscorlib lacks this compiler-recognized assembly attribute.
// Its string argument supplies the manifest version. It is not a public Unity type.
namespace System.Reflection
{
    internal sealed class AssemblyVersionAttribute : System.Attribute
    {
        public AssemblyVersionAttribute(string version) { }
    }
}

namespace UnityEngine.EventSystems
{
    public abstract class UIBehaviour : MonoBehaviour
    {
        internal UIBehaviour() { }
    }
}

namespace UnityEngine.UI
{
    public abstract class Graphic : EventSystems.UIBehaviour
    {
        internal Graphic() { }
        public virtual Color color { get; set; }
        public virtual bool raycastTarget { get; set; }
        public Canvas canvas => throw null;
        public virtual void SetNativeSize() => throw null;
        public RectTransform rectTransform { get { throw null; } }
    }

    public abstract class MaskableGraphic : Graphic
    {
        internal MaskableGraphic() { }
    }

    public class Text : MaskableGraphic
    {
        internal Text() { }
        public Font font { get; set; }
        public TextAnchor alignment { get; set; }
        public FontStyle fontStyle { get; set; }
        public float lineSpacing { get; set; }
        public VerticalWrapMode verticalOverflow { get; set; }
        public virtual string text { get { throw null; } set { throw null; } }
        public bool supportRichText { get { throw null; } set { throw null; } }
        public HorizontalWrapMode horizontalOverflow { get { throw null; } set { throw null; } }
        public int fontSize { get { throw null; } set { throw null; } }
        public int resizeTextMaxSize { get { throw null; } set { throw null; } }
        public int resizeTextMinSize { get { throw null; } set { throw null; } }
        public bool resizeTextForBestFit { get { throw null; } set { throw null; } }
    }

    public class Image : MaskableGraphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        internal Image() { }
        public Sprite sprite { get; set; }
        public Sprite overrideSprite { get; set; }
        public Type type { get; set; }
        public bool preserveAspect { get; set; }
        public float fillAmount { get; set; }
        public override void SetNativeSize() => throw null;
    }

    public class RawImage : MaskableGraphic
    {
        internal RawImage() { }
        public Texture texture { get; set; }
        public Rect uvRect { get; set; }
        public override void SetNativeSize() => throw null;
    }

    public class Selectable : EventSystems.UIBehaviour
    {
        internal Selectable() { }
        public bool interactable { get; set; }
        public Graphic targetGraphic { get; set; }
        public Image image { get; set; }
        public virtual void Select() => throw null;
    }

    public class Toggle : Selectable
    {
        internal Toggle() { }
        public class ToggleEvent : Events.UnityEvent<bool> { }
        public ToggleEvent onValueChanged;
        public bool isOn { get; set; }
        public void SetIsOnWithoutNotify(bool value) { throw null; }
    }

    public class Slider : Selectable
    {
        internal Slider() { }
        public class SliderEvent : Events.UnityEvent<float> { }
        public SliderEvent onValueChanged { get; set; }
        public float minValue { get; set; }
        public float maxValue { get; set; }
        public virtual float value { get; set; }
        public bool wholeNumbers { get { throw null; } set { throw null; } }
        public virtual void SetValueWithoutNotify(float value) { throw null; }
    }

    public class Button : Selectable
    {
        internal Button() { }
        public class ButtonClickedEvent : Events.UnityEvent { }
        public ButtonClickedEvent onClick { get; set; }
    }

    public class ScrollRect : EventSystems.UIBehaviour
    {
        internal ScrollRect() { }
        public RectTransform content { get; set; }
        public RectTransform viewport { get; set; }
        public bool horizontal { get; set; }
        public bool vertical { get; set; }
        public float verticalNormalizedPosition { get; set; }
        public void StopMovement() => throw null;
    }
}
