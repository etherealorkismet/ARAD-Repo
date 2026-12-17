using UnityEngine;
using UnityEngine.XR.ARFoundation;


public class DonutDrifter : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Random drift speed range (meters per second).")]
    public Vector2 speedRange = new Vector2(0.05f, 0.3f);
    [Tooltip("On = can drift in any 3D direction. Off = sideways only.")]
    public bool allowVerticalMovement = true;
    [Tooltip("Max distance from its spawn point (meters). When reached it turns back around. 0 = unlimited.")]
    [Min(0f)] public float maxDriftDistance = 1f;

    [Header("Bouncing")]
    [Tooltip("Bounce off other donuts.")]
    public bool bounceOffDonuts = true;
    [Tooltip("Also recognize donuts by this tag (only used if the tag exists in the project). Donuts with a DonutDrifter are always recognized.")]
    public string donutTag = "Donut";
    [Tooltip("Bounce off detected AR planes (floors, walls, tables). Needs colliders on the plane prefab.")]
    public bool bounceOffPlanes = true;
    [Tooltip("Bounce off horizontal planes (floors, table tops). Turn this off so donuts can pass through tables instead of bouncing off the surface. Only used if Bounce Off Planes is on.")]
    public bool bounceOffHorizontalPlanes = true;
    [Tooltip("When bouncing off horizontal planes, only bounce off the floor (the lowest horizontal plane) and let donuts pass through tables and other higher surfaces. ARCore can't label planes, so the floor is guessed by height.")]
    public bool floorOnly = true;
    [Tooltip("Horizontal planes within this height (meters) of the lowest one count as the floor.")]
    [Min(0f)] public float floorHeightTolerance = 0.15f;
    [Tooltip("The lowest horizontal plane is only trusted as the floor if it is at least this far below the camera. Stops a table being mistaken for the floor before the real floor has been scanned.")]
    [Min(0f)] public float minFloorDepthBelowCamera = 0.8f;
    [Tooltip("Bounce off vertical planes (walls). Only used if Bounce Off Planes is on.")]
    public bool bounceOffVerticalPlanes = true;


    [Header("Rotation")]
    [Tooltip("Random roll speed range (degrees per second).")]
    public Vector2 spinSpeedRange = new Vector2(45f, 180f);
    [Tooltip("On = rolls along its direction of travel like a wheel. Off = spins around a random axis.")]
    public bool rollAlongDirection = true;

    [Header("Lifetime")]
    [Tooltip("Random lifetime range (seconds) before it despawns.")]
    public Vector2 lifetimeRange = new Vector2(8f, 15f);
    [Tooltip("Shrinks to nothing over this many seconds at the end of its life. 0 = disappears instantly.")]
    [Min(0f)] public float shrinkDuration = 1f;

    private const float Skin = 0.005f;
    public static float SpeedMultiplier = 1f;

    
private static ARPlaneManager planeManager;
    private static int floorFrame = -1;
    private static bool hasFloor;
    private static float floorY;


    private static readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    private Vector3 direction;
    private Vector3 rollAxis;
    private Vector3 spawnPosition;
    private Vector3 startScale;
    private float speed;
    private float spinSpeed;
    private float lifetime;
    private float age;
    private float radius;
    private bool tagDefined;

    private void Start()
    {
        spawnPosition = transform.position;
        startScale = transform.localScale;

        speed = Random.Range(speedRange.x, speedRange.y) * SpeedMultiplier;
        spinSpeed = Random.Range(spinSpeedRange.x, spinSpeedRange.y);
        lifetime = Random.Range(lifetimeRange.x, lifetimeRange.y);
        radius = ComputeRadius();

        tagDefined = !string.IsNullOrEmpty(donutTag);
        if (tagDefined)
        {
            try { gameObject.CompareTag(donutTag); }
            catch (UnityException) { tagDefined = false; }
        }

        SetDirection(RandomDirection());
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        Move(speed * dt);

        if (maxDriftDistance > 0f)
        {
            Vector3 offset = transform.position - spawnPosition;
            if (offset.magnitude >= maxDriftDistance)
            {
                transform.position = spawnPosition + offset.normalized * maxDriftDistance;
                SetDirection((-offset).normalized + RandomDirection() * 0.5f);
            }
        }

        // Rotate
        transform.Rotate(rollAxis, spinSpeed * dt, Space.World);

        // Lifetime
        age += dt;
        if (age >= lifetime)
        {
            Despawn();
            return;
        }

        // Shrink out at the end of life
        if (shrinkDuration > 0f)
        {
            float timeLeft = lifetime - age;
            if (timeLeft < shrinkDuration)
                transform.localScale = startScale * Mathf.Clamp01(timeLeft / shrinkDuration);
        }
    }
   
    public void Despawn()
    {
        Destroy(gameObject);
    }




    //AI
    private void Move(float step)
    {
        Vector3 pos = transform.position;

        int count = Physics.SphereCastNonAlloc(
            pos, radius, direction, hitBuffer, step + Skin,
            Physics.AllLayers, QueryTriggerInteraction.Ignore);

        bool found = false;
        RaycastHit best = default;
        float nearest = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hitBuffer[i];
            if (h.collider.transform.IsChildOf(transform)) continue; // ourselves
            if (!IsBounceTarget(h.collider)) continue;

            if (h.distance < nearest)
            {
                nearest = h.distance;
                best = h;
                found = true;
            }
        }

        if (!found)
        {
            transform.position = pos + direction * step;
            return;
        }

        // Stop just short of the surface, then bounce.
        float travel = Mathf.Min(Mathf.Max(0f, nearest - Skin), step);
        transform.position = pos + direction * travel;

        Vector3 normal = best.normal;
        if (Vector3.Dot(direction, normal) < 0f)
            SetDirection(Vector3.Reflect(direction, normal));
    }

