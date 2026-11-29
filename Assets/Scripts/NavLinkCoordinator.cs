using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

// The scene's NavMeshLinks are shared by every unit of the same NavMesh agent type, so no single unit may toggle them
// on its own. Each unit instead reports the jump distance it currently needs; links are kept enabled for the LARGEST
// distance reported within that agent type. Every unit still enforces its own personal limit on its own routes via
// TryFindBlockedLink. A NavMeshLink serves exactly one agentTypeID, so Humanoid (main Gurt) links and MiniGurt links are
// tracked and toggled independently.
public static class NavLinkCoordinator
{
    private const float CacheLifetime = 2f;
    private const float MatchRadius = 1.5f;

    private class Partition
    {
        public readonly Dictionary<Object, float> requirements = new Dictionary<Object, float>();
        public NavMeshLink[] linkCache = new NavMeshLink[0];
        public float cacheTime = float.NegativeInfinity;
        public float appliedDistance = -1f;
        public int version;
    }

    private static readonly Dictionary<int, Partition> partitions = new Dictionary<int, Partition>();
    private static readonly List<Object> deadOwners = new List<Object>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        partitions.Clear();
        deadOwners.Clear();
    }

    private static Partition GetPartition(int agentTypeID)
    {
        if (!partitions.TryGetValue(agentTypeID, out Partition partition))
        {
            partition = new Partition();
            partitions[agentTypeID] = partition;
        }
        return partition;
    }

    // Bumped whenever the set of enabled links / their directions actually changed for that agent type, so its units
    // know to re-plan.
    public static int GetVersion(int agentTypeID)
    {
        return partitions.TryGetValue(agentTypeID, out Partition partition) ? partition.version : 0;
    }

    // Reports the jump distance 'owner' (an agent of type agentTypeID) currently needs. Links are only re-evaluated when
    // that agent type's maximum changes, unless forceApply is set (use it when new links may have appeared, e.g. after
    // chunk generation).
    public static void SetRequirement(Object owner, int agentTypeID, float jumpDistance, bool forceApply = false)
    {
        if (owner == null) return;

        Partition partition = GetPartition(agentTypeID);
        partition.requirements[owner] = Mathf.Max(0f, jumpDistance);

        float max = GetMaxRequirement(partition);
        if (forceApply || !Mathf.Approximately(max, partition.appliedDistance)) ApplyToLinks(agentTypeID, partition, max);
    }

    // Re-filters every tracked agent type's links against its current maximum (e.g. after new links were generated).
    public static void ReapplyAll()
    {
        foreach (KeyValuePair<int, Partition> entry in partitions)
        {
            float max = GetMaxRequirement(entry.Value);
            if (max >= 0f) ApplyToLinks(entry.Key, entry.Value, max);
        }
    }

    public static void Release(Object owner)
    {
        // Reference check on purpose: a Unity object being destroyed compares equal to null but is still the dictionary key.
        if (Object.ReferenceEquals(owner, null)) return;

        foreach (KeyValuePair<int, Partition> entry in partitions)
        {
            Partition partition = entry.Value;
            if (!partition.requirements.Remove(owner)) continue;

            float max = GetMaxRequirement(partition);
            if (max < 0f)
            {
                partition.appliedDistance = -1f;
                continue;
            }

            if (!Mathf.Approximately(max, partition.appliedDistance)) ApplyToLinks(entry.Key, partition, max);
        }
    }

    private static float GetMaxRequirement(Partition partition)
    {
        deadOwners.Clear();
        float max = -1f;
        foreach (KeyValuePair<Object, float> entry in partition.requirements)
        {
            if (entry.Key == null) deadOwners.Add(entry.Key);
            else if (entry.Value > max) max = entry.Value;
        }

        foreach (Object dead in deadOwners) partition.requirements.Remove(dead);
        return max;
    }

    private static NavMeshLink[] FindLinksOfType(int agentTypeID)
    {
        NavMeshLink[] all = Object.FindObjectsByType<NavMeshLink>(FindObjectsInactive.Include);
        List<NavMeshLink> matching = new List<NavMeshLink>(all.Length);
        foreach (NavMeshLink link in all)
        {
            if (link.agentTypeID == agentTypeID) matching.Add(link);
        }
        return matching.ToArray();
    }

    private static void ApplyToLinks(int agentTypeID, Partition partition, float jumpDistance)
    {
        if (jumpDistance < 0f) return;
        partition.appliedDistance = jumpDistance;

        bool anyChanged = false;
        NavMeshLink[] links = FindLinksOfType(agentTypeID);
        partition.linkCache = links;
        partition.cacheTime = Time.time;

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

        if (anyChanged) partition.version++;
    }

    private static NavMeshLink[] GetCachedLinks(int agentTypeID)
    {
        Partition partition = GetPartition(agentTypeID);
        if (Time.time - partition.cacheTime >= CacheLifetime)
        {
            partition.cacheTime = Time.time;
            partition.linkCache = FindLinksOfType(agentTypeID);
        }
        return partition.linkCache;
    }

    // Links may be open for another unit's larger jump. Off-mesh link endpoints appear as consecutive path corners, so
    // this finds the first corner pair that crosses an enabled link of this agent type beyond 'personalLimit' (too wide,
    // or too tall to climb; drops are unlimited in depth). The returned index is the corner just before that link, i.e.
    // the ledge.
    public static bool TryFindBlockedLink(int agentTypeID, Vector3[] corners, float personalLimit, out int blockedIndex)
    {
        NavMeshLink[] links = GetCachedLinks(agentTypeID);
        float matchSqr = MatchRadius * MatchRadius;

        for (int i = 0; i + 1 < corners.Length; i++)
        {
            foreach (NavMeshLink link in links)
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

    // Directed crossings of enabled links of this agent type that are only usable above 'baseLimit': any direction of a
    // link wider than it, and the upward direction of a link taller than it.
    public static List<(Vector3 entry, Vector3 exit)> CollectCrossingsAbove(int agentTypeID, float baseLimit)
    {
        List<(Vector3 entry, Vector3 exit)> crossings = new List<(Vector3, Vector3)>();
        foreach (NavMeshLink link in GetCachedLinks(agentTypeID))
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
