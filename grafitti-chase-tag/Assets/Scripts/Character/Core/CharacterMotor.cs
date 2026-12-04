using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class CharacterMotor : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private MovementSettings settings;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private CharacterStamina stamina;
    [SerializeField] private CharacterActionRuntime actionRuntime;
    [SerializeField] private Animator animator;
    [SerializeField] private CharacterBuffNerf buffNerf;
    [SerializeField] private CharacterActionController actionController;
    [SerializeField] private CharacterVFXController vfxController;

    [Header("Wall Rebound")]
    [SerializeField] private LayerMask wallReboundLayers;

    public float ColliderRadius =>
        characterController != null
            ? characterController.radius
            : 0f;

    public float SlideColliderRadius =>
        standingColliderRadius > 0f
            ? Mathf.Clamp(
                standingColliderRadius * slideColliderRadiusMultiplier,
                0.05f,
                standingColliderRadius)
            : ColliderRadius;

    public float SlideColliderWorldRadius =>
        SlideColliderRadius * Mathf.Max(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.z));

    public float ColliderHeight =>
        characterController != null
            ? characterController.height
            : 0f;

    public Vector3 ColliderCenter =>
        characterController != null
            ? characterController.center
            : Vector3.zero;

    [Header("Slide Collider")]
    [SerializeField, Min(0.1f)]
    private float slideColliderHeight = 1.0f;

    [SerializeField, Range(0.5f, 1f)]
    [Tooltip("Reduces the CharacterController radius during Slide so the AI can fit through tighter gaps.")]
    private float slideColliderRadiusMultiplier = 0.85f;

    [Header("Post-Action Ground Recovery")]
    [SerializeField, Min(0f)]
    private float postActionGroundRecoveryDistance = 0.75f;

    [SerializeField, Min(0f)]
    private float postActionGroundRecoveryTolerance = 0.02f;

    [SerializeField, Min(0f)]
    private float postActionGroundClearance = 0.015f;

    [Header("Slide Movement Runtime")]
    private Vector3 slideForwardDirection;

    private float activeSlideInitialSpeed;
    private float activeSlidePeakSpeed;
    private float activeSlideExitSpeed;

    private float activeSlideAcceleration;
    private float activeSlideDeceleration;
    private float activeSlideRecoveryRate;

    private float activeSlideCurrentSpeed;

    private bool slideExitAnimationCompleted;

    private bool slideLoopStarted;
    private bool slideExitStarted;

    private float standingColliderHeight;
    private float standingColliderRadius;
    private Vector3 standingColliderCenter;
    private Collider lastSlideRestoreBlocker;
    private bool pendingPostActionGroundRecovery;
    private bool pendingStandingColliderRestore;
    private float nextColliderRestoreCheckTime;
    private const float ColliderRestoreCheckInterval = 0.15f;

    public bool IsSliding { get; private set; }

    private CharacterController characterController;

    private Vector3 horizontalVelocity;
    private float verticalVelocity;

    private bool isGrounded;
    private bool isJumping;

    private float currentSprintSpeed;
    private Vector3 lastWallNormal;
    private bool hasWallContact;
    private Vector3 lastWallContactPoint;
    private float lastWallReboundTime = -Mathf.Infinity;
    private Vector3 lastPhysicalHorizontalVelocity;

    // Prevent a Slide or parkour action from chaining directly into
    // an automatic Wall Rebound while its momentum is still contacting a wall.
    private bool wallReboundSuppressedByAction;
    private bool wallReboundAwaitingWallSeparation;
    private Vector3 wallReboundFacingDirection;
    private bool hasWallReboundFacingDirection;
    private bool isValidWallReboundSurface;

    public bool IsSprinting { get; private set; }

    public Vector2 MovementInput { get; private set; }

    public float LocomotionAnimationValue { get; private set; }

    public bool CanAttemptClimb
    {
        get
        {
            return !IsGrounded;
        }
    }

    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;
    public Vector3 HorizontalVelocity => horizontalVelocity;
    public float HorizontalSpeed => horizontalVelocity.magnitude;
    public float VerticalVelocity => verticalVelocity;
    public float Gravity => settings != null ? settings.gravity : 0f;
    public float MaxMovementSpeed =>
        settings != null
            ? settings.sprintSpeed *
            (buffNerf != null
                ? buffNerf.GetMultiplier(
                        BuffNerfEffectType.SpeedMultiplier)
                : 1f)
            : 0f;
    public float SprintStaminaCostPerSecond =>
        settings != null && stamina != null
            ? stamina.MaxStamina * settings.sprintStaminaPercentPerSecond
            : 0f;
    public bool IsGrounded => isGrounded;
    public bool IsJumping => isJumping;
    public float JumpStaminaCost =>
        settings != null && stamina != null
            ? stamina.MaxStamina * settings.jumpStaminaCostPercent
            : 0f;


    private void Awake()
    {
        characterController =
            GetComponent<CharacterController>();

        standingColliderHeight =
            characterController.height;

        standingColliderRadius =
            characterController.radius;

        standingColliderCenter =
            characterController.center;

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        if (stamina == null)
        {
            stamina = GetComponent<CharacterStamina>();
        }

        if (actionRuntime == null)
        {
            actionRuntime = GetComponent<CharacterActionRuntime>();
        }

        currentSprintSpeed = settings != null
            ? settings.runSpeed
            : 0f;

        if (buffNerf == null)
        {
            buffNerf = GetComponent<CharacterBuffNerf>();
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (actionController == null)
        {
            actionController =
                GetComponent<CharacterActionController>();
        }

        if (vfxController == null)
            vfxController = GetComponent<CharacterVFXController>();

        if (actionRuntime != null)
        {
            actionRuntime.ActionStarted += OnCharacterActionStarted;
            actionRuntime.ActionCompleted += OnCharacterActionCompleted;
        }
    }

    private void OnDestroy()
    {
        if (actionRuntime != null)
        {
            actionRuntime.ActionStarted -= OnCharacterActionStarted;
            actionRuntime.ActionCompleted -= OnCharacterActionCompleted;
        }
    }

    private void OnCharacterActionStarted()
    {
        if (actionRuntime == null)
            return;

        bool isSlide =
            actionRuntime.CurrentActionType ==
            CharacterActionType.Slide;

        bool isParkour =
            actionRuntime.CurrentParkourActionType !=
            ParkourActionType.None;

        if (isSlide || isParkour)
        {
            wallReboundSuppressedByAction = true;
            wallReboundAwaitingWallSeparation = false;
        }
    }

    private void OnCharacterActionCompleted()
    {
        if (wallReboundSuppressedByAction)
            wallReboundAwaitingWallSeparation = true;
    }

    public void Tick(Vector2 movementInput, bool sprintHeld)
    {
        MovementInput = movementInput;

        UpdateSlideCollider();

        if (settings == null)
            return;

        UpdateGroundedState();

        UpdateSlideMovement();

        bool actionExecuting =
            actionRuntime != null &&
            actionRuntime.IsExecuting;

        bool actionControlsNormalMovement =
            actionExecuting &&
            (actionRuntime.CurrentMotionType == ActionMotionType.RootMotion ||
            actionRuntime.CurrentMotionType == ActionMotionType.TargetMatch ||
            actionRuntime.CurrentMotionType == ActionMotionType.Hybrid ||
            actionRuntime.CurrentMotionType == ActionMotionType.Specialized);

        if (!actionControlsNormalMovement)
        {
            if (!IsSlideMovementActive() &&
                !IsWallReboundActionActive())
            {
                Vector3 worldDirection =
                    GetCameraRelativeDirection(movementInput);

                HandleHorizontalMovement(
                    worldDirection,
                    sprintHeld
                );
            }

            UpdateWallReboundRotation();

            HandleVerticalMovement();
            ApplyMovement();
        }
    }

    public void TickWorldDirection(
        Vector3 worldDirection,
        bool sprintHeld,
        Vector2 movementInput,
        bool faceCameraDirection,
        Vector3 lookDirection,
        bool hasLookDirection)
    {
        if (settings == null)
            return;

        MovementInput = movementInput;

        UpdateSlideCollider();

        UpdateGroundedState();

        UpdateSlideMovement();

        bool actionExecuting =
            actionRuntime != null &&
            actionRuntime.IsExecuting;

        bool actionControlsNormalMovement =
            actionExecuting &&
            (actionRuntime.CurrentMotionType == ActionMotionType.RootMotion ||
            actionRuntime.CurrentMotionType == ActionMotionType.TargetMatch ||
            actionRuntime.CurrentMotionType == ActionMotionType.Hybrid ||
            actionRuntime.CurrentMotionType == ActionMotionType.Specialized);

        if (actionControlsNormalMovement)
        {
            return;
        }

        if (!IsSlideMovementActive() &&
            !IsWallReboundActionActive())
        {
            HandleHorizontalMovement(
                worldDirection,
                sprintHeld,
                faceCameraDirection,
                lookDirection,
                hasLookDirection
            );
        }

        UpdateWallReboundRotation();

        HandleVerticalMovement();
        ApplyMovement();
    }

    private bool IsSlideMovementActive()
    {
        if (!IsSliding)
            return false;

        // Keep normal movement disabled while the Slide action runs.
        if (IsSlideActionActive())
            return true;

        // Wait until the Exit animation has started.
        if (!slideExitStarted || animator == null)
            return true;

        // Do not resume movement during the Exit transition.
        if (animator.IsInTransition(0))
            return true;

        AnimatorStateInfo currentState =
            animator.GetCurrentAnimatorStateInfo(0);

        // Slide movement is finished when Exit has completed.
        return currentState.IsName(SlideExitState) &&
            currentState.normalizedTime < 1f;
    }

    public void SetMovementInput(Vector2 movementInput)
    {
        MovementInput = movementInput;
    }

    public Vector3 GetWorldDirection(Vector2 movementInput)
    {
        return GetCameraRelativeDirection(movementInput);
    }

    // =========================================================
    // JUMP
    // =========================================================

    public bool PerformJump()
    {
        if (!isGrounded)
            return false;

        verticalVelocity =
            Mathf.Sqrt(
                settings.jumpHeight *
                -2f *
                settings.gravity
            );

        isJumping = true;

        return true;
    }

    private const string SlideStartState =
    "Armature|Slide_Start";

    private const string SlideLoopState =
        "Armature|Slide_Loop";

    private const string SlideExitState =
        "Armature|Slide_Exit";

    private void UpdateSlideCollider()
    {
        if (!IsSliding)
            return;

        bool slideActionActive =
            actionRuntime != null &&
            actionRuntime.IsExecuting &&
            actionRuntime.CurrentActionType ==
                CharacterActionType.Slide;

        if (slideActionActive)
            return;

        if (animator == null)
        {
            TryEndSlide();
            return;
        }

        bool isTransitioning = animator.IsInTransition(0);

        AnimatorStateInfo currentState =
            animator.GetCurrentAnimatorStateInfo(0);

        // Check whether Slide Exit has completed.
        if (currentState.IsName(SlideExitState) &&
            currentState.normalizedTime >= 1f)
        {
            slideExitAnimationCompleted = true;
        }

        // Also inspect the previous state during the transition
        // away from Slide Exit.
        if (isTransitioning)
        {
            AnimatorStateInfo nextState =
                animator.GetNextAnimatorStateInfo(0);

            if (currentState.IsName(SlideExitState) &&
                currentState.normalizedTime >= 1f &&
                !nextState.IsName(SlideExitState))
            {
                slideExitAnimationCompleted = true;
            }

            return;
        }

        if (slideExitAnimationCompleted)
        {
            TryEndSlide();
        }
    }

    // =========================================================
    // GROUND
    // =========================================================

    private void UpdateGroundedState()
    {
        isGrounded =
            characterController.isGrounded;

        if (isGrounded &&
            verticalVelocity < 0f)
        {
            verticalVelocity =
                settings.groundedVerticalVelocity;
        }
    }

    // =========================================================
    // MOVEMENT
    // =========================================================

    private void HandleHorizontalMovement(
        Vector3 desiredDirection,
        bool sprintHeld,
        bool faceCameraDirection = true,
        Vector3 lookDirection = default,
        bool hasLookDirection = false)
    {
        desiredDirection.y = 0f;

        float inputAmount =
            Mathf.Clamp01(MovementInput.magnitude);

        bool movingForward =
            MovementInput.y > 0.1f;

        bool canSprint =
            sprintHeld &&
            movingForward &&
            inputAmount > 0.1f &&
            stamina != null &&
            !stamina.IsEmpty;

        IsSprinting = canSprint;

        float targetSpeed;

        if (canSprint)
        {
            currentSprintSpeed =
                Mathf.MoveTowards(
                    currentSprintSpeed,
                    settings.sprintSpeed,
                    settings.sprintSpeedIncrease * Time.deltaTime
                );

            targetSpeed = currentSprintSpeed;

            LocomotionAnimationValue = 2f;

            stamina.ConsumeOverTime(
                stamina.MaxStamina *
                settings.sprintStaminaPercentPerSecond
            );
        }
        else if (inputAmount > 0.01f)
        {
            currentSprintSpeed = settings.runSpeed;

            targetSpeed = stamina != null && stamina.IsEmpty
                ? settings.runSpeed * 0.6f
                : settings.runSpeed;

            LocomotionAnimationValue = 1f;
        }
        else
        {
            currentSprintSpeed = settings.runSpeed;

            targetSpeed = 0f;
            LocomotionAnimationValue = 0f;
        }

        float speedMultiplier = buffNerf != null
            ? buffNerf.GetMultiplier(
                BuffNerfEffectType.SpeedMultiplier)
            : 1f;

        targetSpeed *= speedMultiplier;

        float controlMultiplier =
            isGrounded
                ? 1f
                : settings.airControl;

        Vector3 targetVelocity =
            desiredDirection *
            targetSpeed *
            inputAmount *
            controlMultiplier;

        float responseRate;

        if (targetVelocity.sqrMagnitude >
            horizontalVelocity.sqrMagnitude)
        {
            responseRate =
                settings.acceleration;
        }
        else
        {
            responseRate =
                settings.deceleration;
        }

        horizontalVelocity =
            Vector3.MoveTowards(
                horizontalVelocity,
                targetVelocity,
                responseRate *
                Time.deltaTime
            );

        if (hasLookDirection &&
            lookDirection.sqrMagnitude > 0.001f)
        {
            // AI navigation direction and facing direction are independent:
            // follow the NavMesh waypoint while looking toward the Player.
            RotateTowards(lookDirection);
        }
        else if (desiredDirection.sqrMagnitude > 0.001f)
        {
            if (faceCameraDirection)
            {
                RotateTowardsCamera();
            }
            else
            {
                RotateTowards(desiredDirection);
            }
        }
    }

    private Vector3 GetCameraRelativeDirection(Vector2 input)
    {
        if (cameraTransform == null)
        {
            if (Mathf.Abs(input.y) > 0.1f)
            {
                return new Vector3(
                    0f,
                    0f,
                    Mathf.Sign(input.y)
                );
            }

            return new Vector3(
                Mathf.Sign(input.x),
                0f,
                0f
            );
        }

        Vector3 cameraForward = cameraTransform.forward;
        Vector3 cameraRight = cameraTransform.right;

        cameraForward.y = 0f;
        cameraRight.y = 0f;

        cameraForward.Normalize();
        cameraRight.Normalize();

        // Forward/backward has priority over strafing.
        if (input.y > 0.1f)
        {
            return cameraForward;
        }

        if (input.y < -0.1f)
        {
            return -cameraForward;
        }

        if (input.x > 0.1f)
        {
            return cameraRight;
        }

        if (input.x < -0.1f)
        {
            return -cameraRight;
        }

        return Vector3.zero;
    }

    private void RotateTowards(
        Vector3 direction)
    {
        Quaternion targetRotation =
            Quaternion.LookRotation(direction);

        transform.rotation =
            Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                settings.rotationSpeed *
                Time.deltaTime
            );
    }

    private void UpdateWallReboundRotation()
    {
        if (!IsWallReboundActionActive())
        {
            hasWallReboundFacingDirection = false;
            return;
        }

        if (!hasWallReboundFacingDirection)
            return;

        RotateTowards(wallReboundFacingDirection);
    }

    private void RotateTowardsCamera()
    {
        if (cameraTransform == null)
            return;

        Vector3 cameraForward =
            cameraTransform.forward;

        cameraForward.y = 0f;

        if (cameraForward.sqrMagnitude <
            0.001f)
        {
            return;
        }

        cameraForward.Normalize();

        RotateTowards(
            cameraForward
        );
    }

    public void SetParkourColliderVerticalOffset(float offset)
    {
        if (characterController == null)
            return;

        Vector3 targetCenter = standingColliderCenter;
        targetCenter.y += offset;

        characterController.center = targetCenter;
    }

    public void ResetParkourColliderVerticalOffset()
    {
        if (characterController == null || IsSliding)
            return;

        // During an active parkour action this is a setup/reset call.
        // Do not switch collider height while the action is still moving.
        if (actionRuntime != null && actionRuntime.IsExecuting)
        {
            characterController.center = standingColliderCenter;
            return;
        }

        TryRestoreStandingColliderOrDefer();
    }

    private bool IsSlideActionActive()
    {
        return IsSliding &&
            actionRuntime != null &&
            actionRuntime.IsExecuting &&
            actionRuntime.CurrentActionType ==
                CharacterActionType.Slide;
    }

    private void UpdateSlideMovement()
    {
        if (!IsSliding || animator == null)
            return;

        AnimatorStateInfo currentState =
            animator.GetCurrentAnimatorStateInfo(0);

        bool isTransitioning = animator.IsInTransition(0);

        AnimatorStateInfo nextState =
            isTransitioning
                ? animator.GetNextAnimatorStateInfo(0)
                : currentState;

        bool inSlideStart =
            currentState.IsName(SlideStartState);

        bool transitioningToStart =
            isTransitioning &&
            nextState.IsName(SlideStartState);

        bool transitioningToLoop =
            isTransitioning &&
            nextState.IsName(SlideLoopState);

        bool inSlideLoop =
            currentState.IsName(SlideLoopState);

        bool transitioningToExit =
            isTransitioning &&
            nextState.IsName(SlideExitState);

        bool inSlideExit =
            currentState.IsName(SlideExitState);

        // -----------------------------------------
        // SLIDE START: ACCELERATION
        // -----------------------------------------

        if (inSlideStart || transitioningToStart)
        {
            activeSlideCurrentSpeed =
                Mathf.MoveTowards(
                    activeSlideCurrentSpeed,
                    activeSlidePeakSpeed,
                    activeSlideAcceleration * Time.deltaTime
                );
        }

        // -----------------------------------------
        // START -> LOOP
        // -----------------------------------------

        if (transitioningToLoop)
        {
            slideLoopStarted = true;

            activeSlideCurrentSpeed =
                Mathf.MoveTowards(
                    activeSlideCurrentSpeed,
                    activeSlidePeakSpeed,
                    activeSlideAcceleration * Time.deltaTime
                );
        }

        // -----------------------------------------
        // SLIDE LOOP: DECELERATION
        // -----------------------------------------

        if (inSlideLoop)
        {
            if (!slideLoopStarted)
            {
                slideLoopStarted = true;
            }

            activeSlideCurrentSpeed =
                Mathf.MoveTowards(
                    activeSlideCurrentSpeed,
                    activeSlideExitSpeed,
                    activeSlideDeceleration * Time.deltaTime
                );
        }

        // -----------------------------------------
        // LOOP -> EXIT: RECOVER ORIGINAL SPEED
        // -----------------------------------------

        if (transitioningToExit || inSlideExit)
        {
            slideExitStarted = true;

            activeSlideCurrentSpeed =
                Mathf.MoveTowards(
                    activeSlideCurrentSpeed,
                    activeSlideInitialSpeed,
                    activeSlideRecoveryRate * Time.deltaTime
                );
        }

        // -----------------------------------------
        // UPDATE SHARED HORIZONTAL VELOCITY
        // -----------------------------------------

        if (inSlideStart ||
            transitioningToStart ||
            transitioningToLoop ||
            inSlideLoop ||
            transitioningToExit ||
            inSlideExit)
        {
            horizontalVelocity =
                slideForwardDirection * activeSlideCurrentSpeed;
        }
    }

    public bool BeginSlide()
    {
        if (characterController == null)
            return false;

        if (IsSliding)
        {
            Debug.LogWarning(
                "SLIDE START REJECTED | Previous Slide has not finished restoring its collider."
            );

            return false;
        }

        float targetRadius = SlideColliderRadius;
        float minimumHeight = targetRadius * 2f;

        // Never make the Slide capsule taller than the standing capsule.
        // The previous Max-only calculation could leave the collider too
        // tall when the configured Slide height exceeded the standing height.
        float targetHeight = Mathf.Clamp(
            slideColliderHeight,
            minimumHeight,
            standingColliderHeight
        );

        characterController.radius = targetRadius;

        float standingBottom =
            standingColliderCenter.y -
            standingColliderHeight * 0.5f;

        float slideCenterY =
            standingBottom +
            targetHeight * 0.5f;

        characterController.height =
            targetHeight;

        characterController.center =
            new Vector3(
                standingColliderCenter.x,
                slideCenterY,
                standingColliderCenter.z
            );

        Physics.SyncTransforms();
        IsSliding = true;

        // Preserve the character's actual incoming movement direction.
        Vector3 incomingVelocity = horizontalVelocity;
        incomingVelocity.y = 0f;

        activeSlideInitialSpeed = incomingVelocity.magnitude;

        if (incomingVelocity.sqrMagnitude > 0.001f)
        {
            slideForwardDirection = incomingVelocity.normalized;
        }
        else
        {
            slideForwardDirection = transform.forward;
            slideForwardDirection.y = 0f;
            slideForwardDirection.Normalize();
        }

        // Slide now controls horizontal movement independently.
        IsSprinting = false;

        // Read the active Slide action settings.
        CharacterActionData slideData =
            actionRuntime != null
                ? actionRuntime.CurrentActionData
                : null;

        activeSlidePeakSpeed =
            slideData != null
                ? slideData.slidePeakSpeed
                : 8f;

        activeSlideExitSpeed =
            slideData != null
                ? slideData.slideExitSpeed
                : 3f;

        activeSlideAcceleration =
            slideData != null
                ? slideData.slideAcceleration
                : 20f;

        activeSlideDeceleration =
            slideData != null
                ? slideData.slideDeceleration
                : 8f;

        activeSlideRecoveryRate =
            slideData != null
                ? slideData.slideRecoveryRate
                : 12f;

        // Start with the speed captured before Slide.
        activeSlideCurrentSpeed = activeSlideInitialSpeed;

        slideLoopStarted = false;
        slideExitStarted = false;
        slideExitAnimationCompleted = false;

        // Start the existing Slide_Start state explicitly. The action can
        // begin immediately after another action has completed, while the
        // Animator may still be blending out of that previous state. Relying
        // only on the ActionType parameter can leave Slide movement active
        // without ever entering its Start animation.
        if (animator != null)
        {
            animator.CrossFadeInFixedTime(
                SlideStartState,
                0.08f,
                0,
                0f
            );
        }

        return true;
    }

    private void TryEndSlide()
    {
        if (!IsSliding)
            return;

        // End Slide movement independently from collider restoration.
        // If standing is blocked, keep the short capsule temporarily while
        // normal movement and the original velocity continue unchanged.
        bool standingRestored = TryRestoreStandingColliderImmediately();

        if (!standingRestored)
        {
            SetTemporaryLowProfileCollider();
            QueueStandingColliderRestore();
        }

        horizontalVelocity =
            slideForwardDirection * activeSlideInitialSpeed;

        IsSliding = false;

        slideForwardDirection = Vector3.zero;

        activeSlideInitialSpeed = 0f;
        activeSlideCurrentSpeed = 0f;

        activeSlidePeakSpeed = 0f;
        activeSlideExitSpeed = 0f;

        activeSlideAcceleration = 0f;
        activeSlideDeceleration = 0f;
        activeSlideRecoveryRate = 0f;

        slideLoopStarted = false;
        slideExitStarted = false;
        slideExitAnimationCompleted = false;

        if (standingRestored)
            RecoverAfterActionLanding();
    }

    private void TryRestoreStandingColliderOrDefer()
    {
        if (TryRestoreStandingColliderImmediately())
        {
            pendingStandingColliderRestore = false;
            RecoverAfterActionLanding();
            return;
        }

        // Keep the bottom of the temporary capsule aligned with the
        // standing capsule so the character does not pop vertically.
        SetTemporaryLowProfileCollider();
        QueueStandingColliderRestore();
    }

    private bool TryRestoreStandingColliderImmediately()
    {
        if (characterController == null ||
            !characterController.enabled)
            return false;

        if (!HasStandingColliderClearance())
            return false;

        characterController.radius = standingColliderRadius;
        characterController.height = standingColliderHeight;
        characterController.center = standingColliderCenter;
        Physics.SyncTransforms();

        pendingStandingColliderRestore = false;
        return true;
    }

    private bool HasStandingColliderClearance()
    {
        if (characterController == null)
            return false;

        float scaleY = Mathf.Abs(transform.lossyScale.y);
        float scaleXZ = Mathf.Max(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.z)
        );

        float worldHeight = standingColliderHeight * scaleY;
        float worldRadius = standingColliderRadius * scaleXZ;

        float inset = Mathf.Clamp(
            characterController.skinWidth + 0.01f,
            0.01f,
            worldRadius * 0.25f
        );

        float queryRadius = Mathf.Max(0.01f, worldRadius - inset);
        float halfHeight = Mathf.Max(worldHeight * 0.5f, worldRadius);
        float segment = Mathf.Max(0f, halfHeight - worldRadius);

        Vector3 worldCenter =
            transform.TransformPoint(standingColliderCenter);

        Vector3 bottom = worldCenter - transform.up * segment +
            transform.up * inset;

        Vector3 top = worldCenter + transform.up * segment;

        Collider[] overlaps = Physics.OverlapCapsule(
            bottom,
            top,
            queryRadius,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider overlap in overlaps)
        {
            if (overlap == null ||
                overlap == characterController ||
                overlap.transform == transform ||
                overlap.transform.IsChildOf(transform))
                continue;

            return false;
        }

        return true;
    }

    private void SetTemporaryLowProfileCollider()
    {
        if (characterController == null)
            return;

        float targetRadius = SlideColliderRadius;
        float minimumHeight = targetRadius * 2f;
        float targetHeight = Mathf.Clamp(
            slideColliderHeight,
            minimumHeight,
            standingColliderHeight
        );

        characterController.radius = targetRadius;

        float standingBottom =
            standingColliderCenter.y - standingColliderHeight * 0.5f;

        characterController.height = targetHeight;
        characterController.center = new Vector3(
            standingColliderCenter.x,
            standingBottom + targetHeight * 0.5f,
            standingColliderCenter.z
        );

        Physics.SyncTransforms();
    }

    private void QueueStandingColliderRestore()
    {
        pendingStandingColliderRestore = true;
        nextColliderRestoreCheckTime =
            Time.time + ColliderRestoreCheckInterval;
    }

    // =========================================================
    // POST-ACTION GROUND RECOVERY
    // =========================================================

    // Recovery is deferred until LateUpdate so animation root motion and
    // target-matching movement have finished for the current frame.
    public void RecoverAfterActionLanding()
    {
        if (characterController == null ||
            !characterController.enabled ||
            IsSliding ||
            postActionGroundRecoveryDistance <= 0f)
            return;

        pendingPostActionGroundRecovery = true;
    }

    private void LateUpdate()
    {
        if (pendingStandingColliderRestore &&
            !IsSliding &&
            (actionRuntime == null || !actionRuntime.IsExecuting) &&
            Time.time >= nextColliderRestoreCheckTime)
        {
            if (TryRestoreStandingColliderImmediately())
            {
                pendingStandingColliderRestore = false;
                pendingPostActionGroundRecovery = true;
            }
            else
            {
                nextColliderRestoreCheckTime =
                    Time.time + ColliderRestoreCheckInterval;
            }
        }

        if (!pendingPostActionGroundRecovery ||
            pendingStandingColliderRestore)
            return;

        if (IsSliding ||
            (actionRuntime != null && actionRuntime.IsExecuting))
            return;

        pendingPostActionGroundRecovery = false;
        PerformPostActionGroundRecovery();
    }

    private void PerformPostActionGroundRecovery()
    {
        if (characterController == null ||
            !characterController.enabled ||
            IsSliding ||
            postActionGroundRecoveryDistance <= 0f)
            return;

        // Climb can temporarily offset the CharacterController center.
        // Restore the cached standing dimensions before calculating its base.
        characterController.height = standingColliderHeight;
        characterController.center = standingColliderCenter;

        Physics.SyncTransforms();

        float halfHeight = standingColliderHeight * 0.5f;
        float recoveryDistance = postActionGroundRecoveryDistance;
        const float rayMargin = 0.1f;

        // Search from above the character to below its root. This catches
        // the floor even when the capsule has already sunk beneath it.
        Vector3 rayOrigin = transform.position +
            Vector3.up * (halfHeight + recoveryDistance + rayMargin);

        float rayLength =
            halfHeight + (recoveryDistance * 2f) + (rayMargin * 2f);

        RaycastHit[] hits = Physics.RaycastAll(
            rayOrigin,
            Vector3.down,
            rayLength,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        Vector3 standingBottomLocal =
            standingColliderCenter - Vector3.up * halfHeight;

        float standingBottomOffset =
            transform.TransformPoint(standingBottomLocal).y -
            transform.position.y;

        bool foundGround = false;
        RaycastHit bestHit = default;
        float smallestValidCorrection = float.PositiveInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null ||
                hit.collider == characterController ||
                hit.collider.transform == transform ||
                hit.collider.transform.IsChildOf(transform))
                continue;

            // Reject walls and underside surfaces.
            if (Vector3.Dot(hit.normal, Vector3.up) < 0.5f)
                continue;

            float desiredRootY =
                hit.point.y -
                standingBottomOffset +
                postActionGroundClearance;

            float correction = desiredRootY - transform.position.y;

            if (correction <= postActionGroundRecoveryTolerance ||
                correction > recoveryDistance)
                continue;

            // Pick the closest valid upward correction. Overhead surfaces
            // are naturally ignored because they require no upward correction.
            if (correction < smallestValidCorrection)
            {
                smallestValidCorrection = correction;
                bestHit = hit;
                foundGround = true;
            }
        }

        if (!foundGround)
            return;

        float targetRootY =
            bestHit.point.y -
            standingBottomOffset +
            postActionGroundClearance;

        Vector3 correctedPosition = transform.position;
        correctedPosition.y = targetRootY;

        // Reposition while disabled; do not depend on overlap recovery to
        // push a fully penetrated CharacterController out of the floor.
        characterController.enabled = false;
        transform.position = correctedPosition;
        Physics.SyncTransforms();
        characterController.enabled = true;

        verticalVelocity =
            settings != null
                ? settings.groundedVerticalVelocity
                : 0f;

        isGrounded = false;
        isJumping = false;
    }


    // =========================================================
    // GRAVITY
    // =========================================================

    private void HandleVerticalMovement()
    {
        verticalVelocity +=
            settings.gravity *
            Time.deltaTime;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.moveDirection.y < -0.3f)
            return;

        if (Vector3.Dot(hit.normal, Vector3.up) > 0.7f)
            return;

        lastWallNormal = hit.normal;
        lastWallContactPoint = hit.point;
        hasWallContact = true;

        // Only allow Wall Rebound on configured layers.
        isValidWallReboundSurface =
            (wallReboundLayers.value &
            (1 << hit.collider.gameObject.layer)) != 0;
    }

    // =========================================================
    // FINAL MOVEMENT
    // =========================================================

    private void ApplyMovement()
    {
        hasWallContact = false;

        Vector3 movement =
            horizontalVelocity +
            Vector3.up * verticalVelocity;

        Vector3 positionBefore = transform.position;

        CollisionFlags collisionFlags =
            characterController.Move(
                movement * Time.deltaTime
            );

        Vector3 actualDisplacement =
            transform.position - positionBefore;

        Vector3 actualHorizontalDisplacement =
            actualDisplacement;

        actualHorizontalDisplacement.y = 0f;

        // A rejected/cancelled action may never raise ActionCompleted.
        // Clear its temporary lockout when the runtime is no longer executing.
        if (wallReboundSuppressedByAction &&
            !wallReboundAwaitingWallSeparation &&
            (actionRuntime == null || !actionRuntime.IsExecuting))
        {
            wallReboundSuppressedByAction = false;
        }

        // Keep the action lockout until the character has landed and
        // separated from any wall contacted during Slide/parkour. This
        // prevents airborne or leftover action momentum from chaining
        // directly into Rebound.
        if (wallReboundAwaitingWallSeparation &&
            isGrounded &&
            !hasWallContact)
        {
            wallReboundSuppressedByAction = false;
            wallReboundAwaitingWallSeparation = false;
        }

        // Use the physical velocity measured BEFORE this collision.
        Vector3 incomingPhysicalVelocity =
            lastPhysicalHorizontalVelocity;

        if ((collisionFlags & CollisionFlags.Sides) != 0 &&
            hasWallContact)
        {
            Vector3 wallNormal = lastWallNormal;

            float physicalApproachSpeed =
                -Vector3.Dot(
                    incomingPhysicalVelocity,
                    wallNormal
                );

            float physicalApproachAngle =
                Vector3.Angle(
                    incomingPhysicalVelocity,
                    -wallNormal
                );

            bool movingIntoWall =
                physicalApproachSpeed > 0f;

            bool validApproachSpeed =
                physicalApproachSpeed >=
                settings.wallReboundMinSpeed;

            bool validApproachAngle =
                physicalApproachAngle <=
                settings.wallReboundMaxApproachAngle;

            bool cooldownComplete =
                Time.time - lastWallReboundTime >=
                settings.wallReboundCooldown;

            // Automatic Wall Rebound is reserved for normal grounded
            // running/sprinting. Do not trigger it from airborne momentum
            // carried out of Vault, TicTac, or another parkour action.
            bool basicLocomotion =
                isGrounded &&
                MovementInput.sqrMagnitude > 0.01f;

            bool canWallRebound =
                basicLocomotion &&
                !wallReboundSuppressedByAction &&
                isValidWallReboundSurface &&
                validApproachSpeed &&
                movingIntoWall &&
                validApproachAngle &&
                cooldownComplete;

            if (canWallRebound)
            {
                Vector3 reboundDirection =
                    Vector3.Reflect(
                        incomingPhysicalVelocity,
                        wallNormal
                    );

                reboundDirection.y = 0f;

                if (reboundDirection.sqrMagnitude < 0.001f)
                {
                    reboundDirection = wallNormal;
                }

                reboundDirection.Normalize();

                bool actionStarted =
                    actionController != null &&
                    actionController.RequestAction(
                        new CharacterActionRequest(
                            CharacterActionType.WallRebound
                        )
                    );

                if (actionStarted)
                {
                    vfxController?.PlayTargetContactShockwave(
                        lastWallContactPoint +
                        lastWallNormal.normalized * 0.15f,
                        lastWallNormal
                    );

                    horizontalVelocity =
                        reboundDirection *
                        settings.wallReboundSpeed;

                    // Store the direction the character should face.
                    wallReboundFacingDirection = reboundDirection;
                    hasWallReboundFacingDirection = true;

                    lastWallReboundTime = Time.time;
                }
            }
            else
            {
                // Remove only the velocity pushing into the wall.
                // Preserve tangential movement.
                float velocityIntoWall =
                    Vector3.Dot(
                        horizontalVelocity,
                        wallNormal
                    );

                if (velocityIntoWall < 0f)
                {
                    horizontalVelocity -=
                        wallNormal * velocityIntoWall;
                }
            }
        }

        // Always measure actual displacement, including while
        // touching a wall. This allows the cache to recover after
        // a rebound without counting blocked movement as speed.
        lastPhysicalHorizontalVelocity =
            actualHorizontalDisplacement /
            Mathf.Max(Time.deltaTime, 0.0001f);

        lastPhysicalHorizontalVelocity.y = 0f;

        isGrounded =
            (collisionFlags & CollisionFlags.Below) != 0;

        if (isGrounded && verticalVelocity <= 0f)
        {
            isJumping = false;
        }
    }

    private bool IsWallReboundActionActive()
    {
        return actionRuntime != null &&
            actionRuntime.IsExecuting &&
            actionRuntime.CurrentActionType ==
                CharacterActionType.WallRebound;
    }

    public void StopHorizontalMovement()
    {
        horizontalVelocity = Vector3.zero;
    }

    public void StopForRoundTransition()
    {
        // Cancel any remaining horizontal and vertical movement.
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;

        MovementInput = Vector2.zero;
        IsSprinting = false;
        LocomotionAnimationValue = 0f;

        isJumping = false;

        wallReboundSuppressedByAction = false;
        wallReboundAwaitingWallSeparation = false;

        // Restore the standing collider if Slide was interrupted.
        if (IsSliding)
        {
            TryEndSlide();
        }

        StopHorizontalMovement();
    }
    public void CompleteClimbMotion()
    {
        // Discard leftover upward velocity from before Climb.
        // Preserve downward velocity so gravity can continue.
        if (verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
        }
    }

    public void ApplyActionMotion(
        Vector3 deltaPosition,
        Quaternion deltaRotation)
    {
        if (characterController == null)
            return;

        characterController.Move(deltaPosition);

        if (deltaRotation != Quaternion.identity)
        {
            transform.rotation =
                transform.rotation * deltaRotation;
        }
    }

    public void ApplyParkourMotion(
    Vector3 deltaPosition,
    Quaternion targetRotation,
    float rotationSpeed)
    {
        if (characterController == null)
            return;

        characterController.Move(deltaPosition);

        if (rotationSpeed > 0f)
        {
            transform.rotation =
                Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed *
                    Time.deltaTime
                );
        }
    }

    public bool ResetPositionForNewRound(
        Vector3 position,
        Quaternion rotation)
    {
        if (characterController == null)
            return false;

        // Remember the controller's previous enabled state.
        bool wasEnabled = characterController.enabled;

        characterController.enabled = false;

        transform.SetPositionAndRotation(position, rotation);

        characterController.height = standingColliderHeight;
        characterController.center = standingColliderCenter;

        characterController.enabled = wasEnabled;

        // Clear movement carried over from the previous round.
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;

        MovementInput = Vector2.zero;
        IsSprinting = false;
        LocomotionAnimationValue = 0f;

        isJumping = false;
        pendingPostActionGroundRecovery = false;

        wallReboundSuppressedByAction = false;
        wallReboundAwaitingWallSeparation = false;

        hasWallContact = false;
        lastWallNormal = Vector3.zero;
        lastWallReboundTime = -Mathf.Infinity;
        lastPhysicalHorizontalVelocity = Vector3.zero;

        // Restore the standing collider at the new spawn position.
        if (IsSliding)
            TryEndSlide();

        isGrounded = characterController.enabled &&
                    characterController.isGrounded;

        return true;
    }
}
