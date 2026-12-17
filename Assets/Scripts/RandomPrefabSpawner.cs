using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class RandomPrefabSpawner : MonoBehaviour
{
    [Header("What to spawn")]
    public GameObject[] prefabs;

    [Header("AR")]
    [Tooltip("Defaults to the first ARPlaneManager found in the scene.")]
    public ARPlaneManager planeManager;
    [Tooltip("Horizontal Up = floors and tables. Enable Allow Walls to also use vertical planes.")]
    public bool allowWalls = false;
    [Tooltip("Ignore tiny planes (square meters).")]
    [Min(0f)] public float minPlaneArea = 0.1f;
    [Tooltip("Keep spawns this far inside the plane's edge (meters) so they don't hang off the edge.")]
    [Min(0f)] public float edgeMargin = 0.05f;

    [Header("Floating height (above the detected surface)")]
    [Tooltip("Lowest a spawn can float above the surface (meters).")]
    [Min(0f)] public float minHeight = 0.2f;
    [Tooltip("Highest a spawn can float above the surface (meters).")]
    [Min(0f)] public float maxHeight = 1.5f;
    [Tooltip("On = random orientation. Off = stays upright.")]
    public bool randomRotation = true;

    [Header("Bounds (sphere around the player)")]
    public Transform player;
    [Min(0f)] public float minRadius = 0.5f;
    [Min(0.01f)] public float maxRadius = 3f;

    [Header("When to spawn")]
    public bool autoSpawn = true;
    [Min(0.05f)] public float spawnInterval = 2f;
    [Tooltip("Most donuts alive at once. New ones spawn as old ones are collected or expire. 0 = no limit.")]
    public int maxSpawned = 20;
    [Tooltip("How many donuts to try to spawn each interval.")]
    [Min(1)] public int spawnsPerInterval = 5;

    [Tooltip("Random placement attempts per spawn before giving up this round.")]
    [Min(1)] public int attemptsPerSpawn = 60;

    private readonly List<GameObject> alive = new List<GameObject>();
    private Coroutine spawnRoutine;
    private readonly List<ARPlane> candidates = new List<ARPlane>();
    private readonly List<float> weights = new List<float>();

private void Start()
    {
        if (player == null && Camera.main != null)
            player = Camera.main.transform;

        if (planeManager == null)
            planeManager = FindFirstObjectByType<ARPlaneManager>();

        if (autoSpawn)
            StartSpawning();
    }

private IEnumerator SpawnLoop()
    {
        var wait = new WaitForSeconds(spawnInterval);
        while (true)
        {
            for (int i = 0; i < spawnsPerInterval; i++)
            {
                if (!HasRoom()) break;
                Spawn();
            }
            yield return wait;
        }
    }


    public void StartSpawning()
    {
        if (spawnRoutine == null)
            spawnRoutine = StartCoroutine(SpawnLoop());
    }


    public void StopSpawning()
    {
        if (spawnRoutine != null)
        {
            StopCoroutine(spawnRoutine);
            spawnRoutine = null;
        }
    }


    public void ClearAll()
    {
        for (int i = 0; i < alive.Count; i++)
            if (alive[i] != null) Destroy(alive[i]);
        alive.Clear();
    }

    private bool HasRoom()
    {
        alive.RemoveAll(g => g == null);
        return maxSpawned <= 0 || alive.Count < maxSpawned;
    }



    public GameObject Spawn()
    {
        if (prefabs == null || prefabs.Length == 0)
        {
            Debug.LogWarning($"{name}: no prefabs assigned.", this);
            return null;
        }

        if (player == null || planeManager == null)
        {
            Debug.LogWarning($"{name}: missing player/camera or ARPlaneManager.", this);
            return null;
        }

        GameObject prefab = prefabs[Random.Range(0, prefabs.Length)];
        if (prefab == null) return null;

        if (!TryGetSpawnPose(out Vector3 position, out Quaternion rotation))
            return null; // no suitable plane in range (yet), try again next interval

        GameObject instance = Instantiate(prefab, position, rotation);
        alive.Add(instance);
        return instance;
    }

    //AI helped
    private bool TryGetSpawnPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;

        // Gather usable planes, weighted by area so big floors get more spawns than tiny ledges.
        candidates.Clear();
        weights.Clear();
        float totalWeight = 0f;

        foreach (ARPlane plane in planeManager.trackables)
        {
            if (plane.trackingState != TrackingState.Tracking) continue;
            if (!IsAllowedAlignment(plane.alignment)) continue;
            if (!plane.boundary.IsCreated || plane.boundary.Length < 3) continue;

            float area = plane.size.x * plane.size.y;
            if (area < minPlaneArea) continue;

            candidates.Add(plane);
            totalWeight += area;
            weights.Add(totalWeight); // cumulative
        }

        if (candidates.Count == 0) return false;

        float minR = Mathf.Min(minRadius, maxRadius);
        float lowH = Mathf.Min(minHeight, maxHeight);
        float highH = Mathf.Max(minHeight, maxHeight);

        for (int i = 0; i < attemptsPerSpawn; i++)
        {
            ARPlane plane = PickWeighted(totalWeight);

            if (!TryRandomPointOnPlane(plane, out Vector3 worldPoint)) continue;

            // Float the point up off the surface by a random amount.
            worldPoint += plane.normal * Random.Range(lowH, highH);

            // Must be inside the spherical shell around the player.
            float dist = Vector3.Distance(worldPoint, player.position);
            if (dist < minR || dist > maxRadius) continue;

            position = worldPoint;
            rotation = randomRotation
                ? Random.rotation
                : Quaternion.FromToRotation(Vector3.up, plane.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            return true;
        }

        return false;
    }

    private ARPlane PickWeighted(float totalWeight)
    {
        float r = Random.value * totalWeight;
        for (int i = 0; i < weights.Count; i++)
            if (r <= weights[i]) return candidates[i];
        return candidates[candidates.Count - 1];
    }

    private bool IsAllowedAlignment(PlaneAlignment alignment)
    {
        if (alignment == PlaneAlignment.HorizontalUp) return true;
        if (allowWalls && alignment == PlaneAlignment.Vertical) return true;
        return false;
    }


    private bool TryRandomPointOnPlane(ARPlane plane, out Vector3 worldPoint)
    {
        worldPoint = default;
        NativeArray<Vector2> boundary = plane.boundary;
        Vector2 lo = boundary[0], hi = boundary[0];
        for (int i = 1; i < boundary.Length; i++)
        {
            lo = Vector2.Min(lo, boundary[i]);
            hi = Vector2.Max(hi, boundary[i]);
        }

        var local = new Vector2(Random.Range(lo.x, hi.x), Random.Range(lo.y, hi.y));

        if (!PointInPolygon(local, boundary)) return false;
        if (edgeMargin > 0f && DistanceToEdge(local, boundary) < edgeMargin) return false;

        worldPoint = plane.transform.TransformPoint(new Vector3(local.x, 0f, local.y));
        return true;
    }

    private static bool PointInPolygon(Vector2 p, NativeArray<Vector2> poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.y > p.y) != (b.y > p.y) &&
                p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    private static float DistanceToEdge(Vector2 p, NativeArray<Vector2> poly)
    {
        float best = float.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[j], b = poly[i];
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    private void OnDrawGizmosSelected()
    {
        Transform center = player != null ? player : (Camera.main != null ? Camera.main.transform : null);
        if (center == null) return;

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(center.position, maxRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center.position, minRadius);
    }
}
