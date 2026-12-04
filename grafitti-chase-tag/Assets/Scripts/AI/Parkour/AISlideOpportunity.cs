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
    private readonly CharacterMotor characterMotor;

    // Small upper probes detect an overhead obstacle. The lower probe uses
    // the actual reduced Slide capsule radius to validate the passage width.
    private const float ProbeSideOffset = 0.22f;
    private const float ProbeRadius = 0.09f;
    private const float SlideClearanceRadiusFactor = 1f;

    public AISlideOpportunity(
        float detectionDistance,
        float lowDetectionHeight,
        float highDetectionHeight,
        LayerMask obstacleMask,
        CharacterMotor characterMotor)
    {
        this.detectionDistance = Mathf.Max(0.1f, detectionDistance);
        this.lowDetectionHeight = Mathf.Max(0.01f, lowDetectionHeight);
        this.highDetectionHeight = Mathf.Max(
            this.lowDetectionHeight + 0.05f,
            highDetectionHeight);
        this.obstacleMask = obstacleMask;
        this.characterMotor = characterMotor;
    }

    public bool TryGetLowObstacleDistance(
        AIContext context,
        out float obstacleDistance)
    {
        return TryGetLowObstacleDistance(
            context,
            context != null ? context.Forward : Vector3.zero,
            out obstacleDistance);
    }

    public bool TryGetLowObstacleDistance(
        AIContext context,
        Vector3 preferredDirection,
        out float obstacleDistance)
    {
        obstacleDistance = float.PositiveInfinity;

        if (context == null)
            return false;

        Vector3 direction = preferredDirection;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
        {
            direction = context.Forward;
            direction.y = 0f;
        }

        if (direction.sqrMagnitude < 0.01f)
            return false;

        direction.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 basePosition = context.Position;

        Vector3 lowOrigin =
            basePosition + Vector3.up * lowDetectionHeight;

        // Validate the lower corridor using a sphere approximating the
        // reduced Slide collider. This is more reliable than three narrow
        // rays, which could reject a valid gap because they hit side supports
        // even when the actual Slide capsule fits through the center.
        float slideRadius = characterMotor != null
            ? characterMotor.SlideColliderWorldRadius
            : ProbeRadius;

        float clearanceRadius = Mathf.Max(
            ProbeRadius,
            slideRadius * SlideClearanceRadiusFactor);

        bool lowBlocked = Physics.SphereCast(
            lowOrigin,
            clearanceRadius,
            direction,
            out _,
            detectionDistance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);

        bool highBlocked = false;
        float nearestHighHit = float.PositiveInfinity;

        // Check the overhead obstruction across the center and both sides.
        for (int i = -1; i <= 1; i++)
        {
            Vector3 origin =
                basePosition + right * (i * ProbeSideOffset);

            Vector3 highOrigin =
                origin + Vector3.up * highDetectionHeight;

            if (Probe(highOrigin, direction, out RaycastHit highHit))
            {
                highBlocked = true;
                nearestHighHit = Mathf.Min(
                    nearestHighHit,
                    highHit.distance);
            }
        }

        // A Slide opportunity exists only when the lower capsule corridor
        // is clear and an overhead obstacle requires the low profile.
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
