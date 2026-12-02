using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public class PoleSpinActionSettings
{
    [FormerlySerializedAs("staminaPerRevolution")]
    [Min(0f)]
    [Tooltip("Stamina cost per full 360-degree revolution, as a fraction of Max Stamina. Example: 0.5 = 50%.")]
    public float staminaPerRevolutionPercent = 0f;

    [Min(0f)]
    public float angularSpeed = 2.5f;

    [Min(0f)]
    public float rotationSpeed = 10f;
}
