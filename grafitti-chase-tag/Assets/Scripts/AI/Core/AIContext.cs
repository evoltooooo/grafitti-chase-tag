using UnityEngine;

public class AIContext
{
    // =========================================================
    // SELF
    // =========================================================

    public Vector3 Position { get; private set; }
    public Vector3 Velocity { get; private set; }
    public Vector3 HorizontalVelocity { get; private set; }
    public float HorizontalSpeed { get; private set; }
    public float MaxMovementSpeed { get; private set; }

    public bool IsGrounded { get; private set; }
    public bool IsAirborne { get; private set; }
    public bool IsJumping { get; private set; }
    public bool IsSprinting { get; private set; }

    public Vector3 Forward { get; private set; }


    // =========================================================
    // STAMINA
    // =========================================================

    public float CurrentStamina { get; private set; }
    public float MaxStamina { get; private set; }
    public float NormalizedStamina { get; private set; }

    public bool IsStaminaEmpty { get; private set; }
    public bool IsStaminaFull { get; private set; }


    // =========================================================
    // ROLE
    // =========================================================

    public CharacterRoleType Role { get; private set; }

    public bool IsChaser => Role == CharacterRoleType.Chaser;
    public bool IsEvader => Role == CharacterRoleType.Evader;


    // =========================================================
    // OPPONENT
    // =========================================================

    // Full-arena awareness: these contain the opponent's live position
    // and velocity whenever an opponent is assigned. OpponentVisible is
    // retained for compatibility with existing AI decision code.
    public Vector3 OpponentPosition { get; private set; }
    public Vector3 OpponentVelocity { get; private set; }
    public bool OpponentVisible { get; private set; }

    // Memory is maintained separately and remains available while searching.
    public Vector3 LastKnownOpponentPosition { get; private set; }
    public Vector3 LastKnownOpponentVelocity { get; private set; }
    public float TimeSinceOpponentSeen { get; private set; }


    // =========================================================
    // CURRENT ACTION
    // =========================================================

    public bool IsExecutingAction { get; private set; }
    public CharacterActionType CurrentActionType { get; private set; }

    public ParkourActionType CurrentParkourActionType { get; private set; }
    public ActionMotionType CurrentMotionType { get; private set; }
    public float ActionNormalizedTime { get; private set; }


    // =========================================================
    // UPDATE
    // =========================================================

    public void Update(
        CharacterMotor selfMotor,
        CharacterStamina selfStamina,
        CharacterActionRuntime selfActionRuntime,
        CharacterRole selfRole,
        bool opponentVisible,
        Vector3 opponentPosition,
        Vector3 opponentVelocity,
        Vector3 lastKnownOpponentPosition,
        Vector3 lastKnownOpponentVelocity,
        float timeSinceOpponentSeen)
    {
        // -----------------------------------------------------
        // SELF
        // -----------------------------------------------------

        Position = selfMotor.transform.position;
        Velocity = selfMotor.Velocity;
        HorizontalVelocity = selfMotor.HorizontalVelocity;
        HorizontalSpeed = HorizontalVelocity.magnitude;
        MaxMovementSpeed = selfMotor.MaxMovementSpeed;
        Forward = selfMotor.transform.forward;

        IsGrounded = selfMotor.IsGrounded;
        IsAirborne = !IsGrounded;
        IsJumping = selfMotor.IsJumping;
        IsSprinting = selfMotor.IsSprinting;


        // -----------------------------------------------------
        // STAMINA
        // -----------------------------------------------------

        CurrentStamina = selfStamina.CurrentStamina;
        MaxStamina = selfStamina.MaxStamina;
        NormalizedStamina = selfStamina.NormalizedStamina;

        IsStaminaEmpty = selfStamina.IsEmpty;
        IsStaminaFull = selfStamina.IsFull;


        // -----------------------------------------------------
        // ROLE
        // -----------------------------------------------------

        Role = selfRole.CurrentRole;


        // -----------------------------------------------------
        // OPPONENT
        // -----------------------------------------------------

        // Perception now reports global awareness whenever an opponent
        // is assigned. Keep the live target data available to all AI logic
        // instead of clearing it because of distance, FOV, or obstacles.
        OpponentVisible = opponentVisible;
        OpponentPosition = opponentPosition;
        OpponentVelocity = opponentVelocity;

        LastKnownOpponentPosition = lastKnownOpponentPosition;
        LastKnownOpponentVelocity = lastKnownOpponentVelocity;
        TimeSinceOpponentSeen = timeSinceOpponentSeen;


        // -----------------------------------------------------
        // CURRENT ACTION
        // -----------------------------------------------------

        IsExecutingAction = selfActionRuntime.IsExecuting;
        CurrentActionType = selfActionRuntime.CurrentActionType;
        CurrentParkourActionType = selfActionRuntime.CurrentParkourActionType;
        CurrentMotionType = selfActionRuntime.CurrentMotionType;
        ActionNormalizedTime = selfActionRuntime.ActionNormalizedTime;
    }


    // =========================================================
    // RESET
    // =========================================================

    public void ResetForNewRound()
    {
        OpponentPosition = Vector3.zero;
        OpponentVelocity = Vector3.zero;
        OpponentVisible = false;
        IsAirborne = false;
        IsJumping = false;
        IsSprinting = false;
        MaxMovementSpeed = 0f;

        LastKnownOpponentPosition = Vector3.zero;
        LastKnownOpponentVelocity = Vector3.zero;
        TimeSinceOpponentSeen = float.PositiveInfinity;
    }
}
