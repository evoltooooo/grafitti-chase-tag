using UnityEngine;

public class AIController : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("Character")]
    [SerializeField] private CharacterRole characterRole;
    [SerializeField] private CharacterMotor characterMotor;
    [SerializeField] private CharacterStamina characterStamina;
    [SerializeField] private CharacterActionRuntime actionRuntime;
    [SerializeField] private CharacterActionController actionController;
    [SerializeField] private CharacterTagDetector tagDetector;

    [Header("Opponent")]
    [SerializeField] private Transform opponentTransform;
    [SerializeField] private CharacterMotor opponentMotor;

    [Header("Navigation")]
    [SerializeField] private float destinationRepathDistance = 2f;
    [SerializeField] private float pathRetryInterval = 0.25f;

    [Header("Perception")]
    [SerializeField] private AIPerception perception;

    [Header("Prediction")]
    [SerializeField] private float minPredictionTime = 0.15f;
    [SerializeField] private float maxPredictionTime = 1.0f;

    [Header("Intercept")]
    [SerializeField] private float minInterceptLeadTime = 0.25f;
    [SerializeField] private float maxInterceptLeadTime = 1.25f;

    [Header("Chaser Commitment")]
    [SerializeField] private float minimumChaserStateTime = 0.5f;

    [Header("Parkour")]
    [SerializeField] private float parkourCheckInterval = 0.15f;

    [Header("Slide")]
    [SerializeField] private float chaserSlideCooldown = 1.5f;
    [SerializeField] private float evaderSlideCooldown = 1.5f;

    [Header("Slide Detection")]
    [SerializeField] private float slideDetectionDistance = 2f;
    [SerializeField] private float slideLowDetectionHeight = 0.55f;
    [SerializeField] private float slideHighDetectionHeight = 1.2f;
    [SerializeField] private LayerMask slideObstacleMask;

    [Header("Evader Drop")]
    [SerializeField] private LayerMask dropLandingMask;
    [SerializeField] private float maximumEvaderDropHeight = 6f;
    [SerializeField] private float dropApproachDistance = 0.6f;

    [Header("Buff/Nerf Intelligence")]
    [SerializeField] private BuffNerfManager buffNerfManager;
    [SerializeField] private CharacterBuffNerf characterBuffNerf;


    // =========================================================
    // AI
    // =========================================================

    private AIContext context;
    private AIChaserController chaserController;
    private AIEvaderController evaderController;
    private AITokenEvaluator tokenEvaluator;
    private AIActionChainPlanner actionChainPlanner;

    // Shared post-Climb recovery state. Both AI roles use the same handling
    // so neither can keep following a stale route after changing elevation.
    private const float PostClimbRecoveryTimeout = 2.5f;
    private bool wasExecutingClimb;
    private bool postClimbRecoveryPending;
    private float postClimbRecoveryTimer;


    // =========================================================
    // LIFECYCLE
    // =========================================================

    private void Awake()
    {
        ResolveLocalReferences();

        if (!ValidateRequiredDependencies())
        {
            enabled = false;
            return;
        }

        context = new AIContext();
        tokenEvaluator = new AITokenEvaluator();
        actionChainPlanner = new AIActionChainPlanner(characterStamina);

        chaserController = new AIChaserController(
            characterMotor,
            tagDetector,
            destinationRepathDistance,
            pathRetryInterval,
            minPredictionTime,
            maxPredictionTime,
            minInterceptLeadTime,
            maxInterceptLeadTime,
            minimumChaserStateTime,
            chaserSlideCooldown,
            parkourCheckInterval,
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            actionChainPlanner
        );

        evaderController = new AIEvaderController(
            characterMotor,
            destinationRepathDistance,
            pathRetryInterval,
            evaderSlideCooldown,
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            transform,
            dropLandingMask,
            maximumEvaderDropHeight,
            dropApproachDistance,
            actionChainPlanner
        );

        // If AIController has an Inspector-assigned opponent, synchronize it.
        // Otherwise preserve any opponent reference already assigned directly
        // on AIPerception until GameplayCharacterSpawner calls SetOpponent().
        if (opponentTransform != null)
            perception.SetOpponent(opponentTransform, opponentMotor);
    }

    private void Update()
    {
        if (GameplayInputLock.IsLocked)
        {
            actionController.SetMovementIntent(default);
            return;
        }

        UpdateContext();

        bool recoveringFromClimb = UpdatePostClimbRecovery();

        if (!recoveringFromClimb)
            UpdateAI();

        actionController.TickMovement();
    }


    // =========================================================
    // INITIALIZATION / VALIDATION
    // =========================================================

    private void ResolveLocalReferences()
    {
        if (characterRole == null)
            characterRole = GetComponent<CharacterRole>();

        if (characterMotor == null)
            characterMotor = GetComponent<CharacterMotor>();

        if (characterStamina == null)
            characterStamina = GetComponent<CharacterStamina>();

        if (actionRuntime == null)
            actionRuntime = GetComponent<CharacterActionRuntime>();

        if (actionController == null)
            actionController = GetComponent<CharacterActionController>();

        if (perception == null)
            perception = GetComponent<AIPerception>();

        if (tagDetector == null)
            tagDetector = GetComponent<CharacterTagDetector>();

        if (characterBuffNerf == null)
            characterBuffNerf = GetComponent<CharacterBuffNerf>();

        if (buffNerfManager == null)
            buffNerfManager = FindFirstObjectByType<BuffNerfManager>();

        if (opponentTransform != null && opponentMotor == null)
            opponentMotor = opponentTransform.GetComponent<CharacterMotor>();
    }

    private bool ValidateRequiredDependencies()
    {
        bool valid = true;

        if (characterRole == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | CharacterRole is missing.", this);
            valid = false;
        }

        if (characterMotor == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | CharacterMotor is missing.", this);
            valid = false;
        }

        if (characterStamina == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | CharacterStamina is missing.", this);
            valid = false;
        }

        if (actionRuntime == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | CharacterActionRuntime is missing.", this);
            valid = false;
        }

        if (actionController == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | CharacterActionController is missing.", this);
            valid = false;
        }

        if (perception == null)
        {
            Debug.LogError("AI INITIALIZATION FAILED | AIPerception is missing.", this);
            valid = false;
        }

        if (tagDetector == null)
        {
            // Chaser can still navigate, but cannot perform its tag action.
            Debug.LogWarning("AI INITIALIZATION WARNING | CharacterTagDetector is missing. Chaser tagging will be unavailable.", this);
        }

        return valid;
    }


    // =========================================================
    // CONTEXT
    // =========================================================

    private void UpdateContext()
    {
        context.Update(
            characterMotor,
            characterStamina,
            actionRuntime,
            characterRole,

            perception.OpponentVisible,
            perception.OpponentPosition,
            perception.OpponentVelocity,
            perception.LastKnownOpponentPosition,
            perception.LastKnownOpponentVelocity,
            perception.TimeSinceOpponentSeen
        );
    }


    // =========================================================
    // OPPONENT
    // =========================================================

    public void SetOpponent(
        Transform opponent,
        CharacterMotor opponentCharacterMotor)
    {
        opponentTransform = opponent;
        opponentMotor = opponentCharacterMotor;

        if (opponentTransform != null && opponentMotor == null)
            opponentMotor = opponentTransform.GetComponent<CharacterMotor>();

        if (perception != null)
        {
            perception.SetOpponent(
                opponentTransform,
                opponentMotor
            );
        }
    }


    // =========================================================
    // AI
    // =========================================================

    private bool UpdatePostClimbRecovery()
    {
        if (context.IsExecutingAction)
        {
            if (context.CurrentParkourActionType == ParkourActionType.Climb)
                wasExecutingClimb = true;

            return false;
        }

        // Detect the first frame after a Climb action has finished.
        if (wasExecutingClimb)
        {
            wasExecutingClimb = false;
            postClimbRecoveryPending = true;
            postClimbRecoveryTimer = 0f;

            InvalidateActiveRoleNavigation();

            // Do not issue a new route while the character is still completing
            // the landing portion of the Climb.
            actionController.SetMovementIntent(
                new CharacterMovementIntent(
                    Vector3.zero,
                    false,
                    Vector2.zero));

            return true;
        }

        if (!postClimbRecoveryPending)
            return false;

        if (context.IsGrounded)
        {
            postClimbRecoveryPending = false;
            postClimbRecoveryTimer = 0f;

            // The route was cleared when Climb ended. The active role can now
            // calculate a fresh path from its actual landing position.
            return false;
        }

        postClimbRecoveryTimer += Time.deltaTime;

        if (postClimbRecoveryTimer < PostClimbRecoveryTimeout)
        {
            actionController.SetMovementIntent(
                new CharacterMovementIntent(
                    Vector3.zero,
                    false,
                    Vector2.zero));

            return true;
        }

        Debug.LogWarning(
            $"AI POST-CLIMB RECOVERY TIMEOUT | " +
            $"Role={characterRole.CurrentRole} | " +
            $"Position={context.Position} | " +
            $"VerticalVelocity={context.Velocity.y:F2} | " +
            $"Elapsed={postClimbRecoveryTimer:F2}. " +
            "Resuming navigation with a fresh route.",
            this);

        postClimbRecoveryPending = false;
        postClimbRecoveryTimer = 0f;

        // Avoid a permanent movement lock if the grounded flag does not
        // recover. The route has already been invalidated, so role logic
        // will attempt to build a fresh route from the current position.
        return false;
    }

    private void InvalidateActiveRoleNavigation()
    {
        switch (characterRole.CurrentRole)
        {
            case CharacterRoleType.Chaser:
                chaserController?.InvalidateNavigationAfterClimb();
                break;

            case CharacterRoleType.Evader:
                evaderController?.InvalidateNavigationAfterClimb();
                break;
        }

        tokenEvaluator?.CancelPursuit();
    }

    private void UpdateAI()
    {
        switch (characterRole.CurrentRole)
        {
            case CharacterRoleType.Chaser:
                chaserController.Update(context, actionController);

                if (chaserController.CanDivertForToken(context))
                {
                    tokenEvaluator?.Update(
                        context,
                        actionController,
                        buffNerfManager,
                        characterBuffNerf);
                }
                else
                {
                    tokenEvaluator?.CancelPursuit();
                }

                break;

            case CharacterRoleType.Evader:
                evaderController.Update(context, actionController);

                if (evaderController.CanDivertForToken)
                {
                    tokenEvaluator?.Update(
                        context,
                        actionController,
                        buffNerfManager,
                        characterBuffNerf);
                }
                else
                {
                    tokenEvaluator?.CancelPursuit();
                }

                break;
        }
    }

    public void ResetForNewRound()
    {
        wasExecutingClimb = false;
        postClimbRecoveryPending = false;
        postClimbRecoveryTimer = 0f;

        if (chaserController != null)
            chaserController.ResetForNewRound();

        if (evaderController != null)
            evaderController.ResetForNewRound();

        if (perception != null)
            perception.ResetForNewRound();

        if (tokenEvaluator != null)
            tokenEvaluator.ResetForNewRound();

        if (actionChainPlanner != null)
            actionChainPlanner.ResetForNewRound();

        if (context != null)
            context.ResetForNewRound();

        if (actionController != null)
            actionController.SetMovementIntent(default);

    }
}
