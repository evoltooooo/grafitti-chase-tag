using UnityEngine;

[CreateAssetMenu(
    fileName = "ParkourActionData",
    menuName = "Chase Tag/Actions/Parkour Action Data"
)]

public class ParkourActionData : CharacterActionData
{
    [Header("Parkour")]
    public ParkourActionType parkourActionType;

    [Header("Landing")]
    [Min(0f)]
    public float landingForwardOffset = 0.5f;

    [Header("Climb Forward Movement")]
    [Range(0f, 0.95f)]
    public float climbForwardMovementStartTime = 0.65f;

    [Min(0f)]
    public float climbForwardMovementDistance = 0.8f;

    [Min(0f)]
    public float landingDistance = 1.5f;

    [Header("Detection")]
    [Min(0f)]
    public float maxTriggerDistance = 1.5f;

    [Min(0f)]
    public float detectionRadius = 0.3f;

    [Min(0f)]
    public float minObstacleHeight = 0.5f;

    [Min(0f)]
    public float maxObstacleHeight = 1.2f;

    [Min(0f)]
    public float detectionCastBackOffset = 0.3f;

    [Header("Tic Tac")]
    [SerializeField]
    private TicTacActionSettings ticTacSettings =
        new TicTacActionSettings();

    public TicTacActionSettings TicTacSettings =>
        ticTacSettings;

    [Header("Pole Spin")]
    [SerializeField]
    private PoleSpinActionSettings poleSpinSettings =
        new PoleSpinActionSettings();

    public PoleSpinActionSettings PoleSpinSettings =>
        poleSpinSettings;

    [Header("Target Matching")]
    public bool useTargetMatching;

    [Header("Target Match Phases")]
    [SerializeField]
    private TargetMatchPhase[] targetMatchPhases;

    public TargetMatchPhase[] TargetMatchPhases =>
        targetMatchPhases;

    [Header("Motion Profile")]
    [SerializeField]
    private ParkourMotionProfile motionProfile;

    public ParkourMotionProfile MotionProfile =>
        motionProfile;
}
