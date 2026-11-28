using UnityEngine;

public class CharacterActionRuntime : MonoBehaviour
{
    public bool IsExecuting { get; private set; }
    public bool IsHoldControlled { get; private set; }
    public ActionMotionType CurrentMotionType { get; private set; }
    public bool IsReleasing { get; private set; }

    public event System.Action ActionCompleted;
    public event System.Action ActionStarted;

    public CharacterActionType CurrentActionType
    {
        get;
        private set;
    }

    public CharacterActionData CurrentActionData
    {
        get;
        private set;
    }

    public ParkourActionType CurrentParkourActionType
    {
        get;
        private set;
    }

    public ParkourTarget CurrentParkourTarget
    {
        get;
        private set;
    }

    public float ActionTime
    {
        get;
        private set;
    }

    public float ActionDuration
    {
        get;
        private set;
    }

    public float ActionNormalizedTime
    {
        get
        {
            if (ActionDuration <= 0f)
                return 1f;

            return Mathf.Clamp01(
                ActionTime / ActionDuration
            );
        }
    }

    public ParkourMotionProfile CurrentParkourMotionProfile
    {
        get;
        private set;
    }

    public ParkourActionData CurrentParkourActionData
    {
        get;
        private set;
    }

    private void Update()
    {
        if (!IsExecuting)
            return;

        ActionTime += Time.deltaTime;

        // Hold-controlled actions do NOT end from ActionData duration.
        // They end when the hold is released.
        if (IsHoldControlled)
            return;
        
        // Normal actions remain duration-controlled.
        if (ActionDuration > 0f &&
            ActionTime >= ActionDuration)
        {
            CompleteAction();
        }
    }

    public void StartAction(
        CharacterActionData actionData)
    {
        if (actionData == null)
            return;

        IsExecuting = true;

        IsReleasing = false;

        CurrentActionData = actionData;

        IsHoldControlled = actionData.holdToExecute;

        CurrentActionType =
            actionData.actionType;

        CurrentParkourActionType =
            ParkourActionType.None;

        CurrentParkourTarget =
            default;
        
        CurrentParkourActionData = null;

        CurrentParkourMotionProfile = null;

        CurrentMotionType =
            actionData.motionType;

        ActionTime = 0f;

        ActionDuration =
            actionData.duration;

        ActionStarted?.Invoke();
    }

    public void StartParkourAction(
        ParkourActionData actionData,
        ParkourTarget target)
    {
        IsExecuting = true;

        IsReleasing = false;

        CurrentActionData = actionData;

        IsHoldControlled = actionData.holdToExecute;

        CurrentParkourActionData = actionData;

        CurrentActionType = actionData.actionType;

        CurrentParkourActionType =
            actionData.parkourActionType;

        CurrentParkourTarget =
            target;

        CurrentMotionType =
            actionData.motionType;

        CurrentParkourMotionProfile =
            actionData.MotionProfile;

        ActionTime = 0f;

        ActionDuration =
            actionData.duration;
        
        ActionStarted?.Invoke();
    }

    public void BeginRelease()
    {
        if (!IsExecuting)
            return;

        if (!IsHoldControlled)
            return;

        if (IsReleasing)
            return;

        IsReleasing = true;
    }

    public void CompleteAction()
    {
        if (!IsExecuting)
            return;

        // Handle leftover upward velocity only when Climb finishes.
        bool justCompletedClimb =
            CurrentParkourActionType == ParkourActionType.Climb;

        CharacterMotor motor = null;

        if (justCompletedClimb)
        {
            motor = GetComponent<CharacterMotor>();

            if (motor != null)
                motor.CompleteClimbMotion();
        }

        ResetRuntime();

        // Recover the CharacterController after Climb has fully ended.
        // This must run after ResetRuntime so RecoverAfterActionLanding()
        // does not reject the call because an action is still executing.
        if (justCompletedClimb && motor != null)
            motor.RecoverAfterActionLanding();

        ActionCompleted?.Invoke();
    }

    public void CancelAction()
    {
        if (!IsExecuting)
            return;

        ResetRuntime();
    }

    private void ResetRuntime()
    {
        IsHoldControlled = false;

        IsReleasing = false;

        CurrentActionData = null;

        IsExecuting = false;

        CurrentParkourActionData = null;

        CurrentParkourMotionProfile = null;

        CurrentActionType =
            CharacterActionType.None;

        CurrentParkourActionType =
            ParkourActionType.None;

        CurrentParkourTarget =
            default;

        CurrentMotionType =
            ActionMotionType.ScriptMotion;

        ActionTime = 0f;

        ActionDuration = 0f;
    }
}