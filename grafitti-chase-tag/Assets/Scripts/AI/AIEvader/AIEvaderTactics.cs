using UnityEngine;

public class AIEvaderTactics
{
    private readonly CharacterMotor characterMotor;
    private readonly AISlideOpportunity slideOpportunity;
    private readonly AIEvaderMovement movement;

    private readonly float slideCooldown;
    private float slideCooldownTimer;

    private readonly AIParkourOpportunity parkourOpportunity = new AIParkourOpportunity();
    private readonly Transform selfTransform;
    private readonly CharacterController characterController;

    private float climbCheckTimer;
    private float climbDebugTimer;
    private float climbRetryLockoutTimer;

    // VAULT
    private float vaultCheckTimer;
    private float vaultCooldownTimer;
    private bool vaultWaitingForOpportunityToClear;
    private Vector3 vaultStartPosition;
    private const float VaultCheckInterval = 0.12f;
    private const float VaultCooldown = 0.9f;
    private const float VaultClearanceDistance = 2f;

    private const float ClimbRetryLockoutDuration = 1.0f;
    private const float ClimbCheckInterval = 0.05f;

    private const float JumpAscentThreshold = 0.1f;
    private const float JumpStartTimeout = 1.5f;

    private bool climbTraversalArmed;
    private float climbTraversalStartTime;

    private bool climbRequestPending;
    private bool climbActionObservedExecuting;

    private Vector3 climbApproachPosition;

    private Vector3 climbTakeoffPosition;

    private const float ClimbTakeoffDistance = 0.8f;
    private const float ClimbTakeoffTolerance = 0.25f;

    private float climbRequestAcceptedTime;
    private const float ClimbRequestStartTimeout = 0.5f;

    private float partialEndpointWaitTimer;
    private const float PartialEndpointClimbSearchTimeout = 0.9f;
    private const float MaximumClimbTargetEndpointDistance = 3f;
    private const float MinimumClimbEscapeGain = 0.5f;

    public AIEvaderTactics(
        CharacterMotor characterMotor,
        AIEvaderMovement movement,
        float slideCooldown,
        float slideDetectionDistance,
        float slideLowDetectionHeight,
        float slideHighDetectionHeight,
        LayerMask slideObstacleMask)
    {
        this.characterMotor = characterMotor;
        this.movement = movement;
        this.slideCooldown = slideCooldown;
        selfTransform = characterMotor != null ? characterMotor.transform : null;
        characterController = characterMotor != null
            ? characterMotor.GetComponent<CharacterController>()
            : null;

        slideOpportunity = new AISlideOpportunity(
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask);
    }

    private bool lowObstacleAhead;

    /// <summary>
    /// Runs the low-obstacle probe before movement intent is calculated.
    /// The cached result is consumed later by Update in the same AI frame.
    /// </summary>
    public bool UpdateSlideDetection(AIContext context)
    {
        lowObstacleAhead =
            slideOpportunity.HasLowObstacleAhead(context);

        return lowObstacleAhead;
    }

    public void UpdateTimer()
    {
        slideCooldownTimer -= Time.deltaTime;
        climbCheckTimer -= Time.deltaTime;
        climbRetryLockoutTimer -= Time.deltaTime;
        climbDebugTimer -= Time.deltaTime;
        vaultCheckTimer -= Time.deltaTime;
        vaultCooldownTimer -= Time.deltaTime;
    }

