using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Trigger volume designers can place on bridges, climbs, or arenas to softly suggest
/// yaw angles, clamp pitch/boom distance, or suppress automatic lateral rotation while still
/// permitting full manual override on Mouse and Gamepads.
/// </summary>
[RequireComponent(typeof(Collider))]
public class CameraHintVolume : MonoBehaviour
{
    public struct HintSample
    {
        public bool hasActiveHint;
        public float totalWeight;

        public bool hasYawBias;
        public float targetYaw;
        public float yawBiasStrength;

        public bool clampPitch;
        public float minPitch;
        public float maxPitch;

        public bool clampDistance;
        public float minDistance;
        public float maxDistance;

        public bool disableAutoFollow;

        public bool overrideShoulderSide;
        public float shoulderSideMultiplier;
    }

    private static readonly List<CameraHintVolume> ActiveVolumes = new List<CameraHintVolume>(16);

    [Header("Volume Blending")]
    [Tooltip("Higher priority overrides lower priority when volumes overlap.")]
    public int priority = 0;

    [Tooltip("Distance inward from the volume boundary over which the hint smoothly fades from 0 to 1.")]
    [Min(0.05f)] public float blendFeatherDistance = 2.0f;

    [Header("Soft Yaw Guidance")]
    public bool biasYaw = false;
    [Tooltip("When enabled, targetYaw automatically uses this volume's forward direction (+Z).")]
    public bool useVolumeForwardAsYaw = true;
    public float manualTargetYaw = 0f;
    [Range(0f, 1.5f)] public float yawBiasStrength = 0.65f;

    [Header("Pitch Clamps")]
    public bool clampPitch = false;
    [Range(-45f, 80f)] public float minPitch = -20f;
    [Range(-45f, 80f)] public float maxPitch = 65f;

    [Header("Boom Distance Clamps")]
    public bool clampDistance = false;
    [Min(1.5f)] public float minDistance = 3.5f;
    [Min(2.0f)] public float maxDistance = 12.5f;

    [Header("Auto-Follow & Shoulder")]
    public bool disableAutoFollow = false;
    public bool overrideShoulderSide = false;
    [Range(-1f, 1f)] public float shoulderSideMultiplier = 1f;

