// Public signatures for settings pages and handwritten plugins. Compile with /refonly.
namespace UnityEngine
{
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }
    public sealed class CanvasGroup : Behaviour
    {
        internal CanvasGroup() { }
        public float alpha { get; set; }
        public bool interactable { get; set; }
        public bool blocksRaycasts { get; set; }
        public bool ignoreParentGroups { get; set; }
    }

    public sealed class Canvas : Behaviour
    {
        private Canvas() { }
        public float scaleFactor { get; set; }
        public int sortingOrder { get; set; }
        public bool overrideSorting { get; set; }
        public RenderMode renderMode { get; set; }
        public static void ForceUpdateCanvases() => throw null;
        public delegate void WillRenderCanvases();
        public static event WillRenderCanvases willRenderCanvases
        {
            add { throw null; }
            remove { throw null; }
        }
    }
}
