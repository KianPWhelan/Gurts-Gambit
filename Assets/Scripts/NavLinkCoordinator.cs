using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;

// The scene's NavMeshLinks are shared by main Gurt and every Mini Gurt, so no single unit may toggle them on its own.
// Each unit instead reports the jump distance it currently needs; links are kept enabled for the LARGEST reported
// distance. Every unit still enforces its own personal limit on its own routes via TryFindBlockedLink.
public static class NavLinkCoordinator
{
    private const float CacheLifetime = 2f;
    private const float MatchRadius = 1.5f;

    private static readonly Dictionary<Object, float> requirements = new Dictionary<Object, float>();
    private static readonly List<Object> deadOwners = new List<Object>();
    private static NavMeshLink[] linkCache = new NavMeshLink[0];
    private static float cacheTime = float.NegativeInfinity;
    private static float appliedDistance = -1f;

    // Bumped whenever the set of enabled links / their directions actually changed, so units know to re-plan.
    public static int Version { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        requirements.Clear();
        deadOwners.Clear();
        linkCache = new NavMeshLink[0];
        cacheTime = float.NegativeInfinity;
        appliedDistance = -1f;
        Version = 0;
    }

    // Reports the jump distance 'owner' currently needs. Links are only re-evaluated when the overall maximum changes,
    // unless forceApply is set (use it when new links may have appeared, e.g. after chunk generation).
    public static void SetRequirement(Object owner, float jumpDistance, bool forceApply = false)
    {
        if (owner == null) return;
        requirements[owner] = Mathf.Max(0f, jumpDistance);

        float max = GetMaxRequirement();
        if (forceApply || !Mathf.Approximately(max, appliedDistance)) ApplyToLinks(max);
    }

    public static void Release(Object owner)
    {
        // Reference check on purpose: a Unity object being destroyed compares equal to null but is still the dictionary key.
        if (Object.ReferenceEquals(owner, null) || !requirements.Remove(owner)) return;

        float max = GetMaxRequirement();
        if (max < 0f)
        {
            appliedDistance = -1f;
            return;
        }

        if (!Mathf.Approximately(max, appliedDistance)) ApplyToLinks(max);
    }

    private static float GetMaxRequirement()
    {
        deadOwners.Clear();
        float max = -1f;
        foreach (KeyValuePair<Object, float> entry in requirements)
        {
            if (entry.Key == null) deadOwners.Add(entry.Key);
            else if (entry.Value > max) max = entry.Value;
        }

        foreach (Object dead in deadOwners) requirements.Remove(dead);
        return max;
    }

    private static void ApplyToLinks(float jumpDistance)
    {
        if (jumpDistance < 0f) return;
        appliedDistance = jumpDistance;

        bool anyChanged = false;
        NavMeshLink[] links = Object.FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include);
        linkCache = links;
        cacheTime = Time.time;

        foreach (NavMeshLink link in links)
        {
            // startPoint/endPoint are local to the link transform, so compare in world space.
            Vector3 startWorld = link.transform.TransformPoint(link.startPoint);
            Vector3 endWorld = link.transform.TransformPoint(link.endPoint);
            float horizontalDistance = Vector2.Distance(
                new Vector2(startWorld.x, startWorld.z),
                new Vector2(endWorld.x, endWorld.z));

            // No flying squirrels: over-wide links are disabled outright.
            if (horizontalDistance > jumpDistance)
            {
                if (link.enabled)
                {
                    link.enabled = false;
                    anyChanged = true;
                }
                continue;
            }

            // Keep startPoint on the higher ledge so a one-way link always travels downward.
            if (endWorld.y > startWorld.y)
            {
                (link.startPoint, link.endPoint) = (link.endPoint, link.startPoint);
                anyChanged = true;
            }

            float absHeight = Mathf.Abs(startWorld.y - endWorld.y);
            // Too tall to climb: keep it as a one-way drop. Otherwise allow travel in both directions.
            bool canJumpUp = absHeight <= jumpDistance;
            if (link.bidirectional != canJumpUp)
            {
                link.bidirectional = canJumpUp;
                anyChanged = true;
            }

            if (!link.enabled)
            {
                link.enabled = true;
                anyChanged = true;
            }
        }

        if (anyChanged) Version++;
    }

    private static void RefreshCacheIfStale()
    {
        if (Time.time - cacheTime < CacheLifetime) return;
        cacheTime = Time.time;
        linkCache = Object.FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include);
    }

    // Links may be open for another unit's larger jump. Off-mesh link endpoints appear as consecutive path corners, so
    // this finds the first corner pair that crosses an enabled link beyond 'personalLimit' (too wide, or too tall to
    // climb; drops are unlimited in depth). The returned index is the corner just before that link, i.e. the ledge.
    public static bool TryFindBlockedLink(Vector3[] corners, float personalLimit, out int blockedIndex)
    {
        RefreshCacheIfStale();
        float matchSqr = MatchRadius * MatchRadius;

        for (int i = 0; i + 1 < corners.Length; i++)
        {
            foreach (NavMeshLink link in linkCache)
            {
                if (link == null || !link.isActiveAndEnabled) continue;

                Vector3 a = link.transform.TransformPoint(link.startPoint);
                Vector3 b = link.transform.TransformPoint(link.endPoint);
                bool forward = (corners[i] - a).sqrMagnitude <= matchSqr && (corners[i + 1] - b).sqrMagnitude <= matchSqr;
                bool reverse = !forward && (corners[i] - b).sqrMagnitude <= matchSqr && (corners[i + 1] - a).sqrMagnitude <= matchSqr;
                if (!forward && !reverse) continue;

                Vector3 from = forward ? a : b;
                Vector3 to = forward ? b : a;
                float horizontal = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                float rise = to.y - from.y;
                if (horizontal > personalLimit || rise > personalLimit)
                {
                    blockedIndex = i;
                    return true;
                }
            }
        }

        blockedIndex = -1;
        return false;
    }

    // Directed crossings of enabled links that are only usable above 'baseLimit': any direction of a link wider than it,
    // and the upward direction of a link taller than it.
    public static List<(Vector3 entry, Vector3 exit)> CollectCrossingsAbove(float baseLimit)
    {
        RefreshCacheIfStale();
        List<(Vector3 entry, Vector3 exit)> crossings = new List<(Vector3, Vector3)>();
        foreach (NavMeshLink link in linkCache)
        {
            if (link == null || !link.isActiveAndEnabled) continue;

            Vector3 a = link.transform.TransformPoint(link.startPoint);
            Vector3 b = link.transform.TransformPoint(link.endPoint);
            float horizontal = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            if (horizontal > baseLimit)
            {
                crossings.Add((a, b));
                crossings.Add((b, a));
            }
            else if (Mathf.Abs(a.y - b.y) > baseLimit)
            {
                crossings.Add(a.y < b.y ? (a, b) : (b, a));
            }
        }
        return crossings;
    }

    public static bool PathUsesAnyCrossing(Vector3[] corners, List<(Vector3 entry, Vector3 exit)> crossings)
    {
        for (int i = 0; i + 1 < corners.Length; i++)
        {
            foreach ((Vector3 entry, Vector3 exit) in crossings)
            {
                if (Vector3.Distance(corners[i], entry) <= MatchRadius &&
                    Vector3.Distance(corners[i + 1], exit) <= MatchRadius) return true;
            }
        }
        return false;
    }
}
