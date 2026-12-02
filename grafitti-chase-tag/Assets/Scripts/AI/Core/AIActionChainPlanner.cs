using UnityEngine;

public class AIActionChainPlanner
{
    private enum ChainState
    {
        None,
        WaitingForJump,
        WaitingForClimb,
        SprintingToSlide,
        WaitingForSlide,
        SprintingToVault,
        WaitingForVault
    }

    private readonly CharacterStamina stamina;

    private ChainState state;
    private Vector3 climbInteractionPosition;
    private float plannedSlideBaseCost;
    private float sprintSlideStartTime;
    private float plannedVaultBaseCost;
    private float sprintVaultStartTime;
    private Vector3 vaultDirection;

    private bool jumpActionObserved;
    private bool climbActionObserved;

    private float chainStartTime;
    private float lastClimbCheckTime;
    private float lastInsufficientStaminaLogTime;
    private float plannedClimbBaseCost;

    private const float JumpToClimbTimeout = 1.5f;
    private const float ChainTimeout = 3f;
    private const float ClimbCheckInterval = 0.05f;
    private const float SlideTriggerDistance = 1.15f;
    private const float SprintSlideTimeout = 4f;
    private const float SprintCostSafetyFactor = 1.25f;
    private const float VaultTriggerDistance = 1.15f;
    private const float SprintVaultTimeout = 4f;

    public bool IsActive => state != ChainState.None;

    public string CurrentChain =>
        !IsActive ? "None" :
        state == ChainState.SprintingToSlide || state == ChainState.WaitingForSlide
            ? "Sprint -> Slide"
            : state == ChainState.SprintingToVault || state == ChainState.WaitingForVault
                ? "Sprint -> Vault"
                : "Jump -> Climb";

    public string CurrentStep =>
        state == ChainState.WaitingForJump
            ? "Jump"
            : state == ChainState.WaitingForClimb
                ? "Climb"
                : state == ChainState.SprintingToSlide
                    ? "Sprint"
                    : state == ChainState.WaitingForSlide
                        ? "Slide"
                        : state == ChainState.SprintingToVault
                            ? "Sprint"
                            : state == ChainState.WaitingForVault
                                ? "Vault"
                                : "None";

    public float PlannedStaminaCost { get; private set; }

    public float AvailableStamina =>
        stamina != null ? stamina.CurrentStamina : 0f;

    public AIActionChainPlanner(CharacterStamina stamina)
    {
        this.stamina = stamina;
    }

    public bool TryStartJumpClimb(
        AIContext context,
        CharacterActionController actionController,
        ParkourTarget climbTarget)
    {
        if (IsActive ||
            context == null ||
            actionController == null ||
            !context.IsGrounded ||
            context.IsExecutingAction ||
            !climbTarget.IsValid)
        {
            return false;
        }

        if (!TryCalculateJumpClimbCost(
                actionController,
                out float totalCost))
        {
            Debug.LogWarning(
                "AI ACTION CHAIN REJECTED | Jump -> Climb | " +
                "Could not retrieve configured action costs.");
            return false;
        }

        PlannedStaminaCost = totalCost;
        float availableBeforeStart = AvailableStamina;

        if (stamina == null || !stamina.CanConsume(totalCost))
        {
            if (Time.time - lastInsufficientStaminaLogTime >= 1f)
            {
                lastInsufficientStaminaLogTime = Time.time;

                Debug.Log(
                    $"AI ACTION CHAIN REJECTED | Jump -> Climb | " +
                    $"Required={totalCost:F1} | " +
                    $"Available={AvailableStamina:F1}");
            }

            return false;
        }

        if (!actionController.TryGetActionStaminaCostPercent(
                CharacterActionType.Climb,
                out float climbCostPercent))
        {
            return false;
        }

        plannedClimbBaseCost =
            climbCostPercent * stamina.MaxStamina;

        if (!actionController.RequestJump())
            return false;

        state = ChainState.WaitingForJump;
        climbInteractionPosition = climbTarget.InteractionPosition;

        jumpActionObserved = false;
        climbActionObserved = false;

        chainStartTime = Time.time;
        lastClimbCheckTime = 0f;

        // Stop sprint consumption immediately while the committed chain runs.
        SetMovementTowardClimb(context, actionController);

        Debug.Log(
            $"AI ACTION CHAIN STARTED | Jump -> Climb | " +
            $"BaseRequired={PlannedStaminaCost:F1} | " +
            $"AvailableBeforeStart={availableBeforeStart:F1}");

        return true;
    }

