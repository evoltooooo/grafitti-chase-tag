using UnityEngine;

public class AIChaserTactics
{
    private readonly CharacterMotor characterMotor;
    private readonly AIParkourOpportunity parkourOpportunity;
    private readonly AIChaserParkourDecision parkourDecision;
    private readonly AISlideOpportunity slideOpportunity;
    private readonly AIActionChainPlanner actionChainPlanner;

    private float parkourCheckTimer;
    private readonly float parkourCheckInterval;

    // VAULT
    private float vaultCooldownTimer;
    private const float VaultCooldown = 0.75f;
    private bool vaultWaitingForOpportunityToClear;
    private Vector3 vaultStartPosition;
    private const float VaultClearanceDistance = 2f;

    // SLIDE
    private float slideCooldownTimer;
    private readonly float slideCooldown;
    private bool lowObstacleAhead;
    private float lowObstacleDistance = float.PositiveInfinity;

    // CLIMB
    private float climbCheckTimer;
    private const float ClimbCheckInterval = 0.15f;
    private bool upwardClimbAttempt;
    private bool upwardClimbHandled;

    // TICTAC
    private float ticTacCooldownTimer;
    private const float TicTacCooldown = 1f;
    private bool ticTacApproachActive;
    private float ticTacJumpCooldownTimer;
    private const float TicTacJumpCooldown = 0.75f;


    public AIChaserTactics(
        CharacterMotor characterMotor,
        float slideCooldown,
        float parkourCheckInterval,
        float slideDetectionDistance,
        float slideLowDetectionHeight,
        float slideHighDetectionHeight,
        LayerMask slideObstacleMask,
        AIActionChainPlanner actionChainPlanner)
    {
        this.characterMotor = characterMotor;
        this.slideCooldown = slideCooldown;
        this.actionChainPlanner = actionChainPlanner;

        parkourOpportunity = new AIParkourOpportunity();
        parkourDecision = new AIChaserParkourDecision();

        slideOpportunity = new AISlideOpportunity(
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            characterMotor
        );

        this.parkourCheckInterval = parkourCheckInterval;
    }

    public void UpdateTimer()
    {
        parkourCheckTimer -= Time.deltaTime;
        vaultCooldownTimer -= Time.deltaTime;
        slideCooldownTimer -= Time.deltaTime;
        climbCheckTimer -= Time.deltaTime;
        ticTacCooldownTimer -= Time.deltaTime;
        ticTacJumpCooldownTimer -= Time.deltaTime;
    }

    public void Update(
        AIContext context,
        AIChaserState state,
        CharacterActionController actionController,
        bool reachedPartialPathEnd,
        bool isAscendingPartialPath)
    {
        // Continue a committed Jump -> Climb chain before considering
        // any unrelated parkour opportunity.
        if (actionChainPlanner.Update(
                context, actionController, characterMotor,
                lowObstacleAhead, lowObstacleDistance))
            return;

        // A committed chain above is always allowed to finish. However, do
        // not begin a new optional parkour action when the Player is already
        // close enough for the Chaser to stop and attempt a Tag.
        if (context.OpponentVisible)
        {
            Vector3 toOpponent =
                context.OpponentPosition - context.Position;

            toOpponent.y = 0f;

            if (Mathf.Abs(
                    context.OpponentPosition.y - context.Position.y) <= 1.25f &&
                toOpponent.magnitude <= 1.5f)
                return;
        }

        if (!isAscendingPartialPath)
        {
            upwardClimbHandled = false;
            upwardClimbAttempt = false;
        }

        if (isAscendingPartialPath &&
            !upwardClimbHandled)
        {
            upwardClimbAttempt = true;
            upwardClimbHandled = true;
        }

        if (upwardClimbAttempt)
        {
            if (context.IsGrounded)
            {
                if (climbCheckTimer <= 0f)
                {
                    climbCheckTimer = ClimbCheckInterval;

                    if (parkourOpportunity.TryFindClimb(
                            actionController,
                            out ParkourTarget climbTarget))
                    {
                        actionChainPlanner.TryStartJumpClimb(
                            context,
                            actionController,
                            climbTarget);
                    }
                }

                return;
            }

            bool climbPerformed =
                CheckClimbOpportunity(
                    context,
                    actionController);

            if (climbPerformed)
                upwardClimbAttempt = false;

            return;
        }

        CheckSlideOpportunity(
            context,
            state,
            actionController);

        // A newly committed Sprint -> Slide chain owns traversal immediately.
        if (actionChainPlanner.IsActive)
            return;

        CheckVaultOpportunity(
            context,
            state,
            actionController);

        // Do not allow other parkour tactics to compete with Sprint -> Vault.
        if (actionChainPlanner.IsActive)
            return;

        CheckClimbOpportunity(
            context,
            actionController);

        CheckTicTacOpportunity(
            context,
            state,
            actionController);
    }

