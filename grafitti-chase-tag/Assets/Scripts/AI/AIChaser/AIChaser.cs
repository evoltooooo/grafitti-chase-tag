using UnityEngine;

public class AIChaser
{
    private AIChaserState state;

    private readonly AISteering steering;
    private readonly AINavigation navigation;
    private readonly AIChaserDestination destination;

    private readonly float destinationRepathDistance;

    private Vector3 lastPathDestination;
    private bool hasPathDestination;

    private float pathRetryTimer;

    private readonly float pathRetryInterval;

    private readonly AIChaserMovement movement;

    private bool isDescendingPartialPath;
    private bool hasLeftPartialPathSurface;
    private bool isAscendingPartialPath;

    // Prevent a completed route (especially Search to the last-known
    // position) from being rebuilt every frame.
    private bool hasReachedDestination;

    public AIChaser(
        AISteering steering,
        AINavigation navigation,
        AIChaserDestination destination,
        AIChaserMovement movement,
        float destinationRepathDistance,
        float pathRetryInterval)
    {
        this.steering = steering;
        this.navigation = navigation;
        this.destination = destination;
        this.destinationRepathDistance =
            destinationRepathDistance;
        this.pathRetryInterval =
            pathRetryInterval;
        this.movement = movement;

        state = AIChaserState.Pursue;
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController,
        bool lowObstacleAhead)
    {
        pathRetryTimer -= Time.deltaTime;

        switch (state)
        {
            case AIChaserState.Pursue:
                UpdatePursue(
                    context,
                    actionController,
                    lowObstacleAhead
                );
                break;

            case AIChaserState.Intercept:
                UpdateIntercept(
                    context,
                    actionController,
                    lowObstacleAhead
                );
                break;

            case AIChaserState.Search:
                UpdateSearch(
                    context,
                    actionController
                );
                break;
        }
    }

    public void SetState(AIChaserState newState)
    {
        if (state == newState)
            return;

        state = newState;

        // Invalidate the previous destination.
        hasPathDestination = false;
        lastPathDestination = Vector3.zero;
        hasReachedDestination = false;

        // Allow the new state to build a path immediately.
        pathRetryTimer = 0f;

        // Remove the previous state's NavMesh path.

        navigation.ClearPath();
    }

    public AIChaserState CurrentState => state;

    // Climb can leave the character on a different NavMesh position or floor.
    // Discard the pre-Climb route so the active Chaser state builds a fresh one.
    public void InvalidateNavigationAfterClimb()
    {
        navigation.ClearPath();

        hasPathDestination = false;
        lastPathDestination = Vector3.zero;
        hasReachedDestination = false;
        pathRetryTimer = 0f;

        isDescendingPartialPath = false;
        hasLeftPartialPathSurface = false;
        isAscendingPartialPath = false;

    }

    public bool IsFollowingPartialPath =>
        navigation.IsPartialPath;

    public bool HasReachedPartialPathEnd()
    {
        return navigation.ReachedPartialPathEnd;
    }

    public bool IsAscendingPartialPath()
    {
        return isAscendingPartialPath;
    }

    private void UpdatePursue(
        AIContext context,
        CharacterActionController actionController,
        bool lowObstacleAhead)
    {
        Vector3 destination =
            this.destination.Calculate(
                context,
                AIChaserState.Pursue
            );

        bool sprint =
            movement.ShouldSprint(
                context,
                AIChaserState.Pursue,
                lowObstacleAhead
            );

        MoveTowardDestination(
            context,
            actionController,
            destination,
            sprint
        );
    }

    private void UpdateIntercept(
        AIContext context,
        CharacterActionController actionController,
        bool lowObstacleAhead)
    {
        Vector3 destination =
            this.destination.Calculate(
                context,
                AIChaserState.Intercept
            );

        bool sprint =
            movement.ShouldSprint(
                context,
                AIChaserState.Intercept,
                lowObstacleAhead
            );

        MoveTowardDestination(
            context,
            actionController,
            destination,
            sprint
        );
    }

    private void UpdateSearch(
        AIContext context,
        CharacterActionController actionController)
    {
        if (context.OpponentVisible)
        {
            Stop(actionController);
            return;
        }

        // There is no meaningful search destination before the opponent
        // has ever been seen (or immediately after a round reset).
        if (float.IsInfinity(context.TimeSinceOpponentSeen) ||
            float.IsNaN(context.TimeSinceOpponentSeen))
        {
            Stop(actionController);
            return;
        }

        Vector3 destination =
            this.destination.Calculate(
                context,
                AIChaserState.Search
            );

        MoveTowardDestination(
            context,
            actionController,
            destination,
            false
        );
    }

    private const float CloseRangeStopDistance = 1.5f;

