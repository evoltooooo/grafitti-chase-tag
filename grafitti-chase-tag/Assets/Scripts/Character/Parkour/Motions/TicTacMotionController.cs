using UnityEngine;

public class TicTacMotionController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CharacterMotor characterMotor;
    [SerializeField] private CharacterActionRuntime actionRuntime;

    [Header("Launch Direction")]
    [SerializeField, Min(0f)] private float minimumIncomingSpeedForReflection = 0.1f;

    private Vector3 ticTacDirection;
    private float ticTacHorizontalSpeed;
    private float ticTacVerticalVelocity;

    private CharacterActionType lastAction =
        CharacterActionType.None;

    private bool actionInitialized;

    private void Awake()
    {
        if (characterMotor == null)
            characterMotor = GetComponent<CharacterMotor>();

        if (actionRuntime == null)
            actionRuntime = GetComponent<CharacterActionRuntime>();
    }

    private void Update()
    {
        if (characterMotor == null || actionRuntime == null)
            return;

        if (!actionRuntime.IsExecuting ||
            actionRuntime.CurrentParkourActionType != ParkourActionType.TicTac)
        {
            ResetMotion();
            return;
        }

        if (actionRuntime.CurrentActionType != lastAction)
            BeginTicTac();

        if (actionInitialized)
            UpdateTicTac();
    }

    private void BeginTicTac()
    {
        lastAction = actionRuntime.CurrentActionType;

        ParkourTarget target = actionRuntime.CurrentParkourTarget;
        if (!target.IsValid)
        {
            actionInitialized = false;
            return;
        }

        // SurfaceNormal points away from the wall. Reflect the character's
        // incoming horizontal movement across that normal so the rebound
        // angle depends on the actual approach angle, not only facing.
        Vector3 wallNormal = target.SurfaceNormal;
        wallNormal.y = 0f;

        if (wallNormal.sqrMagnitude < 0.001f)
        {
            actionInitialized = false;
            return;
        }

        wallNormal.Normalize();

        Vector3 incomingVelocity = characterMotor.HorizontalVelocity;
        incomingVelocity.y = 0f;

        Vector3 launchDirection;
        float incomingSpeed = incomingVelocity.magnitude;

        if (incomingSpeed >= minimumIncomingSpeedForReflection &&
            Vector3.Dot(incomingVelocity.normalized, wallNormal) < -0.001f)
        {
            launchDirection = Vector3.Reflect(
                incomingVelocity.normalized,
                wallNormal
            );
            launchDirection.y = 0f;
        }
        else
        {
            // Fallback for a stationary/invalid approach: leave the wall
            // along its outward horizontal normal.
            launchDirection = wallNormal;
        }

        if (launchDirection.sqrMagnitude < 0.001f)
            launchDirection = wallNormal;

        ticTacDirection = launchDirection.normalized;

        TicTacActionSettings settings =
            actionRuntime.CurrentParkourActionData.TicTacSettings;

        ticTacHorizontalSpeed = Mathf.Max(
            incomingSpeed,
            settings.minBounceSpeed
        );

        ticTacVerticalVelocity = settings.verticalLaunchSpeed;
        actionInitialized = true;
    }

    private void UpdateTicTac()
    {
        float gravity = characterMotor.Gravity;
        ticTacVerticalVelocity += gravity * Time.deltaTime;

        Vector3 horizontalMovement =
            ticTacDirection * ticTacHorizontalSpeed * Time.deltaTime;

        Vector3 verticalMovement =
            Vector3.up * ticTacVerticalVelocity * Time.deltaTime;

        characterMotor.ApplyParkourMotion(
            horizontalMovement + verticalMovement,
            Quaternion.identity,
            0f
        );
    }

    private void ResetMotion()
    {
        actionInitialized = false;
        lastAction = CharacterActionType.None;
        ticTacDirection = Vector3.zero;
        ticTacHorizontalSpeed = 0f;
        ticTacVerticalVelocity = 0f;
    }
}