private bool IsBounceTarget(Collider col)
    {
        if (bounceOffPlanes)
        {
            var plane = col.GetComponentInParent<ARPlane>();
            if (plane != null && ShouldBounceOffPlane(plane))
                return true;
        }

        if (bounceOffDonuts)
        {
            if (col.GetComponentInParent<DonutDrifter>() != null) return true;
            if (tagDefined && col.CompareTag(donutTag)) return true;
        }

        return false;
    }

private bool ShouldBounceOffPlane(ARPlane plane)
    {
        switch (plane.alignment)
        {
            case UnityEngine.XR.ARSubsystems.PlaneAlignment.HorizontalUp:
            case UnityEngine.XR.ARSubsystems.PlaneAlignment.HorizontalDown:
                if (!bounceOffHorizontalPlanes) return false;
                return !floorOnly || IsFloor(plane);
            default:
                return bounceOffVerticalPlanes;
        }
    }

private bool IsFloor(ARPlane plane)
    {
        UpdateFloorHeight();
        if (!hasFloor) return false;
        return plane.transform.position.y <= floorY + floorHeightTolerance;
    }

    // The floor is taken to be the lowest upward-facing plane, once it is far enough below the camera.
    private void UpdateFloorHeight()
    {
        if (floorFrame == Time.frameCount) return;
        floorFrame = Time.frameCount;
        hasFloor = false;

        if (planeManager == null)
            planeManager = FindFirstObjectByType<ARPlaneManager>();
        if (planeManager == null) return;

        float lowest = float.MaxValue;
        foreach (ARPlane p in planeManager.trackables)
        {
            if (p.alignment != UnityEngine.XR.ARSubsystems.PlaneAlignment.HorizontalUp) continue;
            float y = p.transform.position.y;
            if (y < lowest) lowest = y;
        }
        if (lowest == float.MaxValue) return;

        Camera cam = Camera.main;
        if (cam != null && cam.transform.position.y - lowest < minFloorDepthBelowCamera) return;

        floorY = lowest;
        hasFloor = true;
    }



    private float ComputeRadius()
    {
        Bounds b;
        var col = GetComponentInChildren<Collider>();
        if (col != null)
            b = col.bounds;
        else
        {
            var rend = GetComponentInChildren<Renderer>();
            if (rend == null) return 0.03f;
            b = rend.bounds;
        }

        Vector3 e = b.extents;
        return Mathf.Max(0.005f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
    }


    private Vector3 RandomDirection()
    {
        if (allowVerticalMovement)
            return Random.onUnitSphere;

        Vector2 flat = Random.insideUnitCircle.normalized;
        return new Vector3(flat.x, 0f, flat.y);
    }

    private void SetDirection(Vector3 newDirection)
    {
        if (!allowVerticalMovement)
            newDirection.y = 0f;

        direction = newDirection.sqrMagnitude > 0.0001f ? newDirection.normalized : RandomDirection();

        if (rollAlongDirection)
        {
            // Axis perpendicular to travel direction, so it rolls "forward" along it.
            rollAxis = Vector3.Cross(Vector3.up, direction);
            if (rollAxis.sqrMagnitude < 0.0001f) rollAxis = Vector3.right;
            rollAxis.Normalize();
        }
        else if (rollAxis == Vector3.zero)
        {
            rollAxis = Random.onUnitSphere;
        }
    }
}
