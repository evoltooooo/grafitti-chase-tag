using UnityEngine;

public class AIEvaderMovement
{
    private readonly AISteering steering;
    private readonly AINavigation navigation;

    private readonly float destinationRepathDistance;
    private readonly float pathRetryInterval;
    private int consecutiveWaypointLosses;
    private const int WaypointLossWarningThreshold = 3;

    private Vector3 lastDestination;
    private bool hasDestination;
    private float retryTimer;

    // Exposes genuine navigation stalls to the destination selector so it can
    // avoid selecting the same failed escape point again.
    private Vector3 failedDestination;
    private bool hasFailedDestination;

    public bool TryConsumeFailedDestination(out Vector3 destination)
    {
        destination = failedDestination;
        if (!hasFailedDestination)
            return false;

        hasFailedDestination = false;
        failedDestination = Vector3.zero;
        return true;
    }

    private bool partialPathRecoveryPending;
    private Vector3 preservedPartialPathEndpoint;

    private const float FinalCornerApproachDistance = 1.5f;
    private const float MinimumDestinationDistance = 1.25f;

    // Recover when a valid NavMesh route exists but the character cannot
    // physically make progress (for example, pressing into an obstacle).
    private const float StuckRecoveryDelay = 1.25f;
    private const float MinimumProgressDistance = 0.18f;
    private const float MinimumWaypointDistanceForStuckCheck = 1.1f;

    private Vector3 lastProgressPosition;
    private float stuckTimer;
    private bool hasProgressPosition;

    public bool NeedsDestination =>
        !partialPathRecoveryPending &&
        (!hasDestination || !navigation.HasPath);

    public bool HasPartialPathEndpoint =>
        partialPathRecoveryPending ||
        (navigation.IsPartialPath &&
         navigation.PartialPathEndpoint != Vector3.zero);

    public bool HasNavigationPath =>
        navigation.HasPath;

    public bool IsPartialNavigationPath =>
        partialPathRecoveryPending || navigation.IsPartialPath;

    public Vector3 CurrentWaypoint =>
        navigation.CurrentWaypoint;

    public bool IsFinalWaypoint =>
        navigation.IsFinalWaypoint;

    public Vector3 PartialPathEndpoint =>
        partialPathRecoveryPending
            ? preservedPartialPathEndpoint
            : navigation.PartialPathEndpoint;

    public bool ReachedPartialPathEnd =>
        partialPathRecoveryPending || navigation.ReachedPartialPathEnd;

    public bool CanRetry =>
        retryTimer <= 0f;

    public AIEvaderMovement(
        AISteering steering,
        AINavigation navigation,
        float destinationRepathDistance,
        float pathRetryInterval)
    {
        this.steering = steering;
        this.navigation = navigation;

        this.destinationRepathDistance =
            destinationRepathDistance;

        this.pathRetryInterval =
            pathRetryInterval;
    }

    public void UpdateTimer()
    {
        retryTimer -= Time.deltaTime;
    }

    public bool TrySetDestination(
        Vector3 startPosition,
        Vector3 destination)
    {
        Vector3 horizontalStart = startPosition;
        horizontalStart.y = 0f;

        Vector3 horizontalDestination = destination;
        horizontalDestination.y = 0f;

        float distanceToDestination = Vector3.Distance(
            horizontalStart,
            horizontalDestination);

        if (distanceToDestination < MinimumDestinationDistance)
        {
            Debug.Log(
                $"EVADER DESTINATION TOO CLOSE | " +
                $"Start={startPosition} | " +
                $"Destination={destination} | " +
                $"Distance={distanceToDestination:F2}");

            InvalidateDestination();
            return false;
        }

        bool destinationChanged =
            !hasDestination ||
            Vector3.Distance(
                lastDestination,
                destination) >= destinationRepathDistance;

        if (!destinationChanged && navigation.HasPath)
        {
            return true;
        }

        if (!navigation.TryBuildPath(
            startPosition,
            destination))
        {
            RegisterFailedAttempt();
            return false;
        }

        lastDestination = destination;
        hasDestination = true;
        retryTimer = 0f;
        stuckTimer = 0f;
        lastProgressPosition = startPosition;
        hasProgressPosition = true;
        partialPathRecoveryPending = false;
        preservedPartialPathEndpoint = Vector3.zero;

        Debug.Log(
            $"AI EVADER PATH BUILT | " +
            $"Destination={destination}");

        return true;
    }

    public void InvalidateDestination()
    {
        navigation.ClearPath();

        hasDestination = false;
        lastDestination = Vector3.zero;
        retryTimer = 0f;
        consecutiveWaypointLosses = 0;
        partialPathRecoveryPending = false;
        preservedPartialPathEndpoint = Vector3.zero;
        stuckTimer = 0f;
        hasProgressPosition = false;

        Debug.Log("EVADER DESTINATION INVALIDATED");
    }

