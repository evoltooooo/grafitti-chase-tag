using UnityEngine;

/// <summary>
/// Detects a low-clearance obstacle that can potentially be traversed with Slide.
/// This is an opportunity detector only; the parkour action remains responsible
/// for validating and executing the actual Slide.
/// </summary>
public class AISlideOpportunity
{
    private readonly float detectionDistance;
    private readonly float lowDetectionHeight;
    private readonly float highDetectionHeight;
    private readonly LayerMask obstacleMask;

    // Multiple lateral probes make detection less sensitive to narrow gaps,
    // uneven obstacle geometry, and a single ray passing beside an obstacle.
    private const float ProbeSideOffset = 0.22f;
    private const float ProbeRadius = 0.09f;

    public AISlideOpportunity(
        float detectionDistance,
        float lowDetectionHeight,
        float highDetectionHeight,
        LayerMask obstacleMask)
    {
        this.detectionDistance = Mathf.Max(0.1f, detectionDistance);
        this.lowDetectionHeight = Mathf.Max(0.01f, lowDetectionHeight);
        this.highDetectionHeight = Mathf.Max(
            this.lowDetectionHeight + 0.05f,
            highDetectionHeight);
        this.obstacleMask = obstacleMask;
    }

    public bool TryGetLowObstacleDistance(
        AIContext context,
        out float obstacleDistance)
    {
        obstacleDistance = float.PositiveInfinity;

        if (context == null)
            return false;

        Vector3 direction = context.Forward;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
            return false;

        direction.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 basePosition = context.Position;

        bool lowBlocked = false;
        bool highBlocked = false;
        float nearestHighHit = float.PositiveInfinity;

        // Test center and both sides. A slide opportunity exists when the
        // upper body is blocked while the lower clearance remains available.
        for (int i = -1; i <= 1; i++)
        {
            Vector3 origin = basePosition + right * (i * ProbeSideOffset);
            Vector3 lowOrigin = origin + Vector3.up * lowDetectionHeight;
            Vector3 highOrigin = origin + Vector3.up * highDetectionHeight;

            lowBlocked |= Probe(lowOrigin, direction, out _);

            if (Probe(highOrigin, direction, out RaycastHit highHit))
            {
                highBlocked = true;
                nearestHighHit = Mathf.Min(nearestHighHit, highHit.distance);
            }

            Debug.DrawRay(lowOrigin, direction * detectionDistance,
                Color.green, 0f, false);
            Debug.DrawRay(highOrigin, direction * detectionDistance,
                Color.red, 0f, false);
        }

        // Require a clear lower corridor and an upper obstruction. If the
        // lower probes are blocked too, this is not a safe slide opportunity.
        if (lowBlocked || !highBlocked)
            return false;

        obstacleDistance = nearestHighHit;
        return true;
    }

    private bool Probe(
        Vector3 origin,
        Vector3 direction,
        out RaycastHit hit)
    {
        return Physics.SphereCast(
            origin,
            ProbeRadius,
            direction,
            out hit,
            detectionDistance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }
}
