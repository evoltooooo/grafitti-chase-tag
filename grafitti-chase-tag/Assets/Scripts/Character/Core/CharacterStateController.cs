using UnityEngine;

public class CharacterStateController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CharacterMotor characterMotor;
    [SerializeField] private CharacterActionRuntime actionRuntime;
    [SerializeField] private CharacterAnimator characterAnimator;

    public CharacterState CurrentState { get; private set; }

    public bool IsBusy => CurrentState != CharacterState.Locomotion;

    private void Awake()
    {
        if (characterMotor == null)
        {
            characterMotor = GetComponent<CharacterMotor>();
        }

        if (actionRuntime == null)
        {
            actionRuntime = GetComponent<CharacterActionRuntime>();
        }

        if (characterAnimator == null)
        {
            characterAnimator =
                GetComponentInChildren<CharacterAnimator>();
        }

        CurrentState =
            CharacterState.Locomotion;

    }

    private void OnEnable()
    {
        if (actionRuntime != null)
            actionRuntime.ActionCompleted += OnActionCompleted;
    }

    private void OnDisable()
    {
        if (actionRuntime != null)
            actionRuntime.ActionCompleted -= OnActionCompleted;
    }

    private void Update()
    {
        if (characterMotor == null)
            return;

        UpdateMovementState();
    }

    private void UpdateMovementState()
    {
        switch (CurrentState)
        {
            case CharacterState.Jumping:
                if (characterMotor.VerticalVelocity < 0f)
                    SetState(CharacterState.Falling);
                break;

            case CharacterState.Falling:
                if (characterMotor.IsGrounded)
                    SetState(CharacterState.Landing);
                break;

            case CharacterState.Landing:
                bool landingAnimationActive =
                    characterAnimator != null &&
                    characterAnimator.IsLandingAnimationActive;

                if (characterMotor.IsGrounded &&
                    !landingAnimationActive)
                {
                    SetState(CharacterState.Locomotion);
                }
                break;
        }
    }

    public void SetState(CharacterState newState)
    {
        if (CurrentState == newState)
            return;

        CharacterState previousState = CurrentState;

        CurrentState = newState;

    }

    public bool CanEnterState(CharacterState newState)
    {
        return CurrentState != newState;
    }

    private void OnActionCompleted()
    {
        // Action completion must not override the character's natural
        // airborne/landing lifecycle. Jumping, Falling, and Landing are
        // movement states managed by UpdateMovementState(), not temporary
        // action states that should be reset by ActionCompleted.
        if (CurrentState == CharacterState.Locomotion ||
            CurrentState == CharacterState.Jumping ||
            CurrentState == CharacterState.Falling ||
            CurrentState == CharacterState.Landing)
        {
            return;
        }

        SetState(CharacterState.Locomotion);
    }

    public void ResetForRoundTransition()
    {
        SetState(CharacterState.Locomotion);
    }
}
