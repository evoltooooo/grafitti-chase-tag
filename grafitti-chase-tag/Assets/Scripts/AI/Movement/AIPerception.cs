using UnityEngine;

public class AIPerception : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("AI")]
    [SerializeField] private CharacterMotor characterMotor;

    [Header("Opponent")]
    [SerializeField] private Transform opponentTransform;
    [SerializeField] private CharacterMotor opponentMotor;

    [Header("Vision")]
    [Min(0f)]
    [SerializeField] private float visionRange = 30f;

    [Tooltip("Horizontal field of view in degrees. 120 means 60 degrees to either side of forward.")]
    [Range(0f, 360f)]
    [SerializeField] private float visionAngle = 120f;

    [SerializeField] private LayerMask visionBlockingLayers;

    [Min(0f)]
    [SerializeField] private float eyeHeight = 1.5f;

    [Min(0f)]
    [SerializeField] private float targetHeight = 1.0f;


    // =========================================================
    // CURRENT PERCEPTION
    // =========================================================

    public bool OpponentVisible { get; private set; }
    public Vector3 OpponentPosition { get; private set; }
    public Vector3 OpponentVelocity { get; private set; }

    public float VisionRange => visionRange;
    public float VisionAngle => visionAngle;


    // =========================================================
    // MEMORY
    // =========================================================

    public Vector3 LastKnownOpponentPosition { get; private set; }
    public Vector3 LastKnownOpponentVelocity { get; private set; }
    public float TimeSinceOpponentSeen { get; private set; }


    // =========================================================
    // LIFECYCLE
    // =========================================================

    private void Awake()
    {
        if (characterMotor == null)
            characterMotor = GetComponent<CharacterMotor>();

        if (characterMotor == null)
        {
            Debug.LogError(
                $"AI PERCEPTION INITIALIZATION FAILED | " +
                $"{name} requires a CharacterMotor on the same GameObject.",
                this
            );

            enabled = false;
            return;
        }

        TimeSinceOpponentSeen = float.PositiveInfinity;
    }

    private void Update()
    {
        UpdatePerception();
    }


    // =========================================================
    // REFERENCES / RESET
    // =========================================================

    public void SetOpponent(
        Transform opponent,
        CharacterMotor opponentCharacterMotor)
    {
        bool opponentChanged =
            opponentTransform != opponent ||
            opponentMotor != opponentCharacterMotor;

        opponentTransform = opponent;
        opponentMotor = opponentCharacterMotor;

        if (opponentChanged)
            ResetPerceptionMemory();
    }

    public void ResetForNewRound()
    {
        ResetPerceptionMemory();
    }

    private void ResetPerceptionMemory()
    {
        OpponentVisible = false;
        OpponentPosition = Vector3.zero;
        OpponentVelocity = Vector3.zero;

        LastKnownOpponentPosition = Vector3.zero;
        LastKnownOpponentVelocity = Vector3.zero;
        TimeSinceOpponentSeen = float.PositiveInfinity;
    }


    // =========================================================
    // PERCEPTION
    // =========================================================

    private void UpdatePerception()
    {
        if (characterMotor == null || opponentTransform == null)
        {
            OpponentVisible = false;
            OpponentPosition = Vector3.zero;
            OpponentVelocity = Vector3.zero;

            if (!float.IsInfinity(TimeSinceOpponentSeen))
                TimeSinceOpponentSeen += Time.deltaTime;

            return;
        }

        // This game uses full-arena awareness: the AI always knows the
        // opponent's live transform and velocity, regardless of distance,
        // facing direction, vertical separation, or intervening geometry.
        OpponentVisible = true;
        OpponentPosition = opponentTransform.position;
        OpponentVelocity = opponentMotor != null
            ? opponentMotor.Velocity
            : Vector3.zero;

        LastKnownOpponentPosition = OpponentPosition;
        LastKnownOpponentVelocity = OpponentVelocity;
        TimeSinceOpponentSeen = 0f;
    }

    // =========================================================
    // RANGE
    // =========================================================

    private bool IsOpponentInRange(Vector3 targetPosition)
    {
        float distance =
            Vector3.Distance(
                characterMotor.transform.position,
                targetPosition
            );

        return distance <= visionRange;
    }


    // =========================================================
    // FIELD OF VIEW
    // =========================================================

    private bool IsOpponentInsideFieldOfView(Vector3 targetPosition)
    {
        // Use a horizontal cone so vertical platform differences do not
        // distort the configured 120-degree field of view.
        Vector3 forward = characterMotor.transform.forward;
        Vector3 toTarget = targetPosition - characterMotor.transform.position;

        forward.y = 0f;
        toTarget.y = 0f;

        if (toTarget.sqrMagnitude <= 0.0001f)
            return true;

        if (forward.sqrMagnitude <= 0.0001f)
            return true;

        float angle =
            Vector3.Angle(forward.normalized, toTarget.normalized);

        return angle <= visionAngle * 0.5f;
    }


    // =========================================================
    // LINE OF SIGHT
    // =========================================================

    private bool HasLineOfSight(Vector3 targetPosition)
    {
        Vector3 origin =
            characterMotor.transform.position +
            Vector3.up * eyeHeight;

        Vector3 target =
            targetPosition +
            Vector3.up * targetHeight;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance <= 0.001f)
            return true;

        direction /= distance;

        Debug.DrawLine(origin, target, Color.green);

        return !Physics.Raycast(
            origin,
            direction,
            distance,
            visionBlockingLayers,
            QueryTriggerInteraction.Ignore
        );
    }
}
