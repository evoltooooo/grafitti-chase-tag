using UnityEngine;

/// <summary>
/// Optional controls for the duplicated Debug Game scene.
/// Leave this reference unassigned in the production Main Game scene.
/// </summary>
public class DebugSceneSettings : MonoBehaviour
{
    [Header("Startup Flow")]
    [SerializeField] private bool skipStageIntro = true;
    [SerializeField] private bool skipRoleShuffle = true;
    [SerializeField] private bool skipCountdown = true;

    [Header("Round Flow")]
    [Tooltip("Keeps the round Active indefinitely. Timers, successful tags, and round-end transitions will not interrupt testing.")]
    [SerializeField] private bool disableRoundTimerAndEndConditions = true;

    [Header("Records")]
    [Tooltip("When disabled, entering the Debug scene will not start/reset a records session.")]
    [SerializeField] private bool recordDebugSession;

    public bool SkipStageIntro => skipStageIntro;
    public bool SkipRoleShuffle => skipRoleShuffle;
    public bool SkipCountdown => skipCountdown;
    public bool DisableRoundTimerAndEndConditions =>
        disableRoundTimerAndEndConditions;
    public bool RecordDebugSession => recordDebugSession;
}
