using UnityEngine;

public class AIChaserMovement
{
    private const float CatchSprintDistance = 12f;
    private const float SprintStaminaThreshold = 0.3f;
    private const float PursuitStaminaThreshold = 0.55f;

    public bool ShouldSprint(
        AIContext context,
        AIChaserState state,
        bool lowObstacleAhead = false)
    {
        if (context.IsStaminaEmpty)
            return false;

        // Close-range braking takes priority over obstacle preparation.
        // Otherwise a low obstacle can keep the Chaser sprinting directly
        // into a nearby Player who is already within tagging distance.
        if (context.OpponentVisible)
        {
            Vector3 closeRangeToOpponent =
                context.OpponentPosition - context.Position;

            closeRangeToOpponent.y = 0f;

            if (Mathf.Abs(
                    context.OpponentPosition.y - context.Position.y) <= 1.25f &&
                closeRangeToOpponent.magnitude <= 1.5f)
                return false;
        }

        // Prepare for a Slide when a low obstacle is detected.
        // This must come before the Search-state restriction.
        if (lowObstacleAhead &&
            context.IsGrounded &&
            context.NormalizedStamina > SprintStaminaThreshold)
        {
            return true;
        }

        // Normally, do not sprint while searching for a lost opponent.
        if (state == AIChaserState.Search ||
            !context.OpponentVisible)
        {
            return false;
        }

        float distance = Vector3.Distance(
            context.Position,
            context.OpponentPosition);

        // Sprint during a wider close-range catch window.
        if (distance <= CatchSprintDistance &&
            context.NormalizedStamina > SprintStaminaThreshold)
        {
            return true;
        }

        // Also sprint when the target is moving away and the Chaser
        // has enough stamina to sustain a pursuit.
        Vector3 toOpponent =
            context.OpponentPosition - context.Position;
        toOpponent.y = 0f;

        if (toOpponent.sqrMagnitude > 0.01f)
        {
            Vector3 targetVelocity = context.OpponentVelocity;
            targetVelocity.y = 0f;

            if (targetVelocity.sqrMagnitude > 0.01f)
            {
                float movementAlignment = Vector3.Dot(
                    targetVelocity.normalized,
                    toOpponent.normalized);

                if (movementAlignment > 0.5f &&
                    context.NormalizedStamina >
                        PursuitStaminaThreshold)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
