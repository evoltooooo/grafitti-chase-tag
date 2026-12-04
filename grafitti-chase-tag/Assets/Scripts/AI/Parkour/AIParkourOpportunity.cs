using UnityEngine;
using UnityEngine.AI;

public class AIParkourOpportunity
{
    private static readonly float[] ScanAngles = { 0f, -20f, 20f, -40f, 40f };
    private readonly Collider[] landingOverlaps = new Collider[24];

    public bool TryFindVault(CharacterActionController actionController, out ParkourTarget target)
    {
        return actionController.TryFindParkourTarget(ParkourActionType.Vault, out target);
    }

    public bool TryFindEscapeVault(
        CharacterActionController actionController,
        Transform characterTransform,
        CharacterController characterController,
        Vector3 preferredDirection,
        Vector3 threatPosition,
        bool hasThreat,
        out ParkourTarget bestTarget)
    {
        bestTarget = default;
        if (actionController == null || characterTransform == null || characterController == null)
            return false;

        preferredDirection.y = 0f;
        if (preferredDirection.sqrMagnitude < 0.001f)
            preferredDirection = characterTransform.forward;
        preferredDirection.y = 0f;
        if (preferredDirection.sqrMagnitude < 0.001f)
            return false;
        preferredDirection.Normalize();

        float bestScore = float.NegativeInfinity;
        Vector3 currentPosition = characterTransform.position;
        float currentThreatDistance = hasThreat
            ? Vector3.Distance(currentPosition, threatPosition)
            : 0f;

        for (int i = 0; i < ScanAngles.Length; i++)
        {
            Vector3 direction = Quaternion.AngleAxis(ScanAngles[i], Vector3.up) * preferredDirection;
            if (!actionController.TryFindParkourTarget(ParkourActionType.Vault, direction, out ParkourTarget candidate))
                continue;

            Vector3 landingDirection = candidate.LandingPosition - currentPosition;
            landingDirection.y = 0f;
            if (landingDirection.sqrMagnitude < 1f)
                continue;

            float alignment = Vector3.Dot(landingDirection.normalized, preferredDirection);
            if (alignment < 0.55f)
                continue;

            if (!IsLandingSafe(candidate.LandingPosition, characterTransform,
                    characterController, out Vector3 sampledLanding))
                continue;

            float threatGain = 0f;
            if (hasThreat)
            {
                threatGain = Vector3.Distance(sampledLanding, threatPosition) - currentThreatDistance;

                // A Vault can be necessary to get through an obstacle even
                // when its landing point does not create a large immediate
                // distance gain. Reject only landings that move substantially
                // closer to the Chaser; the score still favors safer distance.
                if (threatGain < -0.5f)
                    continue;
            }

            float score = alignment * 2f + threatGain * 0.35f -
                Vector3.Distance(currentPosition, sampledLanding) * 0.05f;
            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = candidate;
                bestTarget.LandingPosition = sampledLanding;
            }
        }

        return bestTarget.IsValid;
    }

    private bool IsLandingSafe(
        Vector3 landingPosition,
        Transform characterTransform,
        CharacterController characterController,
        out Vector3 sampledLanding)
    {
        sampledLanding = Vector3.zero;
        if (!NavMesh.SamplePosition(landingPosition, out NavMeshHit navHit, 0.65f, NavMesh.AllAreas))
            return false;
        if (Mathf.Abs(navHit.position.y - landingPosition.y) > 0.45f)
            return false;

        float radius = Mathf.Max(0.1f, characterController.radius * 0.85f);
        float height = Mathf.Max(characterController.height, radius * 2f + 0.1f);
        Vector3 center = navHit.position + characterController.center;
        Vector3 bottom = center + Vector3.up * (-height * 0.5f + radius + 0.05f);
        Vector3 top = center + Vector3.up * (height * 0.5f - radius);

        int count = Physics.OverlapCapsuleNonAlloc(
            bottom, top, radius, landingOverlaps, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = landingOverlaps[i];
            if (hit == null)
                continue;
            Transform hitTransform = hit.transform;
            if (hitTransform == characterTransform || hitTransform.IsChildOf(characterTransform))
                continue;
            return false;
        }

        sampledLanding = navHit.position;
        return true;
    }

    public bool TryFindClimb(CharacterActionController actionController, out ParkourTarget target)
    {
        return actionController.TryFindParkourTarget(ParkourActionType.Climb, out target);
    }

    public bool TryFindTicTac(CharacterActionController actionController, out ParkourTarget target)
    {
        return actionController.TryFindParkourTarget(ParkourActionType.TicTac, out target);
    }
}
