using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class AIEvaderDestination
{
    private const float MinimumCandidateDistance = 2f;
    private const float MinimumEdgeClearance = 1.25f;
    private const float PreferredEdgeClearance = 4f;
    private const float MaximumVerticalSampleOffset = 1.5f;

    // Eight directions are evaluated per decision. The angular offset and
    // radius change each time, preventing the Evader from repeating the same
    // small set of boundary-following routes.
    private const int CandidateCount = 8;
    private const float MinimumRoamRadius = 7f;
    private const float MaximumRoamRadius = 13f;
    private const float MinimumEscapeRadius = 5f;
    private const float MaximumEscapeRadius = 9f;

    private readonly NavMeshPath candidatePath = new NavMeshPath();
    private readonly System.Random random = new System.Random();

    // Destinations that previously caused a genuine movement stall are
    // temporarily excluded from future candidate selection.
    private const float FailedDestinationAvoidanceRadius = 3.5f;
    private const float FailedDestinationMemoryDuration = 7f;
    private const int MaximumRememberedFailedDestinations = 6;

    private readonly List<FailedDestination> failedDestinations =
        new List<FailedDestination>();

    private struct FailedDestination
    {
        public Vector3 Position;
        public float ExpiryTime;

        public FailedDestination(Vector3 position, float expiryTime)
        {
            Position = position;
            ExpiryTime = expiryTime;
        }
    }

    public void RegisterFailedDestination(Vector3 position)
    {
        CleanupFailedDestinations();

        // Refresh an existing nearby entry instead of filling the list
        // with repeated failures at almost the same location.
        for (int i = 0; i < failedDestinations.Count; i++)
        {
            if (GetHorizontalDistance(
                    failedDestinations[i].Position,
                    position) <= FailedDestinationAvoidanceRadius)
            {
                failedDestinations[i] = new FailedDestination(
                    position,
                    Time.time + FailedDestinationMemoryDuration);
                return;
            }
        }

        if (failedDestinations.Count >= MaximumRememberedFailedDestinations)
            failedDestinations.RemoveAt(0);

        failedDestinations.Add(new FailedDestination(
            position,
            Time.time + FailedDestinationMemoryDuration));

    }

    private void CleanupFailedDestinations()
    {
        for (int i = failedDestinations.Count - 1; i >= 0; i--)
        {
            if (Time.time >= failedDestinations[i].ExpiryTime)
                failedDestinations.RemoveAt(i);
        }
    }

    private bool IsNearFailedDestination(Vector3 candidate)
    {
        for (int i = 0; i < failedDestinations.Count; i++)
        {
            if (GetHorizontalDistance(
                    candidate,
                    failedDestinations[i].Position) <=
                FailedDestinationAvoidanceRadius)
            {
                return true;
            }
        }

        return false;
    }

    private float NextFloat(float minimum, float maximum)
    {
        return minimum + (float)random.NextDouble() * (maximum - minimum);
    }

    public bool TryCalculate(
        AIContext context,
        Vector3 threatPosition,
        out Vector3 bestDestination)
    {
        bestDestination = context.Position;
        CleanupFailedDestinations();

        if (!TrySampleExpectedFloor(
                context.Position,
                1f,
                out NavMeshHit startHit))
        {
            return false;
        }

        bool hasThreatInformation =
            context.OpponentVisible ||
            !float.IsInfinity(context.TimeSinceOpponentSeen);

        Vector3 preferredDirection;

        if (hasThreatInformation)
        {
            preferredDirection = context.Position - threatPosition;
            preferredDirection.y = 0f;
        }
        else
        {
            // With no opponent information, roam instead of continually
            // travelling forward along the same NavMesh boundary.
            preferredDirection =
                Quaternion.Euler(0f, NextFloat(0f, 360f), 0f) *
                Vector3.forward;
        }

        if (preferredDirection.sqrMagnitude < 0.001f)
            preferredDirection = context.Forward;

        preferredDirection.y = 0f;

        if (preferredDirection.sqrMagnitude < 0.001f)
            preferredDirection = Vector3.forward;

        preferredDirection.Normalize();

        float angularOffset = NextFloat(-22.5f, 22.5f);
        float currentThreatDistance =
            Vector3.Distance(context.Position, threatPosition);

        float bestScore = float.NegativeInfinity;
        bool foundCandidate = false;

        // Failed destinations are discouraged, not made permanently
        // impossible. If every other candidate is unavailable, the least
        // bad reachable fallback is still better than leaving the Evader
        // without a destination.
        float bestFallbackScore = float.NegativeInfinity;
        Vector3 bestFallbackDestination = context.Position;
        bool foundFallbackCandidate = false;

        for (int i = 0; i < CandidateCount; i++)
        {
            float angle = angularOffset + i * (360f / CandidateCount);
            Vector3 direction =
                Quaternion.Euler(0f, angle, 0f) * preferredDirection;

            float radius = hasThreatInformation
                ? NextFloat(MinimumEscapeRadius, MaximumEscapeRadius)
                : NextFloat(MinimumRoamRadius, MaximumRoamRadius);

            Vector3 requestedCandidate =
                context.Position + direction * radius;

            if (!TrySampleExpectedFloor(
                    requestedCandidate,
                    1.75f,
                    out NavMeshHit candidateHit))
            {
                continue;
            }

            if (GetHorizontalDistance(
                    startHit.position,
                    candidateHit.position) < MinimumCandidateDistance)
            {
                continue;
            }

            bool isPreviouslyFailedDestination =
                IsNearFailedDestination(candidateHit.position);

            candidatePath.ClearCorners();

            bool pathCalculated = NavMesh.CalculatePath(
                startHit.position,
                candidateHit.position,
                NavMesh.AllAreas,
                candidatePath);

            if (!pathCalculated ||
                candidatePath.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            Vector3[] corners = candidatePath.corners;

            if (corners == null || corners.Length < 2)
                continue;

            float pathLength = GetPathLength(corners);
            float threatDistance = GetHorizontalDistance(
                candidateHit.position,
                threatPosition);

            // Evaluate the route the motor must actually follow, not only its
            // endpoint. A good endpoint can still have an opening segment
            // that moves directly toward the Chaser.
            float routeMinimumThreatDistance =
                hasThreatInformation
                    ? GetMinimumRouteThreatDistance(corners, threatPosition)
                    : 0f;

            Vector3 firstTravelDirection = corners[1] - corners[0];
            firstTravelDirection.y = 0f;
            Vector3 awayFromThreat = preferredDirection;
            float firstSegmentAlignment = 0f;

            if (hasThreatInformation &&
                firstTravelDirection.sqrMagnitude > 0.001f)
            {
                firstSegmentAlignment = Vector3.Dot(
                    awayFromThreat,
                    firstTravelDirection.normalized);
            }

            // Prefer routes with room around them rather than destinations
            // immediately beside the NavMesh boundary.
            float edgeClearance = PreferredEdgeClearance;

            if (NavMesh.FindClosestEdge(
                    candidateHit.position,
                    out NavMeshHit edgeHit,
                    NavMesh.AllAreas))
            {
                edgeClearance = edgeHit.distance;
            }

            float edgeScore = Mathf.Min(
                edgeClearance,
                PreferredEdgeClearance) * 0.8f;

            // Penalize boundary-hugging routes without rejecting narrow
            // corridors or small NavMesh islands entirely.
            if (edgeClearance < MinimumEdgeClearance)
            {
                edgeScore -=
                    (MinimumEdgeClearance - edgeClearance) * 1.5f;
            }

            float threatScore = hasThreatInformation
                ? threatDistance
                : 0f;

            float score =
                threatScore * 1.1f +
                edgeScore -
                pathLength * 0.25f;

            if (hasThreatInformation)
            {
                // Reward separation along the route, not just at its end.
                score += routeMinimumThreatDistance * 0.45f;

                // Strongly discourage an opening segment that initially
                // carries the Evader toward the Chaser.
                score += firstSegmentAlignment * 3f;
                if (firstSegmentAlignment < -0.15f)
                    score -= 4f;
            }

            // Slight preference for movement generally away from the threat.
            if (hasThreatInformation)
            {
                Vector3 travelDirection =
                    candidateHit.position - context.Position;
                travelDirection.y = 0f;

                if (travelDirection.sqrMagnitude > 0.001f)
                {
                    float alignment = Vector3.Dot(
                        preferredDirection,
                        travelDirection.normalized);

                    score += alignment * 1.25f;
                }

                // A route that does not increase separation is rarely useful
                // when the opponent is known.
                if (threatDistance < currentThreatDistance + 0.25f)
                    score -= 2f;
            }

            // Small random tie-breaker reduces deterministic route repetition.
            score += NextFloat(0f, 0.35f);

            if (isPreviouslyFailedDestination)
            {
                // Keep failed points as a last-resort option. This avoids
                // route starvation in narrow arenas or constrained NavMeshes.
                score -= 6f;

                if (score > bestFallbackScore)
                {
                    bestFallbackScore = score;
                    bestFallbackDestination = candidateHit.position;
                    foundFallbackCandidate = true;
                }

                continue;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestDestination = candidateHit.position;
                foundCandidate = true;
            }
        }

        if (foundCandidate)
            return true;

        if (foundFallbackCandidate)
        {
            bestDestination = bestFallbackDestination;
            return true;
        }

        return false;
    }

    private bool TrySampleExpectedFloor(
        Vector3 requestedPosition,
        float radius,
        out NavMeshHit hit)
    {
        if (!NavMesh.SamplePosition(
                requestedPosition,
                out hit,
                radius,
                NavMesh.AllAreas))
        {
            return false;
        }

        if (Mathf.Abs(hit.position.y - requestedPosition.y) >
            MaximumVerticalSampleOffset)
        {
            hit = default;
            return false;
        }

        return true;
    }

    private float GetPathLength(Vector3[] corners)
    {
        float length = 0f;

        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);

        return length;
    }

    private float GetMinimumRouteThreatDistance(
        Vector3[] corners,
        Vector3 threatPosition)
    {
        float minimumDistance = float.PositiveInfinity;

        // Measure the closest point on every traversed path segment, not
        // only the corners. The Evader can pass close to the Chaser halfway
        // between two corners even when both endpoints are relatively safe.
        for (int i = 1; i < corners.Length; i++)
        {
            float distance = GetHorizontalPointToSegmentDistance(
                threatPosition,
                corners[i - 1],
                corners[i]);

            minimumDistance = Mathf.Min(minimumDistance, distance);
        }

        return minimumDistance;
    }

    private float GetHorizontalPointToSegmentDistance(
        Vector3 point,
        Vector3 segmentStart,
        Vector3 segmentEnd)
    {
        point.y = 0f;
        segmentStart.y = 0f;
        segmentEnd.y = 0f;

        Vector3 segment = segmentEnd - segmentStart;
        float segmentLengthSquared = segment.sqrMagnitude;

        if (segmentLengthSquared <= 0.0001f)
            return Vector3.Distance(point, segmentStart);

        float projection = Vector3.Dot(
            point - segmentStart,
            segment) / segmentLengthSquared;

        projection = Mathf.Clamp01(projection);

        Vector3 closestPoint = segmentStart + segment * projection;
        return Vector3.Distance(point, closestPoint);
    }

    private float GetHorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
