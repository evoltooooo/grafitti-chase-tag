using UnityEngine;

public class AIEvaderTactics
{
    private readonly CharacterMotor characterMotor;
    private readonly AISlideOpportunity slideOpportunity;
    private readonly AIEvaderMovement movement;
    private readonly AIActionChainPlanner actionChainPlanner;

    private readonly float slideCooldown;
    private float slideCooldownTimer;

    private readonly AIParkourOpportunity parkourOpportunity = new AIParkourOpportunity();
    private readonly Transform selfTransform;
    private readonly CharacterController characterController;

    private float climbCheckTimer;

    // VAULT
    private float vaultCheckTimer;
    private float vaultCooldownTimer;
    private bool vaultWaitingForOpportunityToClear;
    private Vector3 vaultStartPosition;
    private const float VaultCheckInterval = 0.12f;
    private const float VaultCooldown = 0.9f;
    private const float VaultClearanceDistance = 2f;

    private const float ClimbCheckInterval = 0.05f;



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
        LayerMask slideObstacleMask,
        AIActionChainPlanner actionChainPlanner)
    {
        this.characterMotor = characterMotor;
        this.movement = movement;
        this.actionChainPlanner = actionChainPlanner;
        this.slideCooldown = slideCooldown;
        selfTransform = characterMotor != null ? characterMotor.transform : null;
        characterController = characterMotor != null
            ? characterMotor.GetComponent<CharacterController>()
            : null;

        slideOpportunity = new AISlideOpportunity(
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            characterMotor);
    }

    private bool lowObstacleAhead;
    private float lowObstacleDistance = float.PositiveInfinity;

    /// <summary>
    /// Runs the low-obstacle probe before movement intent is calculated.
    /// The cached result is consumed later by Update in the same AI frame.
    /// </summary>
    public bool UpdateSlideDetection(AIContext context)
    {
        lowObstacleAhead =
            slideOpportunity.TryGetLowObstacleDistance(
                context, out lowObstacleDistance);

        return lowObstacleAhead;
    }

    public void UpdateTimer()
    {
        slideCooldownTimer -= Time.deltaTime;
        climbCheckTimer -= Time.deltaTime;
        vaultCheckTimer -= Time.deltaTime;
        vaultCooldownTimer -= Time.deltaTime;
    }

    private const float ClimbTakeoffDistance = 0.8f;
    private const float ClimbTakeoffTolerance = 0.25f;

    private bool CheckPartialPathJump(
        AIContext context,
        CharacterActionController actionController)
    {
        if (!context.IsGrounded ||
            context.IsExecutingAction ||
            !movement.IsPartialNavigationPath ||
            !movement.ReachedPartialPathEnd ||
            !movement.HasPartialPathEndpoint)
        {
            return false;
        }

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
            {
                return false;
            }
        }

        Vector3 directionToWall =
            target.InteractionPosition - context.Position;

        directionToWall.y = 0f;

        if (directionToWall.sqrMagnitude < 0.001f)
            return false;

        directionToWall.Normalize();

        Vector3 takeoffPosition =
            target.InteractionPosition -
            directionToWall * ClimbTakeoffDistance;

        takeoffPosition.y = context.Position.y;

        float distanceToTakeoff = Vector3.Distance(
            context.Position,
            takeoffPosition);

        if (distanceToTakeoff > ClimbTakeoffTolerance)
        {
            movement.SetMovementTowardPosition(
                context.Position,
                takeoffPosition,
                actionController);

            return true;
        }

        // The shared planner validates the combined Jump + Climb cost before
        // spending stamina on the first action.
        return actionChainPlanner.TryStartJumpClimb(
            context,
            actionController,
            target);
    }

    private bool CheckVaultOpportunity(
        AIContext context,
        CharacterActionController actionController,
        bool wantsToSprint)
    {
        // Vault uses the shared Sprint -> Vault action chain. Only start that
        // chain when the Evader's own decision system already wants to sprint.
        // This prevents optional Vault checks from overriding Recover/Reposition
        // behavior or forcing a sprint solely because a vaultable obstacle exists.
        if (!wantsToSprint ||
            context.IsExecutingAction ||
            !context.IsGrounded ||
            context.IsStaminaEmpty ||
            selfTransform == null ||
            characterController == null)
        {
            return false;
        }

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

        // A safe Vault is not automatically the best escape choice.
        // Compare its landing position against the next point on the current
        // NavMesh route so optional parkour does not interrupt a better escape.
        if (hasThreat && movement.HasNavigationPath &&
            !IsVaultBetterThanCurrentRoute(
                context.Position, movement.CurrentWaypoint,
                target.LandingPosition, threatPosition))
        {
            return false;
        }

        bool chainStarted = actionChainPlanner.TryStartSprintVault(
            context,
            actionController,
            characterMotor,
            target);

        if (!chainStarted)
            return false;

        vaultStartPosition = context.Position;
        vaultWaitingForOpportunityToClear = true;
        vaultCooldownTimer = VaultCooldown;
        return true;
    }


    private static bool IsVaultBetterThanCurrentRoute(
        Vector3 currentPosition,
        Vector3 currentWaypoint,
        Vector3 vaultLanding,
        Vector3 threatPosition)
    {
        Vector3 routeDirection = currentWaypoint - currentPosition;
        routeDirection.y = 0f;

        // If the waypoint is effectively at the AI's feet, there is no useful
        // normal-route comparison to make; retain the existing Vault checks.
        if (routeDirection.sqrMagnitude < 0.25f)
            return true;

        float routeThreatDistance = HorizontalDistance(
            currentWaypoint, threatPosition);
        float vaultThreatDistance = HorizontalDistance(
            vaultLanding, threatPosition);

        // Require a modest advantage so a tiny predicted gain does not trigger
        // an action chain that interrupts ordinary escape movement.
        const float MinimumVaultAdvantage = 0.5f;
        return vaultThreatDistance >=
            routeThreatDistance + MinimumVaultAdvantage;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController,
        bool wantsToSprint,
        bool isApproachingFinalCorner)
    {
        // A committed Jump -> Climb chain owns traversal until completion
        // or cancellation. Do not allow Vault/Slide checks to interrupt it.
        if (actionChainPlanner.Update(
                context, actionController, characterMotor,
                lowObstacleAhead, lowObstacleDistance))
            return;

        // A partial upward route has a specific traversal objective.
        // Resolve its Jump -> Climb plan before considering optional Vaults.
        if (movement.ReachedPartialPathEnd)
        {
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

            }

            return;
        }

        partialEndpointWaitTimer = 0f;

        // Vaults can be detected on complete routes when no climb traversal
        // is currently required.
        if (CheckVaultOpportunity(
                context,
                actionController,
                wantsToSprint))
        {
            return;
        }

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

        // The action executor requires actual motor sprinting. Once that
        // is confirmed, the shared planner commits to Sprint -> Slide.
        if (!characterMotor.IsSprinting)
            return;

        if (actionChainPlanner.TryStartSprintSlide(
                context, actionController, characterMotor,
                lowObstacleDistance))
        {
            slideCooldownTimer = slideCooldown;
        }

    }

    public void ResetForNewRound()
    {
        // Slide
        slideCooldownTimer = 0f;
        lowObstacleAhead = false;
        lowObstacleDistance = float.PositiveInfinity;

        // Vault
        vaultCheckTimer = 0f;
        vaultCooldownTimer = 0f;
        vaultWaitingForOpportunityToClear = false;
        vaultStartPosition = Vector3.zero;

        // Climb checks
        climbCheckTimer = 0f;
        partialEndpointWaitTimer = 0f;

    }
}