    public bool UpdateSlideDetection(AIContext context)
    {
        lowObstacleAhead =
            slideOpportunity.TryGetLowObstacleDistance(
                context, out lowObstacleDistance);

        return lowObstacleAhead;
    }

    private void CheckVaultOpportunity(
        AIContext context,
        AIChaserState state,
        CharacterActionController actionController)
    {
        // Vault is a chase traversal action, not a Search behavior.
        // During Search the Chaser should follow its last-known route
        // rather than trigger parkour merely because a vault is nearby.
        if (state != AIChaserState.Pursue &&
            state != AIChaserState.Intercept)
        {
            return;
        }

        if (context.IsExecutingAction)
            return;

        // Keep the previous Vault locked until the AI has
        // moved away and the old opportunity is no longer detected.
        if (vaultWaitingForOpportunityToClear)
        {
            Vector3 displacement = context.Position - vaultStartPosition;
            displacement.y = 0f;

            bool movedAway =
                displacement.magnitude >= VaultClearanceDistance;

            if (!movedAway)
                return;

            if (parkourOpportunity.TryFindVault(
                    actionController,
                    out _))
            {
                return;
            }

            vaultWaitingForOpportunityToClear = false;
        }

        if (parkourCheckTimer > 0f)
            return;

        parkourCheckTimer = parkourCheckInterval;

        if (vaultCooldownTimer > 0f)
            return;

        if (!parkourOpportunity.TryFindVault(
                actionController,
                out ParkourTarget target))
        {
            return;
        }

        bool shouldVault =
            parkourDecision.ShouldVault(context, target);

        if (!shouldVault)
            return;

        bool chainStarted =
            actionChainPlanner.TryStartSprintVault(
                context,
                actionController,
                characterMotor,
                target);

        if (!chainStarted)
            return;

        vaultStartPosition = context.Position;
        vaultWaitingForOpportunityToClear = true;
        vaultCooldownTimer = VaultCooldown;
    }

    private void CheckSlideOpportunity(
        AIContext context,
        AIChaserState state,
        CharacterActionController actionController)
    {
        // Slide is permitted only while actively pursuing
        // or intercepting a visible player.
        if (state != AIChaserState.Pursue &&
            state != AIChaserState.Intercept)
        {
            return;
        }

        if (!lowObstacleAhead)
            return;

        if (context.IsExecutingAction)
            return;

        if (slideCooldownTimer > 0f)
            return;

        if (!context.IsGrounded)
            return;

        if (context.IsStaminaEmpty)
            return;

        // Start a committed Sprint -> Slide chain only after the motor
        // confirms that sprinting is active. The planner checks the
        // estimated remaining sprint cost plus the configured Slide cost.
        if (!characterMotor.IsSprinting)
            return;

        if (actionChainPlanner.TryStartSprintSlide(
                context, actionController, characterMotor,
                lowObstacleDistance))
        {
            slideCooldownTimer = slideCooldown;
        }
    }