    private Collider volumeCollider;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveVolumes.Clear();
    }

    private void Awake()
    {
        EnsureTriggerCollider();
    }

    private void Reset()
    {
        EnsureTriggerCollider();
    }

    private void OnValidate()
    {
        EnsureTriggerCollider();
        if (maxPitch < minPitch) maxPitch = minPitch;
        if (maxDistance < minDistance) maxDistance = minDistance;
    }

    private void OnEnable()
    {
        EnsureTriggerCollider();
        if (!ActiveVolumes.Contains(this))
        {
            ActiveVolumes.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveVolumes.Remove(this);
    }

    private void EnsureTriggerCollider()
    {
        if (volumeCollider == null) volumeCollider = GetComponent<Collider>();
        if (volumeCollider != null && !volumeCollider.isTrigger)
        {
            volumeCollider.isTrigger = true;
        }
    }

    public float GetResolvedTargetYaw()
    {
        if (!useVolumeForwardAsYaw) return manualTargetYaw;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.0001f) return manualTargetYaw;
        return Quaternion.LookRotation(fwd.normalized, Vector3.up).eulerAngles.y;
    }

    /// <summary>
    /// Evaluates smooth weight [0..1] for worldPos based on collider containment and boundary feathering.
    /// </summary>
    public float ComputeWeight(Vector3 worldPos)
    {
        if (!enabled || !gameObject.activeInHierarchy || volumeCollider == null || !volumeCollider.enabled)
            return 0f;

        Bounds b = volumeCollider.bounds;
        if (!b.Contains(worldPos))
        {
            // Slightly outside bounds? Quick exit using closest point distance.
            Vector3 closest = volumeCollider.ClosestPoint(worldPos);
            float distOut = Vector3.Distance(worldPos, closest);
            if (distOut > 0.001f) return 0f;
        }

        // Compute inward distance from collider faces using an expanded bounding check + ClosestPoint fallback.
        Vector3 closestSurfacePoint;
        if (volumeCollider is BoxCollider box)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos) - box.center;
            Vector3 half = box.size * 0.5f;
            Vector3 absDelta = new Vector3(
                half.x - Mathf.Abs(local.x),
                half.y - Mathf.Abs(local.y),
                half.z - Mathf.Abs(local.z));

            if (absDelta.x < 0f || absDelta.y < 0f || absDelta.z < 0f)
                return 0f;

            Vector3 lossy = transform.lossyScale;
            float worldEdgeDist = Mathf.Min(
                absDelta.x * Mathf.Abs(lossy.x),
                Mathf.Min(absDelta.y * Mathf.Abs(lossy.y), absDelta.z * Mathf.Abs(lossy.z)));

            float t = Mathf.Clamp01(worldEdgeDist / Mathf.Max(0.05f, blendFeatherDistance));
            return t * t * (3f - 2f * t);
        }
        else if (volumeCollider is SphereCollider sphere)
        {
            float maxScale = Mathf.Max(Mathf.Abs(transform.lossyScale.x),
                Mathf.Max(Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z)));
            float radius = sphere.radius * maxScale;
            Vector3 center = transform.TransformPoint(sphere.center);
            float dist = Vector3.Distance(worldPos, center);
            if (dist > radius) return 0f;
            float t = Mathf.Clamp01((radius - dist) / Mathf.Max(0.05f, blendFeatherDistance));
            return t * t * (3f - 2f * t);
        }
        else
        {
            closestSurfacePoint = volumeCollider.ClosestPoint(worldPos);
            if ((closestSurfacePoint - worldPos).sqrMagnitude > 0.0004f)
                return 0f;

            // Approximate interior blend for Capsule/Mesh trigger using Bounds edge distance.
            float edgeDist = Mathf.Min(
                Mathf.Min(worldPos.x - b.min.x, b.max.x - worldPos.x),
                Mathf.Min(
                    Mathf.Min(worldPos.y - b.min.y, b.max.y - worldPos.y),
                    Mathf.Min(worldPos.z - b.min.z, b.max.z - worldPos.z)));
            float t = Mathf.Clamp01(edgeDist / Mathf.Max(0.05f, blendFeatherDistance));
            return t * t * (3f - 2f * t);
        }
    }

    public static void EvaluateAtPoint(Vector3 worldPos, out HintSample result)
    {
        result = default;
        if (ActiveVolumes.Count == 0) return;

        int highestPriority = int.MinValue;
        float bestWeight = 0f;
        CameraHintVolume primary = null;

        float yawWeightSum = 0f;
        Vector2 yawVecSum = Vector2.zero;
        float yawStrengthAccum = 0f;

        float minPitchAccum = 0f, maxPitchAccum = 0f, pitchWeightSum = 0f;
        float minDistAccum = 0f, maxDistAccum = 0f, distWeightSum = 0f;
        float shoulderAccum = 0f, shoulderWeightSum = 0f;

        for (int i = ActiveVolumes.Count - 1; i >= 0; i--)
        {
            CameraHintVolume v = ActiveVolumes[i];
            if (v == null)
            {
                ActiveVolumes.RemoveAt(i);
                continue;
            }

            float w = v.ComputeWeight(worldPos);
            if (w <= 0.0001f) continue;

            result.hasActiveHint = true;
            if (v.priority > highestPriority || (v.priority == highestPriority && w > bestWeight))
            {
                highestPriority = v.priority;
                bestWeight = w;
                primary = v;
            }

            result.totalWeight = Mathf.Max(result.totalWeight, w);

            if (v.disableAutoFollow && w > 0.05f)
            {
                result.disableAutoFollow = true;
            }

            if (v.biasYaw)
            {
                float rad = v.GetResolvedTargetYaw() * Mathf.Deg2Rad;
                yawVecSum += new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * w;
                yawStrengthAccum += v.yawBiasStrength * w;
                yawWeightSum += w;
            }

            if (v.clampPitch)
            {
                minPitchAccum += v.minPitch * w;
                maxPitchAccum += v.maxPitch * w;
                pitchWeightSum += w;
            }

            if (v.clampDistance)
            {
                minDistAccum += v.minDistance * w;
                maxDistAccum += v.maxDistance * w;
                distWeightSum += w;
            }

            if (v.overrideShoulderSide)
            {
                shoulderAccum += v.shoulderSideMultiplier * w;
                shoulderWeightSum += w;
            }
        }

        if (!result.hasActiveHint || primary == null) return;

        if (yawWeightSum > 0.0001f && yawVecSum.sqrMagnitude > 0.0001f)
        {
            result.hasYawBias = true;
            result.targetYaw = Mathf.Atan2(yawVecSum.x, yawVecSum.y) * Mathf.Rad2Deg;
            result.yawBiasStrength = (yawStrengthAccum / yawWeightSum) * Mathf.Clamp01(yawWeightSum);
        }

        if (pitchWeightSum > 0.0001f)
        {
            result.clampPitch = true;
            result.minPitch = minPitchAccum / pitchWeightSum;
            result.maxPitch = maxPitchAccum / pitchWeightSum;
        }

        if (distWeightSum > 0.0001f)
        {
            result.clampDistance = true;
            result.minDistance = minDistAccum / distWeightSum;
            result.maxDistance = maxDistAccum / distWeightSum;
        }

        if (shoulderWeightSum > 0.0001f)
        {
            result.overrideShoulderSide = true;
            result.shoulderSideMultiplier = shoulderAccum / shoulderWeightSum;
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        Gizmos.color = new Color(0.18f, 0.78f, 1f, 0.16f);
        if (col is BoxCollider box)
        {
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(box.center), transform.rotation, transform.lossyScale);
            Gizmos.DrawCube(Vector3.zero, box.size);
            Gizmos.color = new Color(0.18f, 0.78f, 1f, 0.75f);
            Gizmos.DrawWireCube(Vector3.zero, box.size);
            Gizmos.matrix = old;
        }
        else if (col is SphereCollider sphere)
        {
            float maxScale = Mathf.Max(Mathf.Abs(transform.lossyScale.x),
                Mathf.Max(Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z)));
            Vector3 center = transform.TransformPoint(sphere.center);
            Gizmos.DrawSphere(center, sphere.radius * maxScale);
            Gizmos.color = new Color(0.18f, 0.78f, 1f, 0.75f);
            Gizmos.DrawWireSphere(center, sphere.radius * maxScale);
        }

        if (biasYaw)
        {
            Vector3 pos = col.bounds.center;
            Vector3 dir = Quaternion.Euler(0f, GetResolvedTargetYaw(), 0f) * Vector3.forward;
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(pos, dir * 2.2f);
            Gizmos.DrawSphere(pos + dir * 2.2f, 0.14f);
        }
    }
#endif
}
