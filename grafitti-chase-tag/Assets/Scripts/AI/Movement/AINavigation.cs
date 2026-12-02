using System;
using UnityEngine;
using UnityEngine.AI;

public class AINavigation
{
    // Reuse the NavMeshPath object instead of allocating a new one
    // every time the AI rebuilds its route.
    private readonly NavMeshPath path = new NavMeshPath();

    private Vector3[] corners = Array.Empty<Vector3>();
    private int currentCornerIndex;

    private const float StartSampleRadius = 2f;
    private const float DestinationSampleRadius = 1.25f;

    // Keep the AI's own sample on its current floor. The destination scan
    // separately searches nearby platform heights for the Player's floor.
    private const float MaximumVerticalSampleOffset = 1.5f;
    private const float DestinationVerticalScanRange = 4f;
    private const float DestinationVerticalScanStep = 1f;

    public bool HasPath { get; private set; }
    public bool IsPartialPath { get; private set; }
    public Vector3 PartialPathEndpoint { get; private set; }
    public Vector3 PathEndPosition { get; private set; }
    public bool ReachedPartialPathEnd { get; private set; }

    public Vector3 CurrentWaypoint { get; private set; }

    public int CurrentCornerIndex => currentCornerIndex;

    public bool IsFinalWaypoint =>
        HasPath &&
        corners != null &&
        currentCornerIndex == corners.Length - 1;

    public Vector3 NextWaypoint
    {
        get
        {
            if (corners == null ||
                currentCornerIndex + 1 >= corners.Length)
            {
                return CurrentWaypoint;
            }

            return corners[currentCornerIndex + 1];
        }
    }

    public bool TryBuildPath(
        Vector3 startPosition,
        Vector3 destination)
    {
        return TryBuildPath(
            startPosition,
            destination,
            float.PositiveInfinity);
    }

    // Builds a route only when the sampled NavMesh endpoint remains close
    // to the requested position. This is useful when the caller must stay
    // on a specific platform instead of accepting a nearby floor.
    public bool TryBuildPath(
        Vector3 startPosition,
        Vector3 destination,
        float maximumEndpointError)
    {
        // Build the replacement route before touching the active route.
        // A failed re-path request must not erase a route the AI can still
        // follow, especially during Evader escape reevaluation.
        if (!TrySampleOnExpectedFloor(
                startPosition,
                StartSampleRadius,
                out NavMeshHit startHit))
        {
            return false;
        }

        if (!TryFindReachableDestination(
                startHit.position,
                destination,
                maximumEndpointError,
                out Vector3[] calculatedCorners,
                out bool isPartialPath))
        {
            return false;
        }

        if (calculatedCorners == null ||
            calculatedCorners.Length < 2)
        {
            return false;
        }

        IsPartialPath = isPartialPath;

        PathEndPosition = calculatedCorners[calculatedCorners.Length - 1];

        PartialPathEndpoint = IsPartialPath
            ? PathEndPosition
            : Vector3.zero;

        // A newly built route supersedes any previous partial-path result.
        ReachedPartialPathEnd = false;

        corners = calculatedCorners;
        currentCornerIndex = 1;
        CurrentWaypoint = corners[currentCornerIndex];
        HasPath = true;

        return true;
    }

    private bool TryFindReachableDestination(
        Vector3 startPosition,
        Vector3 requestedDestination,
        float maximumEndpointError,
        out Vector3[] selectedCorners,
        out bool selectedPathIsPartial)
    {
        selectedCorners = null;
        selectedPathIsPartial = false;

        Vector3[] bestPartialCorners = null;
        float bestPartialScore = float.PositiveInfinity;

        Vector3[] bestCompleteCorners = null;
        float bestCompleteScore = float.PositiveInfinity;

        Vector3[] testedPositions = new Vector3[9];
        int testedPositionCount = 0;

        int scanSteps = Mathf.CeilToInt(
            DestinationVerticalScanRange / DestinationVerticalScanStep);

        for (int step = 0; step <= scanSteps; step++)
        {
            if (step == 0)
            {
                EvaluateDestinationProbe(
                    startPosition,
                    requestedDestination,
                    requestedDestination,
                    maximumEndpointError,
                    testedPositions,
                    ref testedPositionCount,
                    ref bestCompleteCorners,
                    ref bestCompleteScore,
                    ref bestPartialCorners,
                    ref bestPartialScore);

                continue;
            }

            float verticalOffset = step * DestinationVerticalScanStep;

            EvaluateDestinationProbe(
                startPosition,
                requestedDestination,
                requestedDestination + Vector3.up * verticalOffset,
                maximumEndpointError,
                testedPositions,
                ref testedPositionCount,
                ref bestCompleteCorners,
                ref bestCompleteScore,
                ref bestPartialCorners,
                ref bestPartialScore);

            EvaluateDestinationProbe(
                startPosition,
                requestedDestination,
                requestedDestination - Vector3.up * verticalOffset,
                maximumEndpointError,
                testedPositions,
                ref testedPositionCount,
                ref bestCompleteCorners,
                ref bestCompleteScore,
                ref bestPartialCorners,
                ref bestPartialScore);
        }

        // Prefer a complete route to the closest matching platform.
        if (bestCompleteCorners != null)
        {
            selectedCorners = bestCompleteCorners;
            selectedPathIsPartial = false;
            return true;
        }

        // Preserve the existing partial-path traversal behavior, but do not
        // let a partial route silently select a different floor.
        if (bestPartialCorners != null)
        {
            selectedCorners = bestPartialCorners;
            selectedPathIsPartial = true;
            return true;
        }

        return false;
    }