    private bool CheckPartialPathJump(
        AIContext context,
        CharacterActionController actionController)
    {
        if (climbTraversalArmed || climbRequestPending)
            return false;

        if (!context.IsGrounded ||
            context.IsExecutingAction ||
            context.IsStaminaEmpty)
        {
            return false;
        }

        if (climbRetryLockoutTimer > 0f)
            return false;

        if (!movement.IsPartialNavigationPath ||
            !movement.ReachedPartialPathEnd ||
            !movement.HasPartialPathEndpoint)
            return false;

        if (climbCheckTimer > 0f)
            return false;

        climbCheckTimer = ClimbCheckInterval;

        if (!parkourOpportunity.TryFindClimb(
                actionController,
                out ParkourTarget target))
        {
            return false;
        }

        float targetToPartialEndpoint = Vector3.Distance(
            target.InteractionPosition,
            movement.PartialPathEndpoint);

        if (targetToPartialEndpoint > MaximumClimbTargetEndpointDistance)
            return false;

        bool hasThreatInformation =
            context.OpponentVisible ||
            !float.IsInfinity(context.TimeSinceOpponentSeen);

        if (hasThreatInformation)
        {
            Vector3 threatPosition = context.OpponentVisible
                ? context.OpponentPosition
                : context.LastKnownOpponentPosition;

            Vector3 awayFromThreat = context.Position - threatPosition;
            awayFromThreat.y = 0f;

            Vector3 climbLandingDirection =
                target.LandingPosition - context.Position;
            climbLandingDirection.y = 0f;

            float currentThreatDistance =
                Vector3.Distance(context.Position, threatPosition);

            float landingThreatDistance =
                Vector3.Distance(target.LandingPosition, threatPosition);

            if (awayFromThreat.sqrMagnitude > 0.001f &&
                climbLandingDirection.sqrMagnitude > 0.001f)
            {
                float escapeAlignment = Vector3.Dot(
                    awayFromThreat.normalized,
                    climbLandingDirection.normalized);

                if (escapeAlignment < -0.1f)
                    return false;
            }

            if (landingThreatDistance <
                currentThreatDistance + MinimumClimbEscapeGain)
                return false;
        }
                
        bool hasPartialEndpoint = movement.HasPartialPathEndpoint;
        bool reachedPartialEnd = movement.ReachedPartialPathEnd;

        Vector3 toClimbTarget =
            target.InteractionPosition - context.Position;

        Vector3 horizontalToClimbTarget = toClimbTarget;
        horizontalToClimbTarget.y = 0f;

        float distanceToPartialEndpoint = hasPartialEndpoint
            ? Vector3.Distance(
                context.Position,
                movement.PartialPathEndpoint)
            : -1f;

        float distanceToWaypoint = movement.HasNavigationPath
            ? Vector3.Distance(
                context.Position,
                movement.CurrentWaypoint)
            : -1f;

        if (climbDebugTimer <= 0f)
        {
            climbDebugTimer = 0.5f;

            Debug.Log(
                $"AI EVADER CLIMB JUMP DIAGNOSTIC | " +
                $"Position={context.Position} | " +
                $"Grounded={context.IsGrounded} | " +
                $"VelocityY={context.Velocity.y:F2} | " +
                $"HasPath={movement.HasNavigationPath} | " +
                $"IsPartialPath={movement.IsPartialNavigationPath} | " +
                $"HasPartialEndpoint={hasPartialEndpoint} | " +
                $"PartialEndpoint={movement.PartialPathEndpoint} | " +
                $"ReachedPartialEnd={reachedPartialEnd} | " +
                $"DistanceToPartialEndpoint={distanceToPartialEndpoint:F2} | " +
                $"CurrentWaypoint={movement.CurrentWaypoint} | " +
                $"IsFinalWaypoint={movement.IsFinalWaypoint} | " +
                $"DistanceToWaypoint={distanceToWaypoint:F2} | " +
                $"ClimbTarget={target.InteractionPosition} | " +
                $"DistanceToClimbTarget={toClimbTarget.magnitude:F2} | " +
                $"HorizontalDirectionToClimbTarget=" +
                $"{horizontalToClimbTarget.normalized} | " +
                $"LandingTarget={target.LandingPosition}");
        }
                
            Vector3 directionToWall =
                target.InteractionPosition - context.Position;

            directionToWall.y = 0f;

            if (directionToWall.sqrMagnitude < 0.001f)
                return false;

            directionToWall.Normalize();

            climbTakeoffPosition =
                target.InteractionPosition -
                directionToWall * ClimbTakeoffDistance;

            climbTakeoffPosition.y = context.Position.y;

            float distanceToTakeoff = Vector3.Distance(
                context.Position,
                climbTakeoffPosition);

            if (distanceToTakeoff > ClimbTakeoffTolerance)
            {
                movement.SetMovementTowardPosition(
                    context.Position,
                    climbTakeoffPosition,
                    actionController);

                Debug.Log(
                    $"EVADER CLIMB TAKEOFF APPROACH | " +
                    $"Position={context.Position} | " +
                    $"Takeoff={climbTakeoffPosition} | " +
                    $"Distance={distanceToTakeoff:F2}");

                return true;
            }

            climbApproachPosition = target.InteractionPosition;

            bool jumpPerformed = actionController.RequestJump();

        Debug.Log(
            $"AI EVADER CLIMB JUMP RESULT | Accepted={jumpPerformed}");

        if (!jumpPerformed)
            return false;

        climbTraversalArmed = true;
        climbTraversalStartTime = Time.time;
        climbApproachPosition = target.InteractionPosition;

        // Prevent immediate repeated Jump requests if the attempt times out.
        climbRetryLockoutTimer = ClimbRetryLockoutDuration;

        return true;
    }

