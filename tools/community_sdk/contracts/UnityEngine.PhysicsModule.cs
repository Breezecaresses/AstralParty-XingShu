// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine
{
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
    public enum ForceMode { Force = 0, Impulse = 1, VelocityChange = 2, Acceleration = 5 }
    public enum CollisionFlags { None = 0, Sides = 1, Above = 2, Below = 4 }

    public struct RaycastHit
    {
        public Collider collider => throw null;
        public Transform transform => throw null;
        public Vector2 textureCoord => throw null;
        public Vector3 point { get; set; }
        public Vector3 normal { get; set; }
        public float distance { get; set; }
    }

    public class Collider : Component
    {
        internal Collider() { }
        public bool enabled { get; set; }
        public bool isTrigger { set => throw null; }
        public Rigidbody attachedRigidbody => throw null;
        public Bounds bounds => throw null;
        public Vector3 ClosestPoint(Vector3 position) => throw null;
        public bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance) => throw null;
    }

    public class BoxCollider : Collider
    {
        internal BoxCollider() { }
        public Vector3 center { set => throw null; }
        public Vector3 size { set => throw null; }
    }

    public class SphereCollider : Collider
    {
        internal SphereCollider() { }
        public float radius { set => throw null; }
    }

    public class CharacterController : Collider
    {
        internal CharacterController() { }
        public CollisionFlags Move(Vector3 motion) => throw null;
    }

    public class Rigidbody : Component
    {
        internal Rigidbody() { }
        public Vector3 velocity { get; set; }
        public Vector3 angularVelocity => throw null;
        public float mass => throw null;
        public bool useGravity { set => throw null; }
        public bool isKinematic { set => throw null; }
        public bool detectCollisions { set => throw null; }
        public void AddForce(Vector3 force, ForceMode mode) => throw null;
        public void AddTorque(Vector3 torque, ForceMode mode) => throw null;
    }

    public class Collision
    {
        internal Collision() { }
        public Collider collider => throw null;
        public GameObject gameObject => throw null;
        public Transform transform => throw null;
        public Vector3 relativeVelocity => throw null;
    }

    public class Physics
    {
        internal Physics() { }
        public static Vector3 gravity => throw null;
        public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask) => throw null;
        public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask,
                                   QueryTriggerInteraction queryTriggerInteraction) => throw null;
        public static int RaycastNonAlloc(Ray ray, RaycastHit[] results, float maxDistance, int layerMask,
                                          QueryTriggerInteraction queryTriggerInteraction) => throw null;
        public static int OverlapSphereNonAlloc(Vector3 position, float radius, Collider[] results,
            int layerMask, QueryTriggerInteraction queryTriggerInteraction) => throw null;
        public static int SphereCastNonAlloc(Vector3 origin, float radius, Vector3 direction, RaycastHit[] results,
            float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => throw null;
    }
}
