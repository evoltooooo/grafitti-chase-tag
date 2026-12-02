using UnityEngine;
using UnityEngine.InputSystem;

public class CharacterParkourInput : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ParkourInputSettings inputSettings;
    [SerializeField] private CharacterActionController actionController;


    private void Awake()
    {

        if (actionController == null)
            actionController = GetComponent<CharacterActionController>();
    }

    private void OnEnable()
    {

        if (inputSettings == null)
        {
            Debug.LogError(
                "CharacterParkourInput: ParkourInputSettings is NULL!",
                this
            );
            return;
        }

        // Enable inputs
        if (inputSettings.interactionInput != null)
        {
            inputSettings.interactionInput.action.Enable();
            inputSettings.interactionInput.action.started += OnInteraction;
            inputSettings.interactionInput.action.canceled += OnInteraction;
        }

        if (inputSettings.jumpInput != null)
        {
            inputSettings.jumpInput.action.Enable();
            inputSettings.jumpInput.action.performed += OnJump;
        }

        if (inputSettings.tagInput != null)
        {
            inputSettings.tagInput.action.Enable();
            inputSettings.tagInput.action.performed += OnTag;
        }
    }

    private void OnDisable()
    {

        if (inputSettings == null)
            return;

        if (inputSettings.interactionInput != null)
        {
            inputSettings.interactionInput.action.started -= OnInteraction;
            inputSettings.interactionInput.action.canceled -= OnInteraction;
            inputSettings.interactionInput.action.Disable();
        }

        if (inputSettings.jumpInput != null)
        {
            inputSettings.jumpInput.action.performed -= OnJump;
            inputSettings.jumpInput.action.Disable();
        }

        if (inputSettings.tagInput != null)
        {
            inputSettings.tagInput.action.performed -= OnTag;
            inputSettings.tagInput.action.Disable();
        }
    }

    private void OnInteraction(InputAction.CallbackContext context)
    {
        if (context.started)
        {
            // UI interactions during pause must not enter the gameplay
            // interaction buffer (Vault / Pole Spin / Slide / Climb).
            if (GameplayInputLock.IsLocked)
                return;

            if (actionController != null)
            {
                actionController.SetInteractionHeld(true);
                actionController.RequestInteraction();
            }
        }
        else if (context.canceled)
        {
            // Always release a hold-controlled action, even if gameplay
            // became locked after the interaction originally started.
            if (actionController != null)
                actionController.SetInteractionHeld(false);
        }
    }

    private void OnJump(InputAction.CallbackContext context)
    {
        if (GameplayInputLock.IsLocked)
            return;

        if (actionController != null)
            actionController.RequestJumpInput();
    }

    private void OnTag(InputAction.CallbackContext context)
    {
        if (GameplayInputLock.IsLocked)
            return;

        if (actionController != null)
            actionController.RequestTagInput();
    }
}