    public bool Update(
        AIContext context,
        CharacterActionController actionController,
        CharacterMotor characterMotor,
        bool lowObstacleAhead,
        float obstacleDistance)
    {
        if (!IsActive)
            return false;

        if (state == ChainState.SprintingToSlide ||
            state == ChainState.WaitingForSlide)
        {
            return UpdateSprintSlide(
                context, actionController, characterMotor,
                lowObstacleAhead, obstacleDistance);
        }

        if (state == ChainState.SprintingToVault ||
            state == ChainState.WaitingForVault)
        {
            return UpdateSprintVault(context, actionController, characterMotor);
        }

        if (Time.time - chainStartTime >= ChainTimeout)
        {
            Cancel("Chain execution timed out");
            return false;
        }

        if (context.IsExecutingAction)
        {
            if (context.CurrentActionType == CharacterActionType.Jump)
            {
                jumpActionObserved = true;
                state = ChainState.WaitingForJump;
                SetMovementTowardClimb(context, actionController);
                return true;
            }

            if (context.CurrentParkourActionType == ParkourActionType.Climb)
            {
                climbActionObserved = true;
                state = ChainState.WaitingForClimb;
                return true;
            }

            Cancel(
                $"Unexpected action interrupted chain: {context.CurrentActionType}");
            return false;
        }

        if (climbActionObserved)
        {
            Complete();
            return false;
        }

        if (!jumpActionObserved)
        {
            if (Time.time - chainStartTime >= 0.6f)
            {
                Cancel("Jump action did not start");
                return false;
            }

            return true;
        }

        if (context.IsGrounded)
        {
            if (Time.time - chainStartTime >= JumpToClimbTimeout)
            {
                Cancel("Jump did not reach the Climb approach");
                return false;
            }

            SetMovementTowardClimb(context, actionController);
            return true;
        }

        SetMovementTowardClimb(context, actionController);

        if (Time.time - lastClimbCheckTime < ClimbCheckInterval)
            return true;

        lastClimbCheckTime = Time.time;

        if (!actionController.TryFindParkourTarget(
                ParkourActionType.Climb,
                out ParkourTarget target))
        {
            return true;
        }

        climbInteractionPosition = target.InteractionPosition;

        // Recheck the remaining step in case a temporary cost modifier
        // changed while the Jump action was executing.
        if (stamina == null ||
            !stamina.CanConsume(plannedClimbBaseCost))
        {
            Cancel("Remaining Climb cost is no longer affordable");
            return false;
        }

        if (actionController.RequestParkourAction(
                ParkourActionType.Climb,
                target))
        {
            state = ChainState.WaitingForClimb;
            Debug.Log("AI ACTION CHAIN STEP ACCEPTED | Climb");
        }

        return true;
    }


    public bool TryStartSprintSlide(
        AIContext context,
        CharacterActionController actionController,
        CharacterMotor characterMotor,
        float obstacleDistance)
    {
        if (IsActive || context == null || actionController == null ||
            characterMotor == null || !context.IsGrounded ||
            context.IsExecutingAction || !characterMotor.IsSprinting ||
            stamina == null || float.IsInfinity(obstacleDistance))
        {
            return false;
        }

        if (!actionController.TryGetActionStaminaCostPercent(
                CharacterActionType.Slide, out float slideCostPercent))
        {
            return false;
        }

        float speed = Mathf.Max(0.1f, characterMotor.MaxMovementSpeed);
        float estimatedSprintTime =
            Mathf.Max(0f, obstacleDistance - SlideTriggerDistance) / speed;
        float estimatedSprintCost =
            characterMotor.SprintStaminaCostPerSecond *
            estimatedSprintTime * SprintCostSafetyFactor;
        float slideCost = slideCostPercent * stamina.MaxStamina;
        float totalCost = estimatedSprintCost + slideCost;

        PlannedStaminaCost = totalCost;
        if (!stamina.CanConsume(totalCost))
        {
            if (Time.time - lastInsufficientStaminaLogTime >= 1f)
            {
                lastInsufficientStaminaLogTime = Time.time;
                Debug.Log(
                    $"AI ACTION CHAIN REJECTED | Sprint -> Slide | " +
                    $"Required={totalCost:F1} | Available={AvailableStamina:F1}");
            }

            return false;
        }

        plannedSlideBaseCost = slideCost;
        sprintSlideStartTime = Time.time;
        chainStartTime = Time.time;
        state = ChainState.SprintingToSlide;

        Debug.Log(
            $"AI ACTION CHAIN STARTED | Sprint -> Slide | " +
            $"Distance={obstacleDistance:F2} | " +
            $"EstimatedSprint={estimatedSprintCost:F1} | Slide={slideCost:F1} | " +
            $"Total={totalCost:F1}");

        return true;
    }



