// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine
{
    public class Collider2D : Behaviour
    {
        internal Collider2D() { }
        public Vector2 offset => throw null;
        public Rigidbody2D attachedRigidbody => throw null;
        public bool OverlapPoint(Vector2 point) => throw null;
    }
    public sealed class PolygonCollider2D : Collider2D
    {
        internal PolygonCollider2D() { }
        public int pathCount => throw null;
        public int GetTotalPointCount() => throw null;
        public Vector2[] GetPath(int index) => throw null;
    }
    public sealed class CompositeCollider2D : Collider2D
    {
        internal CompositeCollider2D() { }
        public int pathCount => throw null;
        public int pointCount => throw null;
        public int GetPath(int index, Vector2[] points) => throw null;
    }
    public sealed class Rigidbody2D : Component
    {
        internal Rigidbody2D() { }
        public float mass => throw null;
        public Vector2 velocity => throw null;
    }
    public class Collision2D
    {
        internal Collision2D() { }
        public Collider2D collider => throw null;
        public GameObject gameObject => throw null;
        public Vector2 relativeVelocity => throw null;
    }
}
