using UnityEngine;

public class AIIntercept
{
    public Vector3 CalculateInterceptPosition(
        Vector3 selfPosition,
        float selfSpeed,
        Vector3 targetPosition,
        Vector3 targetVelocity,
        float minLeadTime,
        float maxLeadTime)
    {
        Vector3 relativePosition = targetPosition - selfPosition;
        relativePosition.y = 0f;

        Vector3 horizontalTargetVelocity = targetVelocity;
        horizontalTargetVelocity.y = 0f;

        // Use the character's configured maximum movement speed rather
        // than its instantaneous speed. Instantaneous speed can be near
        // zero just after a state transition even though the AI can sprint.
        selfSpeed = Mathf.Max(selfSpeed, 1f);

        float interceptTime = CalculateInterceptTime(
            relativePosition,
            horizontalTargetVelocity,
            selfSpeed
        );

        // If the target is moving too quickly for a mathematical
        // interception, fall back to a bounded pursuit lead time.
        if (interceptTime <= 0f ||
            float.IsNaN(interceptTime) ||
            float.IsInfinity(interceptTime))
        {
            interceptTime = relativePosition.magnitude / selfSpeed;
        }

        interceptTime = Mathf.Clamp(
            interceptTime,
            minLeadTime,
            maxLeadTime
        );

        Vector3 result =
            targetPosition +
            horizontalTargetVelocity * interceptTime;

        // Keep the destination on the target's current height. Vertical
        // traversal is handled by the NavMesh partial-path/parkour logic.
        result.y = targetPosition.y;

        return result;
    }

    private float CalculateInterceptTime(
        Vector3 relativePosition,
        Vector3 targetVelocity,
        float selfSpeed)
    {
        // Solve |relativePosition + targetVelocity * t| = selfSpeed * t
        // for the smallest positive t.
        float a =
            Vector3.Dot(targetVelocity, targetVelocity) -
            selfSpeed * selfSpeed;

        float b =
            2f * Vector3.Dot(relativePosition, targetVelocity);

        float c =
            Vector3.Dot(relativePosition, relativePosition);

        const float epsilon = 0.0001f;

        // Near-linear case.
        if (Mathf.Abs(a) < epsilon)
        {
            if (Mathf.Abs(b) < epsilon)
                return 0f;

            float linearTime = -c / b;
            return linearTime > 0f ? linearTime : 0f;
        }

        float discriminant = b * b - 4f * a * c;

        if (discriminant < 0f)
            return 0f;

        float sqrtDiscriminant = Mathf.Sqrt(discriminant);
        float denominator = 2f * a;

        float timeA = (-b - sqrtDiscriminant) / denominator;
        float timeB = (-b + sqrtDiscriminant) / denominator;

        bool validA = timeA > 0f;
        bool validB = timeB > 0f;

        if (validA && validB)
            return Mathf.Min(timeA, timeB);

        if (validA)
            return timeA;

        if (validB)
            return timeB;

        return 0f;
    }
}
