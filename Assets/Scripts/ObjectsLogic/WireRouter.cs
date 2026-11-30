using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Routes a wire that hugs collider surfaces (floors, walls, ceilings, props)
/// from a start point to an end point, then draws it with a LineRenderer.
///
/// How it works: from the start, it steps toward the goal, always moving
/// *along* the current surface (the goal direction projected onto the surface plane).
/// Each step handles one of three cases:
///   1. Something blocks the way  -> inside corner (floor -> wall). Climb onto it.
///   2. Surface continues below   -> keep following it (also handles slopes and curves).
///   3. Surface disappears        -> outside corner (edge of a step or table). Wrap over the edge.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class WireRouter : MonoBehaviour
{
    [Header("Endpoints (each anchor's local up = the surface normal)")]
    public Transform startAnchor;
    public Transform endAnchor;

    [Header("Routing")]
    public LayerMask surfaceMask = ~0;
    [Tooltip("Distance per step. Smaller is more accurate but slower.")]
    public float stepSize = 0.05f;
    [Tooltip("How far the wire sits off the surface (about the wire radius).")]
    public float surfaceOffset = 0.01f;
    public int maxSteps = 10000;
    [Tooltip("Gives up after this many inside corners (stops endless bouncing in a dead end).")]
    public int maxCorners = 64;
    [Tooltip("Points that bend less than this many degrees are merged.")]
    public float simplifyAngle = 2f;

    LineRenderer line;

    void Awake() => line = GetComponent<LineRenderer>();

    void Start()
    {
        if (startAnchor && endAnchor) Route();
    }

    [ContextMenu("Route")]
    public void Route()
    {
        if (!line) line = GetComponent<LineRenderer>();
        List<Vector3> pts = BuildPath(startAnchor.position, startAnchor.up,
                                      endAnchor.position, endAnchor.up);
        line.useWorldSpace = true;
        line.positionCount = pts.Count;
        line.SetPositions(pts.ToArray());
    }

    /// <summary>Returns world-space points for the wire, already offset off the surfaces.</summary>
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
}