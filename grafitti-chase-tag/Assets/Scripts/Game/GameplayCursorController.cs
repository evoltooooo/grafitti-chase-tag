using UnityEngine;

public class GameplayCursorController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RoundManager roundManager;
    [SerializeField] private PauseManager pauseManager;

    private bool isGameplayCursorLocked;

    private void Start()
    {
        // Start with the normal visible cursor.
        SetGameplayCursorLocked(false);
    }

    private void Update()
    {
        if (roundManager == null)
            return;

        // Lock the cursor only during actual gameplay.
        bool shouldLockCursor =
            roundManager.CurrentState == RoundManager.RoundState.Active &&
            (pauseManager == null || !pauseManager.IsPaused);

        if (shouldLockCursor != isGameplayCursorLocked)
        {
            SetGameplayCursorLocked(shouldLockCursor);
        }
    }

    private void SetGameplayCursorLocked(bool locked)
    {
        isGameplayCursorLocked = locked;

        if (locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        // Reapply the correct state when returning to the game window.
        isGameplayCursorLocked = false;
    }

    private void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Restore the default cursor configured in Project Settings.
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
    }
}
