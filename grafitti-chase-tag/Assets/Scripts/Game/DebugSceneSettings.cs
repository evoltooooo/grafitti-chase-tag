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

    [Header("Gameplay Systems")]
    [Tooltip("Disable the AI decision-making controller while keeping the AI character spawned.")]
    [SerializeField] private bool enableAI = true;

    [Tooltip("Enable or disable token spawning and collection objects managed by BuffNerfManager.")]
    [SerializeField] private bool enableBuffNerfTokens = true;

    [Tooltip("Allow the Pause input to open the pause menu.")]
    [SerializeField] private bool enablePauseSystem = true;

    [Tooltip("Show or hide the gameplay HUD root. Assign only the gameplay HUD, not the entire Canvas.")]
    [SerializeField] private bool enableGameplayHUD = true;

    [Tooltip("Enable or mute all AudioListeners while this Debug scene is active.")]
    [SerializeField] private bool enableAudio = true;

    [Header("System References")]
    [SerializeField] private BuffNerfManager buffNerfManager;

    private bool originalAudioListenerPause;

    public bool SkipStageIntro => skipStageIntro;
    public bool SkipRoleShuffle => skipRoleShuffle;
    public bool SkipCountdown => skipCountdown;
    public bool DisableRoundTimerAndEndConditions =>
        disableRoundTimerAndEndConditions;
    public bool RecordDebugSession => recordDebugSession;
    public bool EnableGameplayHUD => enableGameplayHUD;

    private void Awake()
    {
        originalAudioListenerPause = AudioListener.pause;
        ApplySceneSystems();
    }

    /// <summary>
    /// Called by GameplayCharacterSpawner after the runtime AI and PauseManager
    /// references are available.
    /// </summary>
    public void ApplyRuntimeSystems(
        AIController aiController,
        PauseManager pauseManager)
    {
        if (aiController != null)
            aiController.enabled = enableAI;

        if (pauseManager != null)
            pauseManager.SetDebugPauseEnabled(enablePauseSystem);

        ApplySceneSystems();
    }

    private void ApplySceneSystems()
    {
        if (buffNerfManager != null)
            buffNerfManager.enabled = enableBuffNerfTokens;

        AudioListener.pause = !enableAudio;
    }

    private void OnDisable()
    {
        // Do not leave audio paused if this settings object is disabled
        // or the Debug scene is unloaded.
        AudioListener.pause = originalAudioListenerPause;
    }
}
