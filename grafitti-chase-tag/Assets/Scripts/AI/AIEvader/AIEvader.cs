using UnityEngine;


public class AIEvader
{
    private enum DropPhase
    {
        None,
        Approach,
        StepOff,
        Falling
    }

    private DropPhase dropPhase = DropPhase.None;

    private Vector3 dropApproachPoint;
    private Vector3 dropLandingPoint;
    private Vector3 dropDirection;

    private float dropStartHeight;
    private float dropPhaseTimer;
    private float dropCooldownTimer;
    private float dropSearchTimer;

    private const float DropCooldown = 2f;
    private const float MinimumUsefulEscapeGain = 1f;
    private const float StepOffDistance = 1.5f;
    private const float StepOffTimeout = 1.5f;
    private const float DropRecoveryTimeout = 4f;
    private const float MinimumConfirmedDropHeight = 0.75f;
    private const float DropApproachTimeout = 3f;

    private readonly AIEvaderDecision decision;
    private readonly AIEvaderDestination destination;
    private readonly AIEvaderMovement movement;

    public AIEvaderState CurrentState { get; private set; } =
        AIEvaderState.Reposition;

    public bool WantsToSprint { get; private set; }

    public bool IsApproachingFinalCorner { get; private set; }

    public bool CanDivertForToken =>
        dropPhase == DropPhase.None &&
        !postClimbRecoveryPending &&
        !wasExecutingAction &&
        !movement.IsPartialNavigationPath;

    private const float ThreatRecheckInterval = 0.2f;
    private const float EscapeReevaluationInterval = 1.5f;
    private const float DropSearchInterval = 0.75f;
    private const float PostClimbRecoveryWarningTime = 2.5f;
    private bool postClimbRecoveryWarningLogged;

    private float threatRecheckTimer;
    private float escapeReevaluationTimer;

    private float postClimbRecoveryTimer;

    private bool wasExecutingAction;
    private bool wasExecutingClimb;
    private bool postClimbRecoveryPending;

    private readonly AIEvaderDropPlanner dropPlanner;
    private readonly Transform selfTransform;
    private readonly LayerMask dropLandingMask;
    private readonly float maximumDropHeight;
    private readonly float dropApproachDistance;

    public AIEvader(
        AIEvaderDecision decision,
        AIEvaderDestination destination,
        AIEvaderMovement movement,
        AIEvaderDropPlanner dropPlanner,
        Transform selfTransform,
        LayerMask dropLandingMask,
        float maximumDropHeight,
        float dropApproachDistance)
    {
        this.decision = decision;
        this.destination = destination;
        this.movement = movement;

        this.dropPlanner = dropPlanner;
        this.selfTransform = selfTransform;
        this.dropLandingMask = dropLandingMask;
        this.maximumDropHeight = maximumDropHeight;
        this.dropApproachDistance = dropApproachDistance;
    }
    public void Update(
        AIContext context,
        CharacterActionController actionController,
        bool lowObstacleAhead)
    {
        // Actions retain control of movement while executing.
        if (context.IsExecutingAction)
        {
            wasExecutingAction = true;

            if (context.CurrentParkourActionType == ParkourActionType.Climb)
                wasExecutingClimb = true;

            return;
        }

        // If Climb ended in midair, postpone navigation recovery.
        if (wasExecutingAction)
        {
            wasExecutingAction = false;

            bool climbEnded = wasExecutingClimb;
            wasExecutingClimb = false;

            if (climbEnded && !context.IsGrounded)
            {
                postClimbRecoveryPending = true;
                postClimbRecoveryTimer = 0f;

                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero));

                return;
            }

            // The action ended while grounded, or it was not Climb.
            movement.InvalidateDestination();
            threatRecheckTimer = 0f;
        }

        // Do not resume route planning while the character is still airborne
        // after Climb. The old timeout resumed navigation midair.
        if (postClimbRecoveryPending)
        {
            postClimbRecoveryTimer += Time.deltaTime;

            if (!context.IsGrounded)
            {
                if (!postClimbRecoveryWarningLogged &&
                    postClimbRecoveryTimer >= PostClimbRecoveryWarningTime)
                {
                    postClimbRecoveryWarningLogged = true;

                    Debug.LogWarning(
                        $"AI EVADER POST-CLIMB RECOVERY STILL AIRBORNE | " +
                        $"Position={context.Position} | " +
                        $"VerticalVelocity={context.Velocity.y:F2} | " +
                        $"Elapsed={postClimbRecoveryTimer:F2}");
                }

                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero));
                return;
            }

            postClimbRecoveryPending = false;
            postClimbRecoveryTimer = 0f;
            postClimbRecoveryWarningLogged = false;

            movement.InvalidateDestination();
            threatRecheckTimer = 0f;
            escapeReevaluationTimer = 0f;

            Debug.Log(
                $"AI EVADER POST-CLIMB RECOVERY COMPLETE | " +
                $"Position={context.Position}");
        }
        dropCooldownTimer = Mathf.Max(
            0f,
            dropCooldownTimer - Time.deltaTime);

        dropSearchTimer = Mathf.Max(
            0f,
            dropSearchTimer - Time.deltaTime);

        if (UpdateDropPhase(context, actionController))
            return;

        Vector3 dropThreatPosition =
            decision.GetThreatReference(context);

        if (TryStartDrop(
            context,
            actionController,
            dropThreatPosition))
        {
            return;
        }

        AIEvaderState desiredState = decision.Decide(context);

        if (desiredState != CurrentState)
        {
            CurrentState = desiredState;
        }

        Vector3 threatPosition =
            decision.GetThreatReference(context);

        movement.UpdateTimer();

        threatRecheckTimer -= Time.deltaTime;
        escapeReevaluationTimer -= Time.deltaTime;

        bool shouldRecheckThreat =
            threatRecheckTimer <= 0f &&
            movement.NeedsDestination &&
            movement.CanRetry;

        bool shouldFindDestination =
            movement.NeedsDestination &&
            movement.CanRetry;

        bool shouldReevaluateEscape =
            movement.HasNavigationPath &&
            escapeReevaluationTimer <= 0f;

        if (shouldRecheckThreat ||
            shouldFindDestination ||
            shouldReevaluateEscape)
        {
            // Transfer genuine movement-stall information to the route
            // selector before it evaluates the next batch of candidates.
            if (movement.TryConsumeFailedDestination(out Vector3 failedDestination))
                destination.RegisterFailedDestination(failedDestination);

            bool foundDestination = destination.TryCalculate(
                context,
                threatPosition,
                out Vector3 escapeDestination);

            if (foundDestination)
            {
                bool destinationAccepted = movement.TrySetDestination(
                    context.Position,
                    escapeDestination);
                if (!destinationAccepted)
                {
                    Debug.Log("EVADER DESTINATION REJECTED");
                    movement.RegisterFailedAttempt();
                }

                threatRecheckTimer = ThreatRecheckInterval;

                escapeReevaluationTimer =
                    EscapeReevaluationInterval;
            }
            else
            {
                if (movement.NeedsDestination)
                {
                    movement.RegisterFailedAttempt();
                }

                threatRecheckTimer = 0.1f;

                if (movement.HasNavigationPath)
                {
                    escapeReevaluationTimer =
                        EscapeReevaluationInterval;
                }
            }
        }

        WantsToSprint = decision.ShouldSprint(
            context,
            CurrentState,
            threatPosition);

        // A detected low obstacle is an immediate traversal need.
        // Prepare sprint only while actively evading, grounded, and with
        // enough stamina; never force sprint during recovery/repositioning.
        const float MinimumSlideSprintStamina = 0.15f;

        if (lowObstacleAhead &&
            CurrentState == AIEvaderState.Evade &&
            context.IsGrounded &&
            context.NormalizedStamina > MinimumSlideSprintStamina)
        {
            WantsToSprint = true;
        }

        IsApproachingFinalCorner =
            movement.IsApproachingFinalCorner(context.Position);

        movement.Update(
            context,
            actionController,
            WantsToSprint);
    }

    private bool TryStartDrop(
        AIContext context,
        CharacterActionController actionController,
        Vector3 threatPosition)
    {
        if (dropPhase != DropPhase.None ||
            !context.IsGrounded ||
            dropCooldownTimer > 0f ||
            dropSearchTimer > 0f)
        {
            return false;
        }

        // Drop probing uses physics and NavMesh queries. Throttle failed
        // searches so it cannot run every frame while the AI is near an edge.
        dropSearchTimer = DropSearchInterval;

        Vector3 escapeDirection = context.Position - threatPosition;
        escapeDirection.y = 0f;

        if (escapeDirection.sqrMagnitude < 0.001f)
            return false;

        if (!dropPlanner.TryFindDropCandidate(
            context.Position,
            escapeDirection,
            threatPosition,
            selfTransform,
            dropLandingMask,
            maximumDropHeight,
            out Vector3 approachPoint,
            out Vector3 landingPoint))
        {
            return false;
        }

        float currentThreatDistance = Vector3.Distance(
            context.Position,
            threatPosition);

        float landingThreatDistance = Vector3.Distance(
            landingPoint,
            threatPosition);

        if (landingThreatDistance <
            currentThreatDistance + MinimumUsefulEscapeGain)
        {
            return false;
        }

        Vector3 outwardDirection = landingPoint - approachPoint;
        outwardDirection.y = 0f;

        if (outwardDirection.sqrMagnitude < 0.001f)
            return false;

        outwardDirection.Normalize();

        if (!movement.TrySetDestination(
            context.Position,
            approachPoint))
        {
            return false;
        }

        dropCooldownTimer = DropCooldown;

        dropApproachPoint = approachPoint;
        dropLandingPoint = landingPoint;
        dropDirection = outwardDirection;
        dropPhase = DropPhase.Approach;
        dropPhaseTimer = 0f;

        return true;
    }

    private bool UpdateDropPhase(
        AIContext context,
        CharacterActionController actionController)
    {
        if (dropPhase == DropPhase.None)
            return false;

        dropPhaseTimer += Time.deltaTime;

        switch (dropPhase)
        {
            case DropPhase.Approach:
            {
                if (!context.IsGrounded)
                {
                    AbortDrop("Lost grounding during approach");
                    return false;
                }

                Vector3 currentXZ = context.Position;
                currentXZ.y = 0f;

                Vector3 approachXZ = dropApproachPoint;
                approachXZ.y = 0f;

                float distanceToApproach =
                    Vector3.Distance(currentXZ, approachXZ);

                // Reached the edge approach point.
                if (distanceToApproach <= dropApproachDistance)
                {
                    movement.InvalidateDestination();

                    dropStartHeight = context.Position.y;
                    dropPhaseTimer = 0f;
                    dropPhase = DropPhase.StepOff;

                    return true;
                }

                // Prevent a failed or stalled approach from locking
                // the Evader out of its normal escape behavior.
                if (dropPhaseTimer >= DropApproachTimeout)
                {
                    AbortDrop("Approach timed out");
                    return false;
                }

                // Recover the edge route if its waypoint/path was lost.
                if (!movement.HasNavigationPath)
                {
                    bool rebuilt = movement.TrySetDestination(
                        context.Position,
                        dropApproachPoint);

                    if (!rebuilt)
                    {
                        AbortDrop("Approach path lost");
                        return false;
                    }
                }

                // Continue following the existing NavMesh path.
                movement.Update(
                    context,
                    actionController,
                    false);

                return true;
            }

            case DropPhase.StepOff:
            {
                if (!context.IsGrounded)
                {
                    dropPhase = DropPhase.Falling;
                    dropPhaseTimer = 0f;

                    actionController.SetMovementIntent(
                        new CharacterMovementIntent(
                            Vector3.zero,
                            false,
                            Vector2.zero));

                    return true;
                }

                if (dropPhaseTimer >= StepOffTimeout)
                {
                    AbortDrop("Failed to step off edge");
                    return false;
                }

                Vector3 stepOffTarget =
                    context.Position + dropDirection * StepOffDistance;

                movement.SetMovementTowardPosition(
                    context.Position,
                    stepOffTarget,
                    actionController);

                return true;
            }

            case DropPhase.Falling:
            {
                actionController.SetMovementIntent(
                    new CharacterMovementIntent(
                        Vector3.zero,
                        false,
                        Vector2.zero));

                bool droppedEnough =
                    context.Position.y <=
                    dropStartHeight - MinimumConfirmedDropHeight;

                if (context.IsGrounded && droppedEnough)
                {
                    FinishDrop();
                    return true;
                }

                if (dropPhaseTimer >= DropRecoveryTimeout)
                {
                    if (context.IsGrounded)
                    {
                        // The AI has landed, but not at the expected
                        // vertical drop height. Resume safely.
                        FinishDrop();
                        return true;
                    }

                    AbortDrop("Fall recovery timed out while airborne");
                    return false;
                }

                return true;
            }
        }

        return false;
    }

    private void FinishDrop()
    {
        dropPhase = DropPhase.None;
        dropPhaseTimer = 0f;
        dropCooldownTimer = DropCooldown;

        movement.InvalidateDestination();

        threatRecheckTimer = 0f;
        escapeReevaluationTimer = 0f;
    }

    private void AbortDrop(string reason)
    {
        Debug.Log($"EVADER DROP ABORTED | Reason={reason}");

        dropPhase = DropPhase.None;
        dropPhaseTimer = 0f;
        dropCooldownTimer = DropCooldown;

        movement.InvalidateDestination();

        threatRecheckTimer = 0f;
        escapeReevaluationTimer = 0f;
    }

    public void ResetForNewRound()
    {
        CurrentState = AIEvaderState.Reposition;

        WantsToSprint = false;
        IsApproachingFinalCorner = false;

        dropPhase = DropPhase.None;
        dropApproachPoint = Vector3.zero;
        dropLandingPoint = Vector3.zero;
        dropDirection = Vector3.zero;

        dropStartHeight = 0f;
        dropPhaseTimer = 0f;
        dropCooldownTimer = 0f;
        dropSearchTimer = 0f;

        threatRecheckTimer = 0f;
        escapeReevaluationTimer = 0f;
        postClimbRecoveryTimer = 0f;
        postClimbRecoveryWarningLogged = false;

        wasExecutingAction = false;
        wasExecutingClimb = false;
        postClimbRecoveryPending = false;

        movement.InvalidateDestination();

        Debug.Log("AI EVADER RESET | New round");
    }
}