    private void EvaluateDestinationProbe(
        Vector3 startPosition,
        Vector3 requestedDestination,
        Vector3 probePosition,
        float maximumEndpointError,
        Vector3[] testedPositions,
        ref int testedPositionCount,
        ref Vector3[] bestCompleteCorners,
        ref float bestCompleteScore,
        ref Vector3[] bestPartialCorners,
        ref float bestPartialScore)
    {
        if (!NavMesh.SamplePosition(
                probePosition,
                out NavMeshHit candidateHit,
                DestinationSampleRadius,
                NavMesh.AllAreas))
        {
            return;
        }

        for (int i = 0; i < testedPositionCount; i++)
        {
            if (Vector3.SqrMagnitude(
                    testedPositions[i] - candidateHit.position) < 0.01f)
            {
                return;
            }
        }

        if (testedPositionCount < testedPositions.Length)
        {
            testedPositions[testedPositionCount] = candidateHit.position;
            testedPositionCount++;
        }

        float endpointError =
            Vector3.Distance(candidateHit.position, requestedDestination);

        if (endpointError > maximumEndpointError)
            return;

        float verticalOffset =
            Mathf.Abs(candidateHit.position.y - requestedDestination.y);

        float horizontalOffset = Vector2.Distance(
            new Vector2(candidateHit.position.x, candidateHit.position.z),
            new Vector2(requestedDestination.x, requestedDestination.z));

        if (horizontalOffset > DestinationSampleRadius + 0.05f)
            return;

        // Vertical proximity is weighted more heavily so a lower floor
        // beneath the Player is not preferred over the actual platform.
        float score = verticalOffset * 10f + horizontalOffset;

        path.ClearCorners();

        bool pathCalculated = NavMesh.CalculatePath(
            startPosition,
            candidateHit.position,
            NavMesh.AllAreas,
            path);

        if (!pathCalculated ||
            path.status == NavMeshPathStatus.PathInvalid)
        {
            return;
        }

        Vector3[] candidateCorners = path.corners;

        if (candidateCorners == null ||
            candidateCorners.Length < 2)
        {
            return;
        }

        if (path.status == NavMeshPathStatus.PathComplete)
        {
            if (score < bestCompleteScore)
            {
                bestCompleteScore = score;
                bestCompleteCorners = candidateCorners;
            }

            return;
        }

        if (verticalOffset <= MaximumVerticalSampleOffset &&
            score < bestPartialScore)
        {
            bestPartialScore = score;
            bestPartialCorners = candidateCorners;
        }
    }

    private bool TrySampleOnExpectedFloor(
        Vector3 requestedPosition,
        float sampleRadius,
        out NavMeshHit hit)
    {
        if (!NavMesh.SamplePosition(
                requestedPosition,
                out hit,
                sampleRadius,
                NavMesh.AllAreas))
        {
            return false;
        }

        float verticalOffset =
            Mathf.Abs(hit.position.y - requestedPosition.y);

        if (verticalOffset > MaximumVerticalSampleOffset)
        {
            Vector3 sampledPosition = hit.position;
            hit = default;

            Debug.LogWarning(
                $"AI NAVMESH SAMPLE REJECTED | " +
                $"Requested={requestedPosition} | " +
                $"Sampled={sampledPosition} | " +
                $"VerticalOffset={verticalOffset:F2} | " +
                $"Limit={MaximumVerticalSampleOffset:F2}");

            return false;
        }

        return true;
    }

    public bool UpdateWaypoint(
        Vector3 currentPosition,
        float waypointReachedDistance = 0.75f)
    {
        if (!HasPath ||
            corners == null ||
            corners.Length == 0)
        {
            return false;
        }

        while (
            currentCornerIndex < corners.Length &&
            Vector3.Distance(
                currentPosition,
                corners[currentCornerIndex]
            ) <= waypointReachedDistance
        )
        {
            currentCornerIndex++;
        }

        if (currentCornerIndex >= corners.Length)
        {
            ReachedPartialPathEnd = IsPartialPath;

            // The route has ended. Keep partial-path metadata available
            // until the caller handles it or a new route is built.
            HasPath = false;
            CurrentWaypoint = Vector3.zero;

            return false;
        }

        CurrentWaypoint = corners[currentCornerIndex];
        return true;
    }

    public void ConsumeReachedPartialPathEnd()
    {
        ReachedPartialPathEnd = false;
    }

    private void ResetPathState()
    {
        HasPath = false;
        IsPartialPath = false;
        ReachedPartialPathEnd = false;
        PartialPathEndpoint = Vector3.zero;
        PathEndPosition = Vector3.zero;
        CurrentWaypoint = Vector3.zero;

        currentCornerIndex = 0;
        corners = Array.Empty<Vector3>();

        path.ClearCorners();
    }

    public void ClearPath()
    {
        ResetPathState();
    }
}
