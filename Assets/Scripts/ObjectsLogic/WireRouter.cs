using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Routes a wire that hugs collider surfaces (floors, walls, ceilings, props)
/// from a start point to an end point, and renders it as a 3D tube mesh.
///
/// Routing: from the start, it steps toward the goal, always moving *along* the
/// current surface (the goal direction projected onto the surface plane).
/// Each step handles one of three cases:
///   1. Something blocks the way  -> inside corner (floor -> wall). Climb onto it.
///      If the goal is on the far side of that wall, go straight up and over it.
///   2. Surface continues below   -> keep following it (also handles slopes and curves).
///   3. Surface disappears        -> outside corner (top of a wall, edge of a table). Wrap over it.
///
/// Rendering: corners are rounded with small arcs, then a ring of vertices is swept
/// along the path (parallel-transport frames, so the tube never twists) and stitched into a mesh.
///
/// Keep this object's scale at (1,1,1); the tube is built in world units.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class WireRouter : MonoBehaviour
{
    [Header("Endpoints (each anchor's local up = the surface normal)")]
    public Transform startAnchor;
    public Transform endAnchor;

    [Header("Routing")]
    public LayerMask surfaceMask = ~0;
    [Tooltip("Distance per step. Smaller is more accurate but slower.")]
    public float stepSize = 0.05f;
    [Tooltip("How far the wire's centre sits off the surface. Kept at least as large as the tube radius.")]
    public float surfaceOffset = 0.01f;
    public int maxSteps = 10000;
    [Tooltip("Gives up after this many inside corners (stops endless bouncing in a dead end).")]
    public int maxCorners = 64;
    [Tooltip("Points that bend less than this many degrees are merged.")]
    public float simplifyAngle = 2f;

    [Header("Tube")]
    public float radius = 0.01f;
    [Range(3, 32)] public int sides = 8;
    [Tooltip("How rounded the corners are. Above 1x the tube radius, the tube can clip " +
             "outside edges such as the top of a wall.")]
    public float bendRadius = 0.01f;
    [Range(1, 16)] public int bendSegments = 4;
    public bool capEnds = true;

    Mesh mesh;
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    MaterialPropertyBlock props;

    void OnValidate()
    {
        radius = Mathf.Max(0.0001f, radius);
        surfaceOffset = Mathf.Max(surfaceOffset, radius); // the tube must not sink into surfaces
        bendRadius = Mathf.Max(0f, bendRadius);
    }

    void Start()
    {
        if (startAnchor && endAnchor) Route();
    }

    [ContextMenu("Route")]
    public void Route()
    {
        Vector3 start = startAnchor.position + new Vector3(0, -.2f, 1.42f);
        List<Vector3> pts = BuildPath(start, startAnchor.up,
                                      endAnchor.position, endAnchor.up);
        BuildTube(pts);
    }

   

    void EnsureComponents()
    {
        // (Unity objects shouldn't be null-checked with ??, so this is spelled out.)
        if (!meshFilter && !TryGetComponent(out meshFilter)) meshFilter = gameObject.AddComponent<MeshFilter>();
        if (!meshRenderer && !TryGetComponent(out meshRenderer)) meshRenderer = gameObject.AddComponent<MeshRenderer>();
        if (!mesh)
        {
            mesh = new Mesh { name = "Wire Tube" };
            mesh.MarkDynamic();
            meshFilter.sharedMesh = mesh;
        }
    }

    // ================================================================ Routing

    /// <summary>Returns world-space points for the wire's centre line, already offset off the surfaces.</summary>
    public List<Vector3> BuildPath(Vector3 from, Vector3 fromNormal, Vector3 to, Vector3 toNormal)
    {
        var pts = new List<Vector3>();
        Vector3 p = from;                    // current position, on a surface
        Vector3 n = fromNormal.normalized;   // current surface normal
        float lip = surfaceOffset * 0.5f;    // how far past an edge we look for the next face

        pts.Add(p + n * surfaceOffset);

        bool reached = false;
        bool climbing = false;          // true while going up and over an obstacle
        Vector3 climbUp = Vector3.zero; // "up" while climbing = normal of the surface we climbed from
        int corners = 0;

        for (int i = 0; i < maxSteps; i++)
        {
            Vector3 toGoal = to - p;
            if (toGoal.magnitude <= stepSize) { reached = true; break; }

            Vector3 dir = Vector3.zero;
            if (climbing)
            {
                // Head straight up the obstacle, away from the surface we came from.
                dir = Vector3.ProjectOnPlane(climbUp, n);
                // Stop climbing once we're on top (surface faces "up" again) or stuck under a ceiling.
                if (dir.sqrMagnitude < 0.01f || Vector3.Dot(n, climbUp) > 0.7f) climbing = false;
            }
            if (!climbing)
            {
                // Direction toward the goal, flattened onto the current surface.
                dir = Vector3.ProjectOnPlane(toGoal, n);
                if (dir.sqrMagnitude < 1e-8f)
                {
                    // The goal is straight off this surface (e.g. on the ceiling directly above).
                    // Pick any direction along the surface. The walk will reach a wall and climb it.
                    dir = Vector3.ProjectOnPlane(Vector3.down, n);
                    if (dir.sqrMagnitude < 1e-8f) dir = Vector3.Cross(n, Vector3.forward);
                }
            }
            dir.Normalize();

            Vector3 origin = p + n * surfaceOffset;

            // 1) Inside corner: a surface blocks the way (floor -> wall, wall -> ceiling).
            if (Physics.Raycast(origin, dir, out RaycastHit wall, stepSize, surfaceMask))
            {
                Vector3 corner = wall.point - n * surfaceOffset;              // the real crease
                pts.Add(corner + (n + wall.normal) * surfaceOffset);          // sits off both faces

                // Is the goal on the far side of this wall? Then go up and over it,
                // instead of following "toward the goal", which would point straight back down.
                bool goalBehind = Vector3.Dot(to - wall.point, wall.normal) < -stepSize;
                if (goalBehind && !climbing) { climbing = true; climbUp = n; }
                else if (!goalBehind) climbing = false;

                p = wall.point;                                               // now on the new face
                n = wall.normal;

                // Bouncing between the same surfaces (e.g. the wall reaches the ceiling): give up.
                if (++corners > maxCorners)
                {
                    Debug.LogWarning($"{name}: wire is stuck near {p} (no way over this obstacle?).");
                    break;
                }
                continue;
            }

            // 2) The surface continues: follow it (handles slopes and curved meshes).
            Vector3 next = p + dir * stepSize;
            if (Physics.Raycast(next + n * stepSize, -n, out RaycastHit ground, stepSize * 2f, surfaceMask))
            {
                p = ground.point;
                n = ground.normal;
                pts.Add(p + n * surfaceOffset);
                continue;
            }

            // 3) Outside corner: we walked off an edge. Look back under the edge for the side face.
            Vector3 below = next - n * lip;
            if (Physics.Raycast(below, -dir, out RaycastHit side, stepSize, surfaceMask))
            {
                Vector3 edge = side.point + n * lip;
                pts.Add(edge + (n + side.normal) * surfaceOffset);
                p = side.point;
                n = side.normal;
                climbing = false;   // we've gone over the top; head for the goal again
                continue;
            }

            Debug.LogWarning($"{name}: wire lost the surface near {p}; stopping early.");
            break;
        }

        // Only join up to the end point if we actually got there. Otherwise the last
        // segment would be a straight line cutting through whatever stopped us.
        if (reached) pts.Add(to + toNormal.normalized * surfaceOffset);
        else Debug.LogWarning($"{name}: wire didn't reach the end point; drawing it as far as it got.");
        return Simplify(pts);
    }

    /// <summary>Removes points on straight runs so only bends and corners remain.</summary>
    List<Vector3> Simplify(List<Vector3> pts)
    {
        if (pts.Count < 3) return pts;
        var result = new List<Vector3> { pts[0] };
        for (int i = 1; i < pts.Count - 1; i++)
        {
            Vector3 a = pts[i] - result[result.Count - 1];
            Vector3 b = pts[i + 1] - pts[i];
            if (a.sqrMagnitude < 1e-10f) continue;
            if (Vector3.Angle(a, b) > simplifyAngle) result.Add(pts[i]);
        }
        result.Add(pts[pts.Count - 1]);
        return result;
    }

    // ================================================================ Tube mesh

    void BuildTube(List<Vector3> corners)
    {
        EnsureComponents();
        mesh.Clear();
        if (corners.Count < 2) return;

        List<Vector3> path = RoundCorners(corners);
        int count = path.Count;
        if (count < 2) return;

        // Tangent at each point: average of the incoming and outgoing directions.
        var tangents = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 inDir = i > 0 ? (path[i] - path[i - 1]).normalized : Vector3.zero;
            Vector3 outDir = i < count - 1 ? (path[i + 1] - path[i]).normalized : Vector3.zero;
            Vector3 t = inDir + outDir;
            tangents[i] = t.sqrMagnitude > 1e-8f ? t.normalized : (outDir != Vector3.zero ? outDir : inDir);
        }

        // First ring's orientation: any direction perpendicular to the tangent.
        Vector3 normal = Vector3.Cross(tangents[0], Vector3.up);
        if (normal.sqrMagnitude < 1e-4f) normal = Vector3.Cross(tangents[0], Vector3.right);
        normal.Normalize();

        int ring = sides + 1;   // one duplicate vertex per ring for the UV seam
        var verts = new List<Vector3>(count * ring + 2 * (ring + 1));
        var norms = new List<Vector3>(verts.Capacity);
        var uvs = new List<Vector2>(verts.Capacity);
        var tris = new List<int>((count - 1) * sides * 6 + 2 * sides * 3);

        float length = 0f;
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                // Parallel transport: rotate the previous frame by the change in tangent,
                // so the tube doesn't twist around corners.
                normal = Quaternion.FromToRotation(tangents[i - 1], tangents[i]) * normal;
                length += Vector3.Distance(path[i - 1], path[i]);
            }
            Vector3 binormal = Vector3.Cross(tangents[i], normal);

            for (int s = 0; s <= sides; s++)
            {
                float angle = s / (float)sides * Mathf.PI * 2f;
                Vector3 dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                verts.Add(transform.InverseTransformPoint(path[i] + dir * radius));
                norms.Add(transform.InverseTransformDirection(dir));
                uvs.Add(new Vector2(s / (float)sides, length / (2f * Mathf.PI * radius)));
            }
        }

        // Stitch neighbouring rings into quads (two triangles each), facing outward.
        for (int i = 0; i < count - 1; i++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = i * ring + s;
                int b = a + ring;
                tris.Add(a); tris.Add(a + 1); tris.Add(b);
                tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
            }
        }

        if (capEnds)
        {
            AddCap(verts, norms, uvs, tris, 0, path[0], -tangents[0], ring, flip: true);
            AddCap(verts, norms, uvs, tris, (count - 1) * ring, path[count - 1], tangents[count - 1], ring, flip: false);
        }

        mesh.indexFormat = verts.Count > 65000
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }

    /// <summary>Flat disc closing one end of the tube.</summary>
    void AddCap(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                int ringStart, Vector3 centerWorld, Vector3 facing, int ring, bool flip)
    {
        Vector3 n = transform.InverseTransformDirection(facing);
        int center = verts.Count;
        verts.Add(transform.InverseTransformPoint(centerWorld));
        norms.Add(n);
        uvs.Add(new Vector2(0.5f, 0.5f));

        int first = verts.Count;
        for (int s = 0; s < ring; s++)
        {
            verts.Add(verts[ringStart + s]);   // same positions as the tube's ring, but facing outward
            norms.Add(n);
            float a = s / (float)sides * Mathf.PI * 2f;
            uvs.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a)));
        }

        for (int s = 0; s < sides; s++)
        {
            if (flip) { tris.Add(center); tris.Add(first + s + 1); tris.Add(first + s); }
            else { tris.Add(center); tris.Add(first + s); tris.Add(first + s + 1); }
        }
    }

    /// <summary>Replaces each sharp corner with a short circular arc of radius bendRadius.</summary>
    List<Vector3> RoundCorners(List<Vector3> pts)
    {
        var result = new List<Vector3> { pts[0] };
        for (int i = 1; i < pts.Count - 1; i++)
        {
            Vector3 p = pts[i];
            Vector3 a = p - pts[i - 1];
            Vector3 b = pts[i + 1] - p;
            float lenA = a.magnitude, lenB = b.magnitude;
            if (lenA < 1e-5f || lenB < 1e-5f) continue;
            a /= lenA;
            b /= lenB;

            float turn = Vector3.Angle(a, b);   // degrees
            if (turn < 1f || turn > 170f || bendRadius <= 0f)
            {
                result.Add(p);
                continue;
            }

            // Where the arc starts/ends, measured back from the corner. Never use more than
            // half of either neighbouring segment, so arcs from adjacent corners don't overlap.
            float halfTan = Mathf.Tan(turn * 0.5f * Mathf.Deg2Rad);
            float d = Mathf.Min(bendRadius * halfTan, lenA * 0.5f, lenB * 0.5f);
            float r = d / halfTan;

            Vector3 arcStart = p - a * d;
            Vector3 axis = Vector3.Cross(a, b).normalized;
            Vector3 center = arcStart + Vector3.Cross(axis, a) * r;   // inside the turn

            for (int s = 0; s <= bendSegments; s++)
            {
                float t = s / (float)bendSegments;
                result.Add(center + Quaternion.AngleAxis(turn * t, axis) * (arcStart - center));
            }
        }

        Vector3 last = pts[pts.Count - 1];
        if ((last - result[result.Count - 1]).sqrMagnitude > 1e-10f) result.Add(last);
        return result;
    }
}