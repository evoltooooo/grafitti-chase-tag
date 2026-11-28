using UnityEngine;
using UnityEngine.AI;

public class AIEvaderDropPlanner
{
    private const float EdgeSearchDistance = 3.5f;
    private const float EdgeStep = 0.35f;
    private const float NavMeshSampleRadius = 0.2f;
    private const float LandingProbeHeight = 0.5f;
    private const float MinimumDropHeight = 0.75f;
    private const float ApproachInset = 0.55f;

    private static readonly float[] SearchAngles =
    {
        0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f
    };

    // Reused buffer: RaycastAll allocates a new array for every probe.
    private readonly RaycastHit[] landingHits = new RaycastHit[8];

    public bool TryFindDropCandidate(
        Vector3 currentPosition,
        Vector3 escapeDirection,
        Vector3 threatPosition,
        Transform selfTransform,
        LayerMask landingMask,
        float maximumDropHeight,
        out Vector3 approachPoint,
        out Vector3 landingPoint)
    {
        approachPoint = Vector3.zero;
        landingPoint = Vector3.zero;

        if (selfTransform == null ||
            maximumDropHeight <= MinimumDropHeight)
        {
            return false;
        }

        escapeDirection.y = 0f;

        if (escapeDirection.sqrMagnitude < 0.001f)
            escapeDirection = selfTransform.forward;

        escapeDirection.Normalize();

        float currentThreatDistance =
            Vector3.Distance(currentPosition, threatPosition);
        float bestCandidateScore = float.NegativeInfinity;
        bool foundCandidate = false;

        for (int angleIndex = 0;
             angleIndex < SearchAngles.Length;
             angleIndex++)
        {
            Vector3 direction =
                Quaternion.Euler(
                    0f,
                    SearchAngles[angleIndex],
                    0f) * escapeDirection;

            for (float distance = EdgeStep;
                 distance <= EdgeSearchDistance;
                 distance += EdgeStep)
            {
                Vector3 outsidePoint =
                    currentPosition + direction * distance;

                Vector3 sameHeightPoint = new Vector3(
                    outsidePoint.x,
                    currentPosition.y,
                    outsidePoint.z);

                // Continue while the point still belongs to the current
                // platform. A small radius avoids snapping back onto it.
                if (NavMesh.SamplePosition(
                        sameHeightPoint,
                        out NavMeshHit upperHit,
                        NavMeshSampleRadius,
                        NavMesh.AllAreas) &&
                    Mathf.Abs(upperHit.position.y - currentPosition.y) < 0.5f)
                {
                    continue;
                }

                Vector3 insidePoint =
                    outsidePoint - direction * ApproachInset;

                if (!NavMesh.SamplePosition(
                        insidePoint,
                        out NavMeshHit approachHit,
                        0.65f,
                        NavMesh.AllAreas))
                {
                    continue;
                }

                if (Mathf.Abs(
                        approachHit.position.y - currentPosition.y) > 0.5f)
                {
                    continue;
                }

                Vector3 rayOrigin =
                    outsidePoint + Vector3.up * LandingProbeHeight;

                int hitCount = Physics.RaycastNonAlloc(
                    rayOrigin,
                    Vector3.down,
                    landingHits,
                    maximumDropHeight + LandingProbeHeight,
                    landingMask,
                    QueryTriggerInteraction.Ignore);

                float nearestValidDistance = float.PositiveInfinity;
                Vector3 nearestValidLanding = Vector3.zero;
                bool foundLanding = false;

                for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
                {
                    RaycastHit hit = landingHits[hitIndex];

                    if (hit.transform == selfTransform ||
                        hit.transform.IsChildOf(selfTransform))
                    {
                        continue;
                    }

                    float dropHeight =
                        currentPosition.y - hit.point.y;

                    if (dropHeight < MinimumDropHeight ||
                        dropHeight > maximumDropHeight)
                    {
                        continue;
                    }

                    if (hit.distance < nearestValidDistance)
                    {
                        nearestValidDistance = hit.distance;
                        nearestValidLanding = hit.point;
                        foundLanding = true;
                    }
                }

                if (!foundLanding)
                    continue;

                float landingThreatDistance =
                    Vector3.Distance(nearestValidLanding, threatPosition);

                float escapeGain =
                    landingThreatDistance - currentThreatDistance;

                if (escapeGain < 0.5f)
                    continue;

                float approachCost = Vector3.Distance(
                    currentPosition,
                    approachHit.position);

                float candidateScore =
                    escapeGain - approachCost * 0.15f;

                if (candidateScore > bestCandidateScore)
                {
                    bestCandidateScore = candidateScore;
                    approachPoint = approachHit.position;
                    landingPoint = nearestValidLanding;
                    foundCandidate = true;
                }
            }
        }

        return foundCandidate;
    }
}