    private bool CheckClimbOpportunity(
        AIContext context,
        CharacterActionController actionController)
    {
        if (!climbTraversalArmed)
        {
            return false;
        }

        if (climbRequestPending)
        {
            return false;
        }

        // Keep the jump directed toward the wall instead of
        // following an unrelated escape-route waypoint.
        movement.SetMovementTowardPosition(
            context.Position,
            climbApproachPosition,
            actionController);

        if (context.IsGrounded ||
            context.Velocity.y <= JumpAscentThreshold)
        {
            return false;
        }

        if (climbCheckTimer > 0f)
        {
            return false;
        }

        climbCheckTimer = ClimbCheckInterval;

        if (context.IsExecutingAction &&
            context.CurrentActionType != CharacterActionType.Jump)
        {
            return false;
        }

        if (context.IsStaminaEmpty)
        {
            return false;
        }

        if (!parkourOpportunity.TryFindClimb(
                actionController,
                out ParkourTarget target))
        {
            return false;
        }

        bool performed = actionController.RequestParkourAction(
            ParkourActionType.Climb);

        if (!performed)
            return false;

        climbRetryLockoutTimer = ClimbRetryLockoutDuration;
        climbRequestPending = true;
        climbActionObservedExecuting = false;
        climbRequestAcceptedTime = Time.time;

        return true;
    }