    private bool CheckClimbOpportunity(
        AIContext context,
        CharacterActionController actionController)
    {
        if (climbCheckTimer > 0f)
            return false;

        climbCheckTimer =
            ClimbCheckInterval;

        if (context.IsExecutingAction)
            return false;

        if (context.IsStaminaEmpty)
            return false;

        if (!parkourOpportunity.TryFindClimb(
                actionController,
                out ParkourTarget target))
        {
            return false;
        }

        bool climbPerformed =
            actionController.RequestParkourAction(
                ParkourActionType.Climb
            );

        if (!climbPerformed)
        {
            return false;
        }

        return true;
    }

    private void CheckClimbAtPartialPath(
        AIContext context,
        CharacterActionController actionController)
    {
        // ---------------------------------------------
        // START JUMP
        // ---------------------------------------------

        if (context.IsGrounded)
        {
            return;
        }

        // ---------------------------------------------
        // WHILE AIRBORNE
        // ---------------------------------------------
        if (!parkourOpportunity.TryFindClimb(
                actionController,
                out ParkourTarget target))
        {
            return;
        }
    }

    private void CheckTicTacOpportunity(
        AIContext context,
        AIChaserState state,
        CharacterActionController actionController)
    {
        // Only attempt this traversal while actively chasing.
        if (state != AIChaserState.Pursue &&
            state != AIChaserState.Intercept)
            return;

        if (!context.OpponentVisible)
            return;

        if (ticTacCooldownTimer > 0f)
            return;

        if (ticTacJumpCooldownTimer > 0f)
            return;

        if (context.IsExecutingAction)
            return;

        if (context.IsStaminaEmpty)
            return;

        if (context.HorizontalSpeed < 0.5f)
            return;

        // Phase 1: find a wall and deliberately jump toward it.
        if (context.IsGrounded)
        {
            if (ticTacApproachActive)
                return;

            // Measure the player's movement on the ground plane.
            Vector3 opponentHorizontalVelocity =
                new Vector3(
                    context.OpponentVelocity.x,
                    0f,
                    context.OpponentVelocity.z
                );

            float opponentHorizontalSpeed =
                opponentHorizontalVelocity.magnitude;

            // TicTac may be useful if the player is actively
            // moving, or is significantly above the AI.
            bool opponentIsMoving =
                opponentHorizontalSpeed >= 1f;

            bool opponentIsHigher =
                context.OpponentPosition.y >
                context.Position.y + 1f;

            if (!opponentIsMoving && !opponentIsHigher)
                return;

            if (!parkourOpportunity.TryFindTicTac(
                    actionController,
                    out ParkourTarget groundTarget))
                return;

            bool jumpPerformed =
                actionController.RequestJump();

            if (!jumpPerformed)
            {
                ticTacJumpCooldownTimer = TicTacJumpCooldown;
                return;
            }

            ticTacApproachActive = true;

            return;
        }

        // Phase 2: while airborne, find the wall again
        // and request the actual TicTac action.
        if (!ticTacApproachActive)
            return;

        if (!parkourOpportunity.TryFindTicTac(
                actionController,
                out ParkourTarget airTarget))
        {
            return;
        }

        bool performed =
            actionController.RequestParkourAction(
                ParkourActionType.TicTac
            );

        if (!performed)
        {
            return;
        }

        ticTacApproachActive = false;
        ticTacCooldownTimer = TicTacCooldown;
    }

    public void ResetForNewRound()
    {
        // General checks
        parkourCheckTimer = 0f;

        // Vault
        vaultCooldownTimer = 0f;
        vaultWaitingForOpportunityToClear = false;
        vaultStartPosition = Vector3.zero;

        // Slide
        slideCooldownTimer = 0f;
        lowObstacleAhead = false;
        lowObstacleDistance = float.PositiveInfinity;

        // Climb
        climbCheckTimer = 0f;
        upwardClimbAttempt = false;
        upwardClimbHandled = false;

        // TicTac
        ticTacCooldownTimer = 0f;
        ticTacApproachActive = false;
        ticTacJumpCooldownTimer = 0f;

    }
}
