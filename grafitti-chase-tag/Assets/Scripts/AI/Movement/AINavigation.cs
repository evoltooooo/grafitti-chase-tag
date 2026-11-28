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
    private const float DestinationSampleRadius = 2f;

    // A sample that is substantially above/below the requested point
    // is likely to have snapped to a different floor.
    private const float MaximumVerticalSampleOffset = 1.5f;

    public bool HasPath { get; private set; }
    public bool IsPartialPath { get; private set; }
    public Vector3 PartialPathEndpoint { get; private set; }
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
        // Clear old route state first. If any stage fails, callers must
        // not continue following a route from an earlier destination.
        ResetPathState();

        if (!TrySampleOnExpectedFloor(
                startPosition,
                StartSampleRadius,
                out NavMeshHit startHit))
        {
            return false;
        }

        if (!TrySampleOnExpectedFloor(
                destination,
                DestinationSampleRadius,
                out NavMeshHit destinationHit))
        {
            return false;
        }

        path.ClearCorners();

        bool pathCalculated = NavMesh.CalculatePath(
            startHit.position,
            destinationHit.position,
            NavMesh.AllAreas,
            path);

        if (!pathCalculated ||
            path.status == NavMeshPathStatus.PathInvalid)
        {
            ResetPathState();
            return false;
        }

        // NavMeshPath.corners returns an array. Retrieve it once for this
        // build and retain it for waypoint traversal.
        Vector3[] calculatedCorners = path.corners;

        if (calculatedCorners == null ||
            calculatedCorners.Length < 2)
        {
            ResetPathState();
            return false;
        }

        IsPartialPath =
            path.status == NavMeshPathStatus.PathPartial;

        PartialPathEndpoint = IsPartialPath
            ? calculatedCorners[calculatedCorners.Length - 1]
            : Vector3.zero;

        // A newly built route supersedes any previous partial-path result.
        ReachedPartialPathEnd = false;

        corners = calculatedCorners;
        currentCornerIndex = 1;
        CurrentWaypoint = corners[currentCornerIndex];
        HasPath = true;

        return true;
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

    public void DrawDebugPath(
        Vector3 currentPosition,
        Color color)
    {
        if (!HasPath ||
            corners == null ||
            corners.Length < 2 ||
            currentCornerIndex >= corners.Length)
        {
            return;
        }

        Debug.DrawLine(
            currentPosition,
            corners[currentCornerIndex],
            color);

        for (int i = currentCornerIndex;
             i < corners.Length - 1;
             i++)
        {
            Debug.DrawLine(
                corners[i],
                corners[i + 1],
                color);
        }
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
