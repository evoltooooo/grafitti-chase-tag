using UnityEngine;

public class VaultDetector : MonoBehaviour
{
    [SerializeField] private ParkourEnvironmentDetector environmentDetector;
    [SerializeField] private LayerMask groundLayers;

    private void Awake()
    {
        if (environmentDetector == null)
            environmentDetector = GetComponent<ParkourEnvironmentDetector>();
    }

    // Existing player behavior remains based on the current character facing.
    public bool TryDetect(ParkourActionData actionData, LayerMask vaultObstacleLayers, out ParkourTarget target)
    {
        Vector3 forward = environmentDetector != null
            ? environmentDetector.GetHorizontalForward()
            : transform.forward;
        return TryDetect(actionData, vaultObstacleLayers, forward, out target);
    }

    // AI can query a route direction before rotating the character toward it.
    public bool TryDetect(
        ParkourActionData actionData,
        LayerMask vaultObstacleLayers,
        Vector3 requestedForward,
        out ParkourTarget target)
    {
        target = default;
        if (actionData == null || environmentDetector == null)
            return false;

        Vector3 forward = requestedForward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            return false;
        forward.Normalize();

        Vector3 characterOrigin = transform.position + Vector3.up * 0.5f;

        // Start the cast behind the character so an obstacle that is already
        // very close (or slightly overlapping the original cast volume) is
        // still detected. The extra cast distance compensates for this offset,
        // preserving maxTriggerDistance as the range measured from the
        // character rather than from the shifted cast origin.
        float backwardOffset =
            actionData.detectionRadius +
            actionData.detectionCastBackOffset +
            0.05f;

        Vector3 castOrigin = characterOrigin - forward * backwardOffset;
        float castDistance = actionData.maxTriggerDistance + backwardOffset;

        if (!environmentDetector.TryDetectObstacle(
                castOrigin, actionData.detectionRadius, forward,
                castDistance, vaultObstacleLayers,
                out RaycastHit obstacleHit))
            return false;

        // Do not accept an obstacle that is entirely behind the character.
        // A small negative tolerance allows a character already touching or
        // slightly overlapping the front face to perform the Vault.
        float obstacleContactDistance = Vector3.Dot(
            obstacleHit.point - characterOrigin, forward);

        if (obstacleContactDistance < -actionData.detectionRadius ||
            obstacleContactDistance > actionData.maxTriggerDistance)
            return false;

        // Probe just inside the obstacle footprint so a ray starting on its
        // front face does not miss a thin top edge.
        Vector3 topProbe = obstacleHit.point +
            forward * Mathf.Min(0.12f, actionData.detectionRadius * 0.25f);

        if (!environmentDetector.TryDetectTopSurface(
                topProbe, actionData.maxObstacleHeight,
                actionData.maxObstacleHeight + 1f,
                vaultObstacleLayers, out RaycastHit topHit))
            return false;

        float obstacleHeight = topHit.point.y - transform.position.y;
        if (!environmentDetector.IsHeightValid(obstacleHeight, actionData))
            return false;

        Bounds bounds = obstacleHit.collider.bounds;
        float projectedHalfDepth =
            Mathf.Abs(forward.x) * bounds.extents.x +
            Mathf.Abs(forward.z) * bounds.extents.z;
        float obstacleCenterDistance = Vector3.Dot(
            bounds.center - transform.position, forward);
        float farEdgeDistance = obstacleCenterDistance + projectedHalfDepth;

        Vector3 landingOrigin = transform.position +
            forward * (farEdgeDistance + actionData.landingDistance);
        landingOrigin.y = topHit.point.y;

        if (!environmentDetector.TryDetectLanding(
                landingOrigin, 1.5f, 3f, groundLayers,
                out RaycastHit landingHit))
            return false;

        target = new ParkourTarget(
            ParkourActionType.Vault,
            transform.position,
            landingHit.point,
            topHit.point,
            Vector3.zero,
            obstacleHit.normal,
            Quaternion.LookRotation(forward, Vector3.up),
            obstacleHeight,
            Mathf.Max(0f, obstacleContactDistance));
        return true;
    }
}
