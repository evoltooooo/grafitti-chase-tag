using UnityEngine;

/// <summary>
/// Selects the Evader's high-level response and sprint intent.
/// Assumes AIPerception provides full-arena opponent awareness.
/// Sprinting is based on threat distance, relative closing speed, and stamina.
/// </summary>
public class AIEvaderDecision
{
    private const float RecoverStaminaThreshold = 0.30f;

    // Sprint immediately when the Chaser is close.
    private const float CriticalSprintDistance = 12f;

    // At medium range, sprint when the Chaser is actively closing in.
    private const float ReactiveSprintDistance = 24f;
    private const float MinimumClosingSpeed = 0.75f;

    private const float CriticalSprintStamina = 0.10f;
    private const float ReactiveSprintStamina = 0.25f;

    // Short-horizon prediction helps the Evader choose an escape route that
    // accounts for where a moving Chaser is heading, without overreacting to
    // long-term or noisy velocity estimates.
    private const float ThreatPredictionTime = 0.45f;
    private const float MaximumThreatPredictionDistance = 3f;

    public AIEvaderState Decide(AIContext context)
    {
        // With global awareness, a valid opponent position is continuously
        // available. Retain memory fallback for initialization/reset frames.
        if (HasOpponentInformation(context))
            return AIEvaderState.Evade;

        if (context.NormalizedStamina <= RecoverStaminaThreshold)
            return AIEvaderState.Recover;

        return AIEvaderState.Reposition;
    }

    public Vector3 GetThreatReference(AIContext context)
    {
        if (context.OpponentVisible)
        {
            Vector3 threatPosition = context.OpponentPosition;
            Vector3 threatVelocity = context.OpponentVelocity;
            threatVelocity.y = 0f;

            if (threatVelocity.sqrMagnitude > 0.25f)
            {
                Vector3 predictedOffset =
                    threatVelocity * ThreatPredictionTime;

                // Keep prediction deliberately short. A sudden velocity
                // spike should not make the Evader flee toward an implausible
                // future location.
                predictedOffset = Vector3.ClampMagnitude(
                    predictedOffset,
                    MaximumThreatPredictionDistance);

                threatPosition += predictedOffset;
            }

            return threatPosition;
        }

        if (!float.IsInfinity(context.TimeSinceOpponentSeen))
            return context.LastKnownOpponentPosition;

        return context.Position - context.Forward * 10f;
    }

    public bool ShouldSprint(
        AIContext context,
        AIEvaderState currentState,
        Vector3 threatPosition)
    {
        if (currentState != AIEvaderState.Evade ||
            context.IsStaminaEmpty)
        {
            return false;
        }

        float stamina = context.NormalizedStamina;

        Vector3 toThreat = threatPosition - context.Position;
        toThreat.y = 0f;

        float distance = toThreat.magnitude;

        if (distance <= CriticalSprintDistance)
            return stamina > CriticalSprintStamina;

        if (distance > ReactiveSprintDistance)
            return false;

        // Positive closing speed means the Chaser is reducing the distance
        // between itself and the Evader.
        Vector3 relativeVelocity =
            context.OpponentVelocity - context.Velocity;

        relativeVelocity.y = 0f;

        float closingSpeed = 0f;

        if (toThreat.sqrMagnitude > 0.001f)
        {
            closingSpeed = Vector3.Dot(
                relativeVelocity,
                -toThreat.normalized);
        }

        return closingSpeed >= MinimumClosingSpeed &&
               stamina > ReactiveSprintStamina;
    }

    private bool HasOpponentInformation(AIContext context)
    {
        return context.OpponentVisible ||
               !float.IsInfinity(context.TimeSinceOpponentSeen);
    }
}
