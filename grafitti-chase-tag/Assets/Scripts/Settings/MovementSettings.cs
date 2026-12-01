using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "MovementSettings",
    menuName = "Chase Tag/Movement/Movement Settings"
)]
public class MovementSettings : ScriptableObject
{
    [Header("Movement Speed")]
    public float walkSpeed = 2f;
    public float runSpeed = 5f;
    public float sprintSpeed = 7f;
    
    [Min(0f)]
    public float sprintSpeedIncrease = 2f;

    [Header("Movement Response")]
    public float acceleration = 20f;
    public float deceleration = 25f;

    [Header("Rotation")]
    public float rotationSpeed = 15f;

    [Header("Jump")]
    public float jumpHeight = 2.5f;

    [Header("Gravity")]
    public float gravity = -20f;
    public float groundedVerticalVelocity = -2f;

    [Header("Air Movement")]
    [Range(0f, 1f)]
    public float airControl = 0.5f;

    [Header("Stamina Costs")]
    [Tooltip("Fraction of Max Stamina consumed per second while sprinting. 0.05 = 5% per second.")]
    [FormerlySerializedAs("sprintStaminaPerSecond")]
    [Range(0f, 1f)]
    public float sprintStaminaPercentPerSecond = 0.05f;

    [Tooltip("Fraction of Max Stamina consumed by a jump. 0.25 = 25% per jump.")]
    [FormerlySerializedAs("jumpStaminaCost")]
    [Range(0f, 1f)]
    public float jumpStaminaCostPercent = 0.25f;

    [Header("Wall Rebound")]
    [Min(0f)]
    public float wallReboundMinSpeed = 6f;

    [Min(0f)]
    public float wallReboundSpeed = 7f;

    [Min(0f)]
    public float wallReboundCooldown = 0.2f;

    [Range(0f, 90f)]
    public float wallReboundMaxApproachAngle = 60f;
}