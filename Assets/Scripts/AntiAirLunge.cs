using UnityEngine;
using UnityEngine.AI;

// Shared planning for the anti-air lunge used by main Gurt and Mini Gurts: finds a NavMesh landing point under the
// target (never the void) and checks the arc is not blocked by solid geometry.
public static class AntiAirLunge
{
    // The height term uses t^ApexBias, so the apex comes late (~61% of the way) and the lunge peaks near the target.
    private const float ApexBias = 1.4f;
    public static readonly float ApexTime = Mathf.Pow(0.5f, 1f / ApexBias);

    private const float MaxLandingDrop = 4f;
    private const float MaxLandingSnapDistance = 2.5f;
    private const float TargetChestHeight = 0.6f;
    private static readonly float[] ClearanceSamples = { 0.3f, 0.61f, 0.85f, 1f };
    private static readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    // Everything except Player / Enemy / Ignore Raycast. Triggers are always ignored by the queries below.
    public static int ObstacleMask => ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast");

    public static float SpeedMultiplier(float currentSpeed, float baseSpeed)
    {
        if (baseSpeed <= 0f || currentSpeed <= 0f) return 1f;
        return currentSpeed / baseSpeed;
    }

    // baseRecovery / speedMultiplier^power, never below minRecovery. At multiplier 1 the result is exactly baseRecovery
    // (the floor is capped at baseRecovery so a tiny base value isn't raised).
    public static float ScaledRecovery(float baseRecovery, float speedMultiplier, float power, float minRecovery)
    {
        if (baseRecovery <= 0f) return 0f;
        if (speedMultiplier <= 0f) speedMultiplier = 1f;
        float scaled = baseRecovery / Mathf.Pow(speedMultiplier, Mathf.Max(0f, power));
        return Mathf.Max(Mathf.Min(Mathf.Max(0f, minRecovery), baseRecovery), scaled);
    }

    // Eases the lunge clock so it moves quickly at take-off/landing and slowly around the apex (hang time).
    // hang = 0 is a linear clock; higher values linger longer at the peak. The curve is clamped to stay monotonic.
    public static float WarpTime(float t, float hang)
    {
        t = Mathf.Clamp01(t);
        float k = Mathf.Clamp(hang, 0f, 0.95f);
        return Mathf.Clamp01(t + k * Mathf.Sin(2f * Mathf.PI * t) / (2f * Mathf.PI));
    }

    // 'hang' only changes the timing along the arc, never its shape, so the planner's clearance checks stay valid.
    public static Vector3 Evaluate(Vector3 start, Vector3 landing, float peak, float t, float hang = 0f)
    {
        t = WarpTime(t, hang);
        Vector3 p = Vector3.Lerp(start, landing, t);
        float u = Mathf.Pow(t, ApexBias);
        p.y += 4f * peak * u * (1f - u);
        return p;
    }

    public static bool TryPlan(Vector3 start, Vector3 chestOffset, Vector3 targetPos, Vector3 targetVelocity, float leadTime,
        NavMeshQueryFilter filter, float minHeight, float maxHeight, Transform ownRoot, Transform targetRoot,
        out Vector3 landing, out float peak)
    {
        landing = start;
        peak = minHeight;

        Vector3 predicted = targetPos + new Vector3(targetVelocity.x, 0f, targetVelocity.z) * leadTime;

        if (!TryFindGround(predicted + Vector3.up * 0.5f, ownRoot, targetRoot, out Vector3 ground)) return false;
        if (!NavMesh.SamplePosition(ground, out NavMeshHit navHit, 1.5f, filter)) return false;

        Vector3 snap = navHit.position - predicted;
        snap.y = 0f;
        if (snap.magnitude > MaxLandingSnapDistance) return false;

        landing = navHit.position;
        float landingRise = landing.y - start.y;
        if (landingRise > maxHeight * 0.75f || landingRise < -MaxLandingDrop) return false;

        // Make the apex reach the target's chest height (clamped), whether Yo is grounded or hanging in the air.
        float targetRise = targetPos.y + TargetChestHeight - start.y;
        peak = Mathf.Clamp(Mathf.Max(targetRise, landingRise) - ApexTime * landingRise + 0.4f, minHeight, maxHeight);

        Vector3 previous = start + chestOffset;
        foreach (float t in ClearanceSamples)
        {
            Vector3 point = Evaluate(start, landing, peak, t) + chestOffset;
            if (SegmentBlocked(previous, point, ownRoot, targetRoot)) return false;
            previous = point;
        }
        return true;
    }

    private static bool IsIgnorable(Collider col, Transform ownRoot, Transform targetRoot)
    {
        Transform root = col.transform.root;
        return root == ownRoot || (targetRoot != null && root == targetRoot);
    }

    // Linecast first; if it only hit the lunger or the target (e.g. on a non-excluded layer), look behind it.
    private static bool SegmentBlocked(Vector3 from, Vector3 to, Transform ownRoot, Transform targetRoot)
    {
        int mask = ObstacleMask;
        if (!Physics.Linecast(from, to, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore)) return false;
        if (!IsIgnorable(hit.collider, ownRoot, targetRoot)) return true;

        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.001f) return false;
        int count = Physics.RaycastNonAlloc(from, dir / dist, hitBuffer, dist, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IsIgnorable(hitBuffer[i].collider, ownRoot, targetRoot)) return true;
        }
        return false;
    }

    private static bool TryFindGround(Vector3 origin, Transform ownRoot, Transform targetRoot, out Vector3 ground)
    {
        ground = default;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hitBuffer, 60f, ObstacleMask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (IsIgnorable(hitBuffer[i].collider, ownRoot, targetRoot)) continue;
            if (hitBuffer[i].distance < best)
            {
                best = hitBuffer[i].distance;
                ground = hitBuffer[i].point;
                found = true;
            }
        }
        return found;
    }
}
