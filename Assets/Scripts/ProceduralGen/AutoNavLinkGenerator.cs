using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

public class AutoNavLinkGenerator : MonoBehaviour
{
    [Header("Generation Settings")]
    [Tooltip("Automatically bake NavMesh and links on Start")]
    public bool generateOnStart = true;
    public float edgeSampleSpacing = 1.5f;
    public float[] outwardProbeDistances = new float[] { 2f, 4f, 6f, 8f, 10f };
    [SerializeField] private float MaxGenerationRadius = 250f;
    [Tooltip("Maximum downward distance the laser will check for a landing spot when baking.")]
    public float maxDropRaycastDistance = 20f;

    [Header("Gurt Jump Constraints")]
    public float maxJumpUpHeight = 6.0f;
    public float maxDropDownHeight = 15.0f;
    public float maxHorizontalJumpDist = 11.0f;
    public float minLinkSpacing = 2.0f;

    [Header("Collision Settings")]
    public LayerMask obstacleMask = ~0; 

    private Transform linksContainer;
    private readonly List<(Vector3 start, Vector3 end)> createdLinks = new List<(Vector3, Vector3)>();

    private const float JumpClearanceRadius = 0.1f;
    private const float JumpClearanceElevation = 1.2f;
    private const int RadialDirections = 16;
    private const float RadialRayRange = 8f;
    private const float ProbeStep = 0.5f;

    private List<float> probeDistances = new List<float>();

    void Start()
    {
        if (generateOnStart) BakeAndGenerateLinks();
    }

    [ContextMenu("Bake NavMesh & Auto-Generate Jump Links")]
    public void BakeAndGenerateLinks()
    {
        // One surface per agent type (Humanoid + MiniGurt); bake them all so both NavMeshes stay in sync.
        foreach (NavMeshSurface surface in GetComponents<NavMeshSurface>()) surface.BuildNavMesh();

        ClearGeneratedLinks();
        createdLinks.Clear();

        GameObject containerObj = new GameObject("Generated_NavLinks");
        containerObj.transform.SetParent(this.transform, false);
        linksContainer = containerObj.transform;

        BuildProbeDistances();

        HashSet<(Vector3Int, int)> probedEdges = new HashSet<(Vector3Int, int)>();

        foreach (Vector3 gridPoint in CollectGridSamples())
        {
            for (int d = 0; d < RadialDirections; d++)
            {
                float angle = d * (360f / RadialDirections) * Mathf.Deg2Rad;
                Vector3 outwardDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

                // Walk the NavMesh from the grid point to find the real edge in this direction.
                if (!NavMesh.Raycast(gridPoint, gridPoint + outwardDir * RadialRayRange, out NavMeshHit edgeHit, NavMesh.AllAreas))
                    continue;

                // Many grid points hit the same edge along the same direction; probe each edge spot once.
                Vector3Int edgeKey = new Vector3Int(
                    Mathf.RoundToInt(edgeHit.position.x * 2f),
                    Mathf.RoundToInt(edgeHit.position.y * 2f),
                    Mathf.RoundToInt(edgeHit.position.z * 2f));
                if (!probedEdges.Add((edgeKey, d))) continue;

                // Walkable ground just past the edge means this is not an open ledge.
                if (NavMesh.SamplePosition(edgeHit.position + outwardDir * 0.6f, out NavMeshHit _, 0.3f, NavMesh.AllAreas))
                    continue;

                ProbeFromEdgePoint(edgeHit.position, outwardDir);
            }
        }

        // New links are enabled by default; re-filter every agent type's links (Humanoid and MiniGurt) against the
        // current jump limits, then let every Gurt re-plan.
        NavLinkCoordinator.ReapplyAll();
        foreach (GoblinAI gurt in FindObjectsByType<GoblinAI>())
        {
            gurt.UpdateAvailableJumps();
        }
    }

    // Uniform XZ grid (aligned to world multiples of edgeSampleSpacing) rasterized over every NavMesh triangle,
    // so stacked platforms each get their own samples at the correct height.
    private List<Vector3> CollectGridSamples()
    {
        List<Vector3> samples = new List<Vector3>();
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.indices.Length < 3) return samples;

        float spacing = Mathf.Max(0.25f, edgeSampleSpacing);
        Vector3 center = transform.position;
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        for (int i = 0; i + 2 < tri.indices.Length; i += 3)
        {
            Vector3 a = tri.vertices[tri.indices[i]];
            Vector3 b = tri.vertices[tri.indices[i + 1]];
            Vector3 c = tri.vertices[tri.indices[i + 2]];

            float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
            float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
            float maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));

            if (maxX < center.x - MaxGenerationRadius || minX > center.x + MaxGenerationRadius ||
                maxZ < center.z - MaxGenerationRadius || minZ > center.z + MaxGenerationRadius) continue;

            int gx0 = Mathf.CeilToInt(minX / spacing), gx1 = Mathf.FloorToInt(maxX / spacing);
            int gz0 = Mathf.CeilToInt(minZ / spacing), gz1 = Mathf.FloorToInt(maxZ / spacing);
            bool containsGridPoint = false;

            for (int gx = gx0; gx <= gx1; gx++)
            {
                for (int gz = gz0; gz <= gz1; gz++)
                {
                    float px = gx * spacing;
                    float pz = gz * spacing;
                    if (!TryGetTriangleHeight(a, b, c, px, pz, out float py)) continue;

                    containsGridPoint = true;
                    if (!seen.Add(new Vector3Int(gx, Mathf.RoundToInt(py * 2f), gz))) continue;

                    Vector3 point = new Vector3(px, py, pz);
                    if ((point - center).sqrMagnitude > MaxGenerationRadius * MaxGenerationRadius) continue;
                    samples.Add(point);
                }
            }

            // Small platforms (after agent-radius erosion) can fall between grid lines entirely; sample their centroid.
            if (!containsGridPoint)
            {
                Vector3 centroid = (a + b + c) / 3f;
                if ((centroid - center).sqrMagnitude <= MaxGenerationRadius * MaxGenerationRadius) samples.Add(centroid);
            }
        }
        return samples;
    }

    private static bool TryGetTriangleHeight(Vector3 a, Vector3 b, Vector3 c, float px, float pz, out float py)
    {
        py = 0f;
        float denom = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
        if (Mathf.Abs(denom) < 1e-6f) return false;

        float w1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / denom;
        float w2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / denom;
        float w3 = 1f - w1 - w2;
        if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) return false;

        py = w1 * a.y + w2 * b.y + w3 * c.y;
        return true;
    }

    [ContextMenu("Clear Generated Jump Links")]
    public void ClearGeneratedLinks()
    {
        Transform existing = transform.Find("Generated_NavLinks");
        if (existing != null)
        {
            if (Application.isPlaying) Destroy(existing.gameObject);
            else DestroyImmediate(existing.gameObject);
        }
    }

    private void ProbeFromEdgePoint(Vector3 highPoint, Vector3 outwardDir)
    {
        // Nearest-first probing sees straight through air gaps to whatever is far below, so a single
        // "first valid hit wins" rule always picks the floor. Keep one link per distinct landing level instead.
        HashSet<int> linkedLevels = new HashSet<int>();

        foreach (float dist in probeDistances)
        {
            if (dist > maxHorizontalJumpDist) continue;
            Vector3 probeOrigin = highPoint + outwardDir * dist + Vector3.up * 2.5f;

            if (!Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit hit, maxDropRaycastDistance, obstacleMask, QueryTriggerInteraction.Ignore))
                continue;
            if (!NavMesh.SamplePosition(hit.point, out NavMeshHit lowerNavHit, 1.0f, NavMesh.AllAreas)) continue;

            Vector3 lowPoint = lowerNavHit.position;
            float deltaY = highPoint.y - lowPoint.y;

            if (Mathf.Abs(deltaY) < 0.8f && dist < 3.0f) continue;

            float horizDist = Vector2.Distance(new Vector2(highPoint.x, highPoint.z), new Vector2(lowPoint.x, lowPoint.z));
            if (horizDist > maxHorizontalJumpDist) continue;

            int levelKey = Mathf.RoundToInt(lowPoint.y * 2f);
            if (linkedLevels.Contains(levelKey)) continue;

            if (!HasJumpArcClearance(lowPoint, highPoint)) continue;

            linkedLevels.Add(levelKey);
            // Pre-bake every geometric possibility; the agent filters links by its current upgrades at runtime.
            TryCreateLink(lowPoint, highPoint);
        }
    }

    // The user-supplied distances are kept, then filled in at a fixed step so a platform sitting between
    // the listed distances (e.g. just past a 1-2 unit gap plus NavMesh agent-radius erosion) is never skipped.
    private void BuildProbeDistances()
    {
        SortedSet<float> distances = new SortedSet<float>();
        if (outwardProbeDistances != null)
        {
            foreach (float d in outwardProbeDistances)
            {
                if (d > 0f) distances.Add(d);
            }
        }

        for (float d = ProbeStep; d <= maxHorizontalJumpDist; d += ProbeStep)
        {
            distances.Add(d);
        }

        probeDistances = new List<float>(distances);
    }

    private bool HasJumpArcClearance(Vector3 start, Vector3 end)
    {
        Vector3 peak = Vector3.Lerp(start, end, 0.5f);
        peak.y = Mathf.Max(start.y, end.y) + 1.75f;
        Vector3 startElevated = start + Vector3.up * JumpClearanceElevation;
        Vector3 endElevated = end + Vector3.up * JumpClearanceElevation;

        // SphereCast ignores colliders it starts inside of, so check the arc nodes for overlap explicitly.
        if (Physics.CheckSphere(startElevated, JumpClearanceRadius, obstacleMask, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.CheckSphere(peak, JumpClearanceRadius, obstacleMask, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.CheckSphere(endElevated, JumpClearanceRadius, obstacleMask, QueryTriggerInteraction.Ignore)) return false;

        if (ArcSegmentBlocked(startElevated, peak)) return false;
        if (ArcSegmentBlocked(peak, endElevated)) return false;
        return true;
    }

    private bool ArcSegmentBlocked(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.001f) return false;

        return Physics.SphereCast(from, JumpClearanceRadius, delta / dist, out RaycastHit _, dist, obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private void TryCreateLink(Vector3 pointA, Vector3 pointB)
    {
        // startPoint is always the higher ledge, so a one-way link is always a drop.
        bool aIsHigher = pointA.y >= pointB.y;
        Vector3 startWorld = aIsHigher ? pointA : pointB;
        Vector3 endWorld = aIsHigher ? pointB : pointA;
        bool bidirectional = startWorld.y - endWorld.y <= maxJumpUpHeight;

        foreach (var existing in createdLinks)
        {
            if (Vector3.Distance(existing.start, startWorld) < minLinkSpacing && Vector3.Distance(existing.end, endWorld) < minLinkSpacing) return;
            if (bidirectional && Vector3.Distance(existing.start, endWorld) < minLinkSpacing && Vector3.Distance(existing.end, startWorld) < minLinkSpacing) return;
        }

        createdLinks.Add((startWorld, endWorld));
        CreateLinkObject($"JumpLink_{createdLinks.Count}", startWorld, endWorld, bidirectional, NavAgentTypes.Humanoid);

        // A NavMeshLink serves a single agent type, so every Humanoid link gets an identical MiniGurt twin at the same
        // start/end points. Both agent types therefore share the exact same jump spots.
        if (NavAgentTypes.HasMiniGurtType)
        {
            CreateLinkObject($"JumpLink_{createdLinks.Count}_Mini", startWorld, endWorld, bidirectional, NavAgentTypes.MiniGurt);
        }
    }

    private void CreateLinkObject(string linkName, Vector3 startWorld, Vector3 endWorld, bool bidirectional, int agentTypeID)
    {
        GameObject linkObj = new GameObject(linkName);
        linkObj.transform.SetParent(linksContainer, false);
        linkObj.transform.position = startWorld;

        NavMeshLink link = linkObj.AddComponent<NavMeshLink>();
        link.startPoint = Vector3.zero;
        link.endPoint = linkObj.transform.InverseTransformPoint(endWorld);
        link.width = 1.0f;
        link.bidirectional = bidirectional;
        link.autoUpdate = true;
        link.agentTypeID = agentTypeID;
    }
}
