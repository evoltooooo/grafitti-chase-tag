using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "StaminaSettings",
    menuName = "Chase Tag/Stats/Stamina Settings"
)]
public class StaminaSettings : ScriptableObject
{
    [Header("Stamina")]
    [Min(1f)]
    public float maxStamina = 100f;

    [Header("Regeneration")]
    [Tooltip("Fraction of Max Stamina regenerated per second. 0.1 = 10% per second.")]
    [FormerlySerializedAs("regenerationRate")]
    [Range(0f, 1f)]
    public float regenerationRatePercent = 0.1f;

    [Min(0f)]
    public float regenerationDelay = 0.5f;
}