    public bool TryStartSprintVault(
        AIContext context,
        CharacterActionController actionController,
        CharacterMotor characterMotor,
        ParkourTarget vaultTarget)
    {
        if (IsActive || context == null || actionController == null ||
            characterMotor == null || !context.IsGrounded ||
            context.IsExecutingAction || !vaultTarget.IsValid || stamina == null)
        {
            return false;
        }

        if (!actionController.TryGetActionStaminaCostPercent(
                CharacterActionType.Vault, out float vaultCostPercent))
        {
            return false;
        }

        Vector3 direction = vaultTarget.TargetRotation * Vector3.forward;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return false;
        direction.Normalize();

        float speed = Mathf.Max(0.1f, characterMotor.MaxMovementSpeed);
        float estimatedSprintTime =
            Mathf.Max(0f, vaultTarget.ObstacleDistance - VaultTriggerDistance) / speed;
        float estimatedSprintCost =
            characterMotor.SprintStaminaCostPerSecond *
            estimatedSprintTime * SprintCostSafetyFactor;
        float vaultCost = vaultCostPercent * stamina.MaxStamina;
        float totalCost = estimatedSprintCost + vaultCost;

        PlannedStaminaCost = totalCost;
        if (!stamina.CanConsume(totalCost))
        {
            if (Time.time - lastInsufficientStaminaLogTime >= 1f)
            {
                lastInsufficientStaminaLogTime = Time.time;
                Debug.Log(
                    $"AI ACTION CHAIN REJECTED | Sprint -> Vault | " +
                    $"Required={totalCost:F1} | Available={AvailableStamina:F1}");
            }

            return false;
        }

        plannedVaultBaseCost = vaultCost;
        vaultDirection = direction;
        sprintVaultStartTime = Time.time;
        state = ChainState.SprintingToVault;
        SetMovementTowardVault(actionController);

        Debug.Log(
            $"AI ACTION CHAIN STARTED | Sprint -> Vault | " +
            $"Distance={vaultTarget.ObstacleDistance:F2} | " +
            $"EstimatedSprint={estimatedSprintCost:F1} | Vault={vaultCost:F1} | " +
            $"Total={totalCost:F1}");

        return true;
    }

    private bool UpdateSprintVault(
        AIContext context,
        CharacterActionController actionController,
        CharacterMotor characterMotor)
    {
        if (Time.time - sprintVaultStartTime >= SprintVaultTimeout)
        {
            Cancel("Sprint -> Vault timed out");
            return false;
        }

        if (context.IsExecutingAction)
        {
            if (context.CurrentParkourActionType == ParkourActionType.Vault)
            {
                state = ChainState.WaitingForVault;
                return true;
            }

            Cancel($"Unexpected action interrupted Sprint -> Vault: {context.CurrentActionType}");
            return false;
        }

        if (state == ChainState.WaitingForVault)
        {
            CompleteSprintVault();
            return false;
        }

        if (!characterMotor.IsSprinting)
        {
            SetMovementTowardVault(actionController);
            return true;
        }

        if (!actionController.TryFindParkourTarget(
                ParkourActionType.Vault, vaultDirection, out ParkourTarget target))
        {
            Cancel("Vault opportunity is no longer valid");
            return false;
        }

        if (target.ObstacleDistance > VaultTriggerDistance)
        {
            SetMovementTowardVault(actionController);
            return true;
        }

        if (stamina == null || !stamina.CanConsume(plannedVaultBaseCost))
        {
            Cancel("Remaining Vault cost is no longer affordable");
            return false;
        }

        if (!actionController.RequestParkourAction(ParkourActionType.Vault, target))
        {
            Cancel("Vault request was rejected by the action system");
            return false;
        }

        state = ChainState.WaitingForVault;
        Debug.Log("AI ACTION CHAIN STEP ACCEPTED | Vault");
        return true;
    }