    private void MoveTowardDestination(
        AIContext context,
        CharacterActionController actionController,
        Vector3 destination,
        bool sprint)
    {
        // Do not keep pushing into a stationary Player after reaching close
        // tagging distance. Keep facing the Player so the Tag cone can align.
        if (context.OpponentVisible)
        {
            Vector3 toOpponent =
                context.OpponentPosition - context.Position;

            toOpponent.y = 0f;

            if (Mathf.Abs(
                    context.OpponentPosition.y - context.Position.y) <= 1.25f &&
                toOpponent.magnitude <= CloseRangeStopDistance)
            {
                Vector3 lookDirection =
                    toOpponent.sqrMagnitude > 0.001f
                        ? toOpponent.normalized
                        : context.Forward;

                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero,
                        false,
                        lookDirection,
                        true
                    )
                );

                return;
            }
        }

        if (isDescendingPartialPath)
        {
            Vector3 dropDirection =
                destination - context.Position;

            dropDirection.y = 0f;

            if (dropDirection.sqrMagnitude > 1f)
            {
                dropDirection.Normalize();
            }

            actionController.SetMovementIntent(
                new CharacterMovementIntent(
                    dropDirection,
                    sprint,
                    Vector2.up
                )
            );

            if (!context.IsGrounded)
            {
                hasLeftPartialPathSurface = true;
            }

            if (hasLeftPartialPathSurface &&
                context.IsGrounded)
            {
                isDescendingPartialPath = false;
                hasLeftPartialPathSurface = false;
                hasPathDestination = false;
            }

            return;
        }

        bool destinationMoved =
            hasPathDestination &&
            Vector3.Distance(
                lastPathDestination,
                destination
            ) >= destinationRepathDistance;

        bool needsInitialPath =
            !hasPathDestination;

        // If a path disappears unexpectedly, retry it. A route that was
        // deliberately completed is different: wait for its destination
        // to move or for the AI state to change.
        bool pathLostBeforeArrival =
            hasPathDestination &&
            !navigation.HasPath &&
            !navigation.ReachedPartialPathEnd &&
            !hasReachedDestination;

        bool destinationChanged =
            needsInitialPath ||
            destinationMoved ||
            pathLostBeforeArrival;

        if (destinationChanged && pathRetryTimer <= 0f)
        {
            hasReachedDestination = false;

            bool pathBuilt =
                navigation.TryBuildPath(
                    context.Position,
                    destination
                );

            if (pathBuilt)
            {
                lastPathDestination = destination;
                hasPathDestination = true;
                hasReachedDestination = false;

                if (!navigation.IsPartialPath)
                {
                    isAscendingPartialPath = false;
                }

                pathRetryTimer = 0f;
            }

            else
            {
                pathRetryTimer =
                    pathRetryInterval;
            }
        }

        bool waypointUpdated =
            navigation.UpdateWaypoint(context.Position);

        if (!waypointUpdated)
        {
            if (navigation.ReachedPartialPathEnd)
            {
                float verticalDifference =
                    destination.y - context.Position.y;

                bool targetIsBelow =
                    verticalDifference < -1f;

                bool targetIsAbove =
                    verticalDifference > 1f;

                if (targetIsAbove)
                {
                    isAscendingPartialPath = true;
                }

                if (targetIsBelow)
                {
                    Vector3 dropDirection =
                        destination - context.Position;

                    dropDirection.y = 0f;

                    if (dropDirection.sqrMagnitude > 1f)
                    {
                        dropDirection.Normalize();
                    }

                    isDescendingPartialPath = true;
                    hasLeftPartialPathSurface = false;

                    CharacterMovementIntent dropIntent =
                        new CharacterMovementIntent(
                            dropDirection,
                            sprint,
                            Vector2.up
                        );

                    actionController.SetMovementIntent(
                        dropIntent
                    );

                    return;
                }

                if (!targetIsAbove && !targetIsBelow)
                {
                    // Rebuild from the AI's current position.
                    // The destination may now be reachable from a different route.
                    bool recoveryPathBuilt = navigation.TryBuildPath(
                        context.Position,
                        destination
                    );

                    if (recoveryPathBuilt)
                    {
                        lastPathDestination = destination;
                        hasPathDestination = true;
                        pathRetryTimer = 0f;
                        return;
                    }

                    // No alternate path was found. Avoid repeatedly pushing
                    // directly into the same obstacle.
                    hasPathDestination = false;
                    pathRetryTimer = pathRetryInterval;

                    Stop(actionController);
                    return;
                }

            }

            // A complete route has reached its destination. Do not
            // rebuild the same route every frame; moving-target states
            // will rebuild when the destination moves far enough.
            hasReachedDestination = true;
            Stop(actionController);
            return;
        }

        CharacterMovementIntent intent =
            steering.CreateMoveTowardIntent(
                context.Position,
                navigation.CurrentWaypoint,
                sprint
            );

        if (context.OpponentVisible)
        {
            Vector3 lookDirection =
                context.OpponentPosition - context.Position;

            lookDirection.y = 0f;

            if (lookDirection.sqrMagnitude > 0.001f)
            {
                intent.LookDirection = lookDirection.normalized;
                intent.HasLookDirection = true;
            }
        }

        actionController.SetMovementIntent(intent);
    }

    private void Stop(
        CharacterActionController actionController)
    {
        actionController.SetMovementIntent(
            new CharacterMovementIntent(
                Vector3.zero,
                false
            )
        );
    }

    public void ResetForNewRound()
    {
        state = AIChaserState.Pursue;

        lastPathDestination = Vector3.zero;
        hasPathDestination = false;
        hasReachedDestination = false;
        pathRetryTimer = 0f;

        isDescendingPartialPath = false;
        hasLeftPartialPathSurface = false;
        isAscendingPartialPath = false;

        navigation.ClearPath();

    }
}
