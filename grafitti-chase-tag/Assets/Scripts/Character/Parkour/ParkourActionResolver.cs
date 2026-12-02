using UnityEngine;

public class ParkourActionResolver : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ParkourDetector parkourDetector;

    private void Awake()
    {
        if (parkourDetector == null)
        {
            parkourDetector =
                GetComponent<ParkourDetector>();
        }
    }

    public bool TryResolve(ParkourActionData actionData, out ParkourTarget target)
    {
        return TryResolve(actionData, Vector3.zero, out target);
    }

    public bool TryResolve(
        ParkourActionData actionData,
        Vector3 requestedForward,
        out ParkourTarget target)
    {
        target = default;
        if (actionData == null || parkourDetector == null)
            return false;

        if (!parkourDetector.TryDetectAction(actionData, requestedForward, out target))
            return false;

        return target.IsValid;
    }

}