    private void SetMovementTowardVault(CharacterActionController actionController)
    {
        actionController.SetMovementIntent(
            new CharacterMovementIntent(vaultDirection, true, Vector2.up));
    }

    private void CompleteSprintVault()
    {
        Debug.Log(
            $"AI ACTION CHAIN COMPLETED | Sprint -> Vault | " +
            $"PlannedCost={PlannedStaminaCost:F1}");
        Reset();
    }

    private bool UpdateSprintSlide(
        AIContext context,
        CharacterActionController actionController,
        CharacterMotor characterMotor,
        bool lowObstacleAhead,
        float obstacleDistance)
    {
        if (Time.time - sprintSlideStartTime >= SprintSlideTimeout)
        {
            Cancel("Sprint -> Slide timed out");
            return false;
        }

        if (context.IsExecutingAction)
        {
            if (context.CurrentActionType == CharacterActionType.Slide ||
                context.CurrentParkourActionType == ParkourActionType.Slide)
            {
                state = ChainState.WaitingForSlide;
                return true;
            }

            Cancel($"Unexpected action interrupted Sprint -> Slide: {context.CurrentActionType}");
            return false;
        }

        if (state == ChainState.WaitingForSlide)
        {
            CompleteSprintSlide();
            return false;
        }

        if (!lowObstacleAhead)
        {
            Cancel("Slide obstacle no longer detected");
            return false;
        }

        if (!characterMotor.IsSprinting)
        {
            Cancel("Sprint stopped before Slide range");
            return false;
        }

        if (obstacleDistance > SlideTriggerDistance)
            return true;

        if (stamina == null || !stamina.CanConsume(plannedSlideBaseCost))
        {
            Cancel("Remaining Slide cost is no longer affordable");
            return false;
        }

        if (!actionController.RequestSlide())
        {
            Cancel("Slide request was rejected by the action system");
            return false;
        }

        state = ChainState.WaitingForSlide;
        Debug.Log("AI ACTION CHAIN STEP ACCEPTED | Slide");
        return true;
    }

    private void CompleteSprintSlide()
    {
        Debug.Log(
            $"AI ACTION CHAIN COMPLETED | Sprint -> Slide | " +
            $"PlannedCost={PlannedStaminaCost:F1}");
        Reset();
    }

    private bool TryCalculateJumpClimbCost(
        CharacterActionController actionController,
        out float totalCost)
    {
        totalCost = 0f;

        if (stamina == null ||
            !actionController.TryGetActionStaminaCostPercent(
                CharacterActionType.Jump,
                out float jumpCostPercent) ||
            !actionController.TryGetActionStaminaCostPercent(
                CharacterActionType.Climb,
                out float climbCostPercent))
        {
            return false;
        }

        totalCost =
            (jumpCostPercent + climbCostPercent) *
            stamina.MaxStamina;

        return true;
    }

    private void SetMovementTowardClimb(
        AIContext context,
        CharacterActionController actionController)
    {
        Vector3 direction =
            climbInteractionPosition - context.Position;

        direction.y = 0f;

        if (direction.sqrMagnitude <= 0.001f)
            return;

        direction.Normalize();

        actionController.SetMovementIntent(
            new CharacterMovementIntent(
                direction,
                false,
                Vector2.up));
    }

    private void Complete()
    {
        Debug.Log(
            $"AI ACTION CHAIN COMPLETED | Jump -> Climb | " +
            $"PlannedCost={PlannedStaminaCost:F1}");

        Reset();
    }

    private void Cancel(string reason)
    {
        Debug.LogWarning(
            $"AI ACTION CHAIN CANCELLED | {CurrentChain} | {reason}");

        Reset();
    }

    public void ResetForNewRound()
    {
        Reset();
        lastInsufficientStaminaLogTime = 0f;
    }

    private void Reset()
    {
        state = ChainState.None;
        climbInteractionPosition = Vector3.zero;

        jumpActionObserved = false;
        climbActionObserved = false;

        chainStartTime = 0f;
        lastClimbCheckTime = 0f;
        PlannedStaminaCost = 0f;
        plannedClimbBaseCost = 0f;
        plannedSlideBaseCost = 0f;
        sprintSlideStartTime = 0f;
        plannedVaultBaseCost = 0f;
        sprintVaultStartTime = 0f;
        vaultDirection = Vector3.zero;
    }
}
