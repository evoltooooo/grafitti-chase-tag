using UnityEngine;

public class CharacterActionResolver : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CharacterActionLibrary actionLibrary;
    [SerializeField] private CharacterStateController stateController;
    [SerializeField] private CharacterStamina stamina;

    private void Awake()
    {
        if (actionLibrary == null)
        {
            actionLibrary =
                GetComponent<CharacterActionLibrary>();
        }

        if (stateController == null)
        {
            stateController =
                GetComponent<CharacterStateController>();
        }

        if (stamina == null)
        {
            stamina =
                GetComponent<CharacterStamina>();
        }
    }

    public bool TryResolve(
        CharacterActionRequest request,
        out CharacterActionData actionData)
    {
        actionData = null;

        if (actionLibrary == null)
            return false;

        if (!actionLibrary.TryGetActionData(
                request.ActionType,
                out actionData))
        {
            return false;
        }

        if (!CanUseAction(actionData))
        {
            actionData = null;
            return false;
        }

        return true;
    }

    public bool TryGetActionData(
        CharacterActionType actionType,
        out CharacterActionData actionData)
    {
        actionData = null;

        if (actionLibrary == null)
            return false;

        return actionLibrary.TryGetActionData(
            actionType,
            out actionData);
    }

    public bool TryResolveParkourAction(
        ParkourActionType parkourActionType,
        out ParkourActionData actionData)
    {
        actionData = null;

        if (actionLibrary == null)
            return false;

        CharacterActionType actionType =
            parkourActionType.ToActionType();

        if (actionType == CharacterActionType.None)
            return false;

        if (!actionLibrary.TryGetActionData(
                actionType,
                out CharacterActionData baseActionData))
        {
            return false;
        }

        actionData =
            baseActionData as ParkourActionData;

        if (actionData == null)
            return false;

        return true;
    }

    private bool CanUseAction(
        CharacterActionData actionData)
    {
        if (actionData == null)
            return false;

        if (stateController != null &&
            stateController.IsBusy)
        {
            bool airborneWallRebound =
                actionData.actionType ==
                    CharacterActionType.WallRebound &&
                (stateController.CurrentState ==
                    CharacterState.Jumping ||
                stateController.CurrentState ==
                    CharacterState.Falling);

            // Landing is a brief grounded recovery state. Allow Slide to
            // take priority immediately instead of rejecting the input
            // until the state controller switches back to Locomotion.
            bool slideDuringLanding =
                actionData.actionType ==
                    CharacterActionType.Slide &&
                stateController.CurrentState ==
                    CharacterState.Landing;

            if (!airborneWallRebound && !slideDuringLanding)
                return false;
        }

        if (stamina != null &&
            !stamina.CanConsume(
                actionData.staminaCostPercent * stamina.MaxStamina))
        {
            return false;
        }

        return true;
    }
}
