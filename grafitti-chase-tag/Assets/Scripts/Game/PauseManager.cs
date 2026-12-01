using System;
using UnityEngine;

public class PauseManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RoundManager roundManager;
    [SerializeField] private SettingsUIController settingsUIController;
    [SerializeField] private GuideDisplayController guideDisplayController;

    private InputManager inputManager;

    public bool IsPaused { get; private set; }

    private bool pauseInputLocked;
    private bool debugPauseEnabled = true;

    public event Action GamePaused;
    public event Action GameResumed;

    public void SetInputManager(InputManager manager)
    {
        if (inputManager != null)
            inputManager.PausePressed -= TogglePause;

        inputManager = manager;

        if (inputManager != null)
            inputManager.PausePressed += TogglePause;
    }

    /// <summary>
    /// Allows DebugSceneSettings to disable pause input
    /// without disabling PauseManager or its event subscriptions.
    /// </summary>
    public void SetDebugPauseEnabled(bool isEnabled)
    {
        debugPauseEnabled = isEnabled;

        // If the game is currently paused, resume it when
        // the Debug setting disables the pause system.
        if (!debugPauseEnabled && IsPaused)
            ResumeGame();
    }

    private void TogglePause()
    {
        if (!debugPauseEnabled)
            return;

        if (pauseInputLocked)
            return;

        // Pause is only available during an active round.
        if (roundManager == null || !roundManager.IsRoundActive)
            return;

        if (IsPaused)
        {
            // Close an open overlay first, without resuming gameplay.
            if (guideDisplayController != null &&
                guideDisplayController.IsOpen)
            {
                guideDisplayController.CloseGuide();
                return;
            }

            if (settingsUIController != null &&
                settingsUIController.IsOpen)
            {
                settingsUIController.CloseSettings();
                return;
            }

            ResumeGame();
        }
        else
        {
            PauseGame();
        }
    }

    private void PauseGame()
    {
        if (IsPaused)
            return;

        IsPaused = true;
        pauseInputLocked = true;

        GameplayInputLock.SetLocked(true);
        Time.timeScale = 0f;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PauseAllSFX();

        GamePaused?.Invoke();
    }

    public void ResumeGame()
    {
        if (!IsPaused)
            return;

        pauseInputLocked = true;

        Time.timeScale = 1f;

        if (AudioManager.Instance != null)
            AudioManager.Instance.ResumeAllSFX();

        GameplayInputLock.SetLocked(false);

        IsPaused = false;

        GameResumed?.Invoke();
    }

    public void SetPauseInputLocked(bool locked)
    {
        pauseInputLocked = locked;
    }

    private void OnDisable()
    {
        if (inputManager != null)
            inputManager.PausePressed -= TogglePause;

        if (IsPaused)
        {
            Time.timeScale = 1f;

            if (AudioManager.Instance != null)
                AudioManager.Instance.ResumeAllSFX();
            GameplayInputLock.SetLocked(false);
            IsPaused = false;
        }

        pauseInputLocked = false;
    }
}
