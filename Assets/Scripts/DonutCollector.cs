using UnityEngine;
using UnityEngine.Events;

public class DonutCollector : MonoBehaviour
{
    [Header("Aiming")]
    [Tooltip("Defaults to Camera.main (the AR camera) if left empty.")]
    public Camera playerCamera;
    [Tooltip("How far away a donut can be collected (meters).")]
    [Min(0.1f)] public float maxDistance = 5f;
    [Tooltip("Aim assist: radius of the sphere cast from the screen center (meters). Donuts are tiny, so a little helps. 0 = a plain thin ray.")]
    [Min(0f)] public float aimRadius = 0.05f;

    [Header("Collecting")]
    [Tooltip("Seconds the donut must stay at the center of the screen to be collected.")]
    [Min(0.1f)] public float collectionTime = 2f;
    [Tooltip("How long the aim can slip off the donut (seconds) before progress resets. Forgives jitter and moving donuts.")]
    [Min(0f)] public float lossTolerance = 0.15f;
    [Tooltip("Also recognize donuts by this tag (only used if the tag exists). Donuts with a DonutDrifter are always recognized.")]
    public string donutTag = "Donut";

    [Header("Events (hook up UI, sounds, score)")]
    [Tooltip("Fires when a donut first comes under the crosshair.")]
    public UnityEvent<GameObject> onTargetAcquired;
    [Tooltip("Fires every frame while collecting, with progress from 0 to 1.")]
    public UnityEvent<float> onProgressChanged;
    [Tooltip("Fires when the aim leaves the donut and progress resets.")]
    public UnityEvent onTargetLost;
    [Tooltip("Fires right before the collected donut despawns.")]
    public UnityEvent<GameObject> onCollected;

    [Header("Debug")]
    public bool logCollections = false;
    public int CollectedCount { get; private set; }
    public float Progress => Mathf.Clamp01(heldTime / collectionTime);
    public GameObject CurrentTarget => target;

    private static readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    private GameObject target;
    private float heldTime;
    private float lostTime;
    private bool tagDefined;

    private void Start()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;

        // CompareTag throws if the tag isn't defined, so test once up front.
        tagDefined = !string.IsNullOrEmpty(donutTag);
        if (tagDefined)
        {
            try { gameObject.CompareTag(donutTag); }
            catch (UnityException) { tagDefined = false; }
        }
    }

    private void Update()
    {
        if (playerCamera == null) return;

        float dt = Time.deltaTime;
        GameObject lookedAt = GetDonutAtScreenCenter();

        if (lookedAt != null)
        {
            lostTime = 0f;

            // New donut under the crosshair: start fresh on it.
            if (lookedAt != target)
            {
                if (target != null) onTargetLost?.Invoke();
                target = lookedAt;
                heldTime = 0f;
                onTargetAcquired?.Invoke(target);
            }

            heldTime += dt;
            onProgressChanged?.Invoke(Progress);

            if (heldTime >= collectionTime)
                Collect(target);
        }
        else if (target != null || heldTime > 0f)
        {
            // The target may also have been destroyed by something else (e.g. its lifetime ran out).
            lostTime += dt;
            if (target == null || lostTime > lossTolerance)
                ResetTarget();
        }
    }

    private GameObject GetDonutAtScreenCenter()
    {
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        int count = aimRadius > 0f
            ? Physics.SphereCastNonAlloc(ray, aimRadius, hitBuffer, maxDistance, Physics.AllLayers, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(ray, hitBuffer, maxDistance, Physics.AllLayers, QueryTriggerInteraction.Ignore);

        // Take the nearest thing hit. If a wall or floor is closer than the donut, the donut is hidden.
        float nearest = float.MaxValue;
        Collider nearestCollider = null;
        for (int i = 0; i < count; i++)
        {
            if (hitBuffer[i].distance < nearest)
            {
                nearest = hitBuffer[i].distance;
                nearestCollider = hitBuffer[i].collider;
            }
        }

        return nearestCollider != null ? ResolveDonut(nearestCollider) : null;
    }

    private GameObject ResolveDonut(Collider col)
    {
        var drifter = col.GetComponentInParent<DonutDrifter>();
        if (drifter != null) return drifter.gameObject;

        if (tagDefined && col.CompareTag(donutTag)) return col.gameObject;

        return null;
    }

    private void Collect(GameObject donut)
    {
        CollectedCount++;
        if (logCollections)
            Debug.Log($"Collected {donut.name} (total: {CollectedCount})", this);

        onCollected?.Invoke(donut);

        var drifter = donut.GetComponent<DonutDrifter>();
        if (drifter != null) drifter.Despawn();
        else Destroy(donut);

        target = null;
        heldTime = 0f;
        lostTime = 0f;
        onProgressChanged?.Invoke(0f);
    }

    private void ResetTarget()
    {
        bool hadTarget = target != null;
        target = null;
        heldTime = 0f;
        lostTime = 0f;
        onProgressChanged?.Invoke(0f);
        if (hadTarget) onTargetLost?.Invoke();
    }
}