    private bool CheckVaultOpportunity(
        AIContext context,
        CharacterActionController actionController)
    {
        if (context.IsExecutingAction || !context.IsGrounded ||
            context.IsStaminaEmpty || selfTransform == null || characterController == null)
            return false;

        bool hasThreat = context.OpponentVisible ||
            (!float.IsInfinity(context.TimeSinceOpponentSeen) && context.TimeSinceOpponentSeen <= 5f);
        Vector3 threatPosition = context.OpponentVisible
            ? context.OpponentPosition
            : context.LastKnownOpponentPosition;

        Vector3 preferredDirection = movement.HasNavigationPath
            ? movement.CurrentWaypoint - context.Position
            : Vector3.zero;
        preferredDirection.y = 0f;
        if (preferredDirection.sqrMagnitude < 0.001f)
            preferredDirection = hasThreat ? context.Position - threatPosition : context.Forward;

        if (vaultWaitingForOpportunityToClear)
        {
            Vector3 displacement = context.Position - vaultStartPosition;
            displacement.y = 0f;
            if (displacement.magnitude < VaultClearanceDistance)
                return false;

            if (parkourOpportunity.TryFindEscapeVault(
                    actionController, selfTransform, characterController,
                    preferredDirection, threatPosition, hasThreat, out _))
                return false;

            vaultWaitingForOpportunityToClear = false;
        }

        if (vaultCheckTimer > 0f || vaultCooldownTimer > 0f)
            return false;

        vaultCheckTimer = VaultCheckInterval;
        if (!parkourOpportunity.TryFindEscapeVault(
                actionController, selfTransform, characterController,
                preferredDirection, threatPosition, hasThreat,
                out ParkourTarget target))
            return false;

        bool performed = actionController.RequestParkourAction(
            ParkourActionType.Vault, target);
        if (!performed)
        {
            Debug.LogWarning(
                $"AI EVADER VAULT REJECTED | Position={context.Position} | " +
                $"Landing={target.LandingPosition} | Stamina={context.NormalizedStamina:F2}");
            return false;
        }

        vaultStartPosition = context.Position;
        vaultWaitingForOpportunityToClear = true;
        vaultCooldownTimer = VaultCooldown;
        Debug.Log(
            $"AI EVADER VAULT EXECUTED | ObstacleHeight={target.ObstacleHeight:F2} | " +
            $"ObstacleDistance={target.ObstacleDistance:F2} | Landing={target.LandingPosition}");
        return true;
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController,
        bool wantsToSprint,
        bool isApproachingFinalCorner)
    {
        // Cancel a traversal attempt that never produces a climb.
        if (climbTraversalArmed &&
            !climbRequestPending &&
            Time.time - climbTraversalStartTime > JumpStartTimeout)
        {
            Debug.Log(
                $"AI EVADER CLIMB TRAVERSAL TIMEOUT | " +
                $"Position={context.Position} | " +
                $"Grounded={context.IsGrounded} | " +
                $"VerticalVelocity={context.Velocity.y:F2}");

            climbTraversalArmed = false;
        }

        if (climbRequestPending &&
            !climbActionObservedExecuting &&
            Time.time - climbRequestAcceptedTime >= ClimbRequestStartTimeout)
        {
            Debug.Log(
                $"AI EVADER CLIMB REQUEST START TIMEOUT | " +
                $"Position={context.Position} | " +
                $"Grounded={context.IsGrounded} | " +
                $"Action={context.CurrentActionType}");

            climbRequestPending = false;
            climbTraversalArmed = false;
            climbActionObservedExecuting = false;
            climbRetryLockoutTimer = ClimbRetryLockoutDuration;
        }

        if (climbRequestPending)
        {
            if (context.IsExecutingAction)
            {
                climbActionObservedExecuting = true;
            }
            else if (climbActionObservedExecuting)
            {
                // The requested action started and has now ended.
                climbRequestPending = false;
                climbActionObservedExecuting = false;
                climbTraversalArmed = false;

                Debug.Log(
                    $"AI EVADER CLIMB REQUEST CYCLE ENDED | " +
                    $"Position={context.Position} | " +
                    $"Grounded={context.IsGrounded} | " +
                    $"Executing={context.IsExecutingAction} | " +
                    $"Stamina={context.NormalizedStamina:F2}"
                );
            }
        }

        // Vaults can be detected on both complete and partial routes.
        // Previously the Evader only searched for Climb after reaching a
        // partial-path endpoint, so nearby Vault opportunities were ignored.
        if (CheckVaultOpportunity(context, actionController))
            return;

        if (movement.ReachedPartialPathEnd)
        {
            // Once the jump-to-climb sequence has started, keep servicing
            // it instead of allowing the partial-endpoint search timer to
            // expire underneath the active traversal.
            if (climbTraversalArmed || climbRequestPending)
            {
                CheckClimbOpportunity(context, actionController);
                return;
            }

            if (CheckPartialPathJump(context, actionController))
            {
                partialEndpointWaitTimer = 0f;
                return;
            }

            partialEndpointWaitTimer += Time.deltaTime;

            if (partialEndpointWaitTimer >= PartialEndpointClimbSearchTimeout)
            {
                movement.ClearPartialPathRecovery();
                partialEndpointWaitTimer = 0f;

                Debug.Log(
                    "AI EVADER PARTIAL PATH RECOVERY | " +
                    "No suitable climb target; selecting another route");
            }

            return;
        }

        partialEndpointWaitTimer = 0f;

        if (CheckClimbOpportunity(context, actionController))
            return;

        // Full-arena awareness: Slide eligibility must not depend on a
        // limited-vision flag. The obstacle is evaluated in front of the AI.
        if (context.IsExecutingAction)
            return;

        if (!context.IsGrounded || context.IsStaminaEmpty)
            return;

        if (!wantsToSprint || slideCooldownTimer > 0f)
            return;

        if (!lowObstacleAhead)
            return;

        // The action executor requires actual motor sprinting, not only a
        // requested sprint intent. Wait until CharacterMotor has processed
        // the Evader's sprint intent; this also matches the Chaser pipeline.
        if (!characterMotor.IsSprinting)
            return;

        bool slidePerformed = actionController.RequestSlide();

        if (!slidePerformed)
        {
            Debug.Log("AI EVADER SLIDE FAILED | Low obstacle");
            return;
        }

        slideCooldownTimer = slideCooldown;

        Debug.Log("AI EVADER SLIDE | Executed");
    }

    public void ResetForNewRound()
    {
        // Slide
        slideCooldownTimer = 0f;
        lowObstacleAhead = false;

        // Vault
        vaultCheckTimer = 0f;
        vaultCooldownTimer = 0f;
        vaultWaitingForOpportunityToClear = false;
        vaultStartPosition = Vector3.zero;

        // Climb checks and retry timers
        climbCheckTimer = 0f;
        climbDebugTimer = 0f;
        climbRetryLockoutTimer = 0f;

        // Climb traversal state
        climbTraversalArmed = false;
        climbTraversalStartTime = 0f;

        climbRequestPending = false;
        climbActionObservedExecuting = false;

        climbApproachPosition = Vector3.zero;
        climbTakeoffPosition = Vector3.zero;
        climbRequestAcceptedTime = 0f;
        partialEndpointWaitTimer = 0f;

        Debug.Log("AI EVADER TACTICS RESET | New round");
    }
}