    public void RegisterFailedAttempt()
    {
        hasDestination = false;
        retryTimer = pathRetryInterval;
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController,
        bool sprint)
    {
        if (partialPathRecoveryPending)
        {
            actionController.SetMovementIntent(
                new CharacterMovementIntent(
                    Vector3.zero,
                    false,
                    Vector2.zero));
            return;
        }

        bool waypointUpdated =
            navigation.UpdateWaypoint(context.Position);

        if (!waypointUpdated)
        {
            Debug.Log(
                $"EVADER WAYPOINT LOST | " +
                $"Position={context.Position} | " +
                $"HasPath={navigation.HasPath} | " +
                $"HasDestination={hasDestination} | " +
                $"ReachedPartialPathEnd={navigation.ReachedPartialPathEnd} | " +
                $"IsPartialPath={navigation.IsPartialPath} | " +
                $"LastDestination={lastDestination} | " +
                $"Waypoint={navigation.CurrentWaypoint}");

            // A partial path needs its existing recovery handling.
            if (navigation.ReachedPartialPathEnd)
            {
                consecutiveWaypointLosses = 0;
                preservedPartialPathEndpoint =
                    navigation.PartialPathEndpoint;
                partialPathRecoveryPending = true;
                Stop(actionController, true);
                return;
            }

            // A complete path has ended normally.
            // Clear the old destination so AIEvader can select another.
            if (!navigation.IsPartialPath && !navigation.HasPath)
            {
                consecutiveWaypointLosses = 0;

                navigation.ClearPath();
                hasDestination = false;
                lastDestination = Vector3.zero;
                retryTimer = 0f;

                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero));

                Debug.Log(
                    "EVADER COMPLETE PATH ENDED | " +
                    "Ready to select a new destination");

                return;
            }

            consecutiveWaypointLosses++;

            if (consecutiveWaypointLosses >= WaypointLossWarningThreshold)
            {
                Debug.LogWarning(
                    $"EVADER REPEATED WAYPOINT LOSS | " +
                    $"Count={consecutiveWaypointLosses} | " +
                    $"Position={context.Position} | " +
                    $"Destination={lastDestination} | " +
                    $"HasPath={navigation.HasPath}");

                consecutiveWaypointLosses = 0;
            }

            Stop(actionController);
            return;
        }

        consecutiveWaypointLosses = 0;

        // Detect a character that is technically following a complete path
        // but is physically blocked and making no meaningful world progress.
        // Do not run this during parkour actions, airborne movement, or while
        // already handling a partial-path recovery.
        Vector3 currentPosition = context.Position;
        currentPosition.y = 0f;

        if (!context.IsExecutingAction &&
            context.IsGrounded &&
            Vector3.Distance(
                context.Position,
                navigation.CurrentWaypoint) >=
                    MinimumWaypointDistanceForStuckCheck)
        {
            if (!hasProgressPosition)
            {
                lastProgressPosition = context.Position;
                hasProgressPosition = true;
            }

            Vector3 previousProgressPosition = lastProgressPosition;
            previousProgressPosition.y = 0f;

            float movedDistance = Vector3.Distance(
                currentPosition,
                previousProgressPosition);

            if (movedDistance >= MinimumProgressDistance)
            {
                lastProgressPosition = context.Position;
                stuckTimer = 0f;
            }
            else
            {
                stuckTimer += Time.deltaTime;
            }

            if (stuckTimer >= StuckRecoveryDelay)
            {
                if (hasDestination)
                {
                    failedDestination = lastDestination;
                    hasFailedDestination = true;
                }

                Debug.LogWarning(
                    $"EVADER NAVIGATION STALL RECOVERY | " +
                    $"Position={context.Position} | " +
                    $"Waypoint={navigation.CurrentWaypoint} | " +
                    $"Destination={lastDestination} | " +
                    $"StuckTime={stuckTimer:F2}");

                navigation.ClearPath();
                hasDestination = false;
                lastDestination = Vector3.zero;
                retryTimer = pathRetryInterval;
                stuckTimer = 0f;
                hasProgressPosition = false;

                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero));

                return;
            }
        }
        else
        {
            stuckTimer = 0f;
            hasProgressPosition = false;
        }

        CharacterMovementIntent intent =
            steering.CreateMoveTowardIntent(
                context.Position,
                navigation.CurrentWaypoint,
                sprint);

        actionController.SetMovementIntent(intent);
    }

    public bool IsApproachingFinalCorner(Vector3 position)
    {
        if (!navigation.IsFinalWaypoint)
            return false;

        return Vector3.Distance(
            position,
            navigation.CurrentWaypoint
        ) <= FinalCornerApproachDistance;
    }

    public void SetMovementTowardPosition(
        Vector3 currentPosition,
        Vector3 targetPosition,
        CharacterActionController actionController)
    {
        // Keep the approach direction horizontal.
        targetPosition.y = currentPosition.y;

        CharacterMovementIntent intent =
            steering.CreateMoveTowardIntent(
                currentPosition,
                targetPosition,
                false);

        actionController.SetMovementIntent(intent);
    }

    public void ClearPartialPathRecovery()
    {
        partialPathRecoveryPending = false;
        preservedPartialPathEndpoint = Vector3.zero;
        navigation.ClearPath();
        hasDestination = false;
        lastDestination = Vector3.zero;
        retryTimer = 0f;
        stuckTimer = 0f;
        hasProgressPosition = false;
    }

    private void Stop(
        CharacterActionController actionController,
        bool preservePartialPathRecovery = false)
    {
        navigation.ClearPath();

        hasDestination = false;
        lastDestination = Vector3.zero;

        if (!preservePartialPathRecovery)
        {
            partialPathRecoveryPending = false;
            preservedPartialPathEndpoint = Vector3.zero;
        }

        // Allow the existing Evader destination-selection
        // loop to calculate a fresh route immediately.
        retryTimer = 0f;
        stuckTimer = 0f;
        hasProgressPosition = false;

        actionController.SetMovementIntent(
            new CharacterMovementIntent(
                Vector3.zero,
                false,
                Vector2.zero));

        Debug.Log(
            "EVADER MOVEMENT STOPPED | " +
            "Path cleared; destination retry enabled");
    }
}
