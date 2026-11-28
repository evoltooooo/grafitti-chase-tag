using UnityEngine;
using UnityEngine.AI;

public class AITokenEvaluator
{
    private const float EvaluationInterval = 0.5f;
    private const float MaximumTokenPathLength = 18f;
    private const float StartSampleRadius = 1.0f;
    private const float TokenSampleRadius = 1.5f;
    private const float MaximumVerticalSampleOffset = 1.5f;
    private const float MinimumThreatDistanceForEvaderDetour = 5.5f;
    private const float MinimumEvaderEscapeGain = 0.75f;
    private const float MaximumChaserThreatDetour = 3.5f;
    private const float ChaserImmediatePursuitDistance = 9f;
    private const float EvaderEmergencyDistance = 4.5f;
    private const float SameTokenRefreshThreshold = 0.35f;

    private readonly AISteering steering = new AISteering();
    private readonly AINavigation navigation = new AINavigation();
    private readonly NavMeshPath evaluationPath = new NavMeshPath();

    private BuffNerfToken targetToken;
    private Vector3 targetPosition;
    private float evaluationTimer;
    private bool isPursuingToken;

    public bool Update(
        AIContext context,
        CharacterActionController actionController,
        BuffNerfManager tokenManager,
        CharacterBuffNerf characterEffects)
    {
        if (context == null || actionController == null ||
            tokenManager == null || characterEffects == null)
        {
            ClearTarget();
            return false;
        }

        // Never interrupt a parkour/action sequence or steer while airborne.
        if (context.IsExecutingAction || !context.IsGrounded)
            return false;

        if (isPursuingToken)
        {
            if (!CanContinuePursuit(
                    context,
                    targetToken,
                    characterEffects))
            {
                ClearTarget();
                return false;
            }

            if (!navigation.UpdateWaypoint(context.Position))
            {
                // The token may have been collected this frame, or its route
                // may no longer be usable. Let role behavior take over.
                ClearTarget();
                evaluationTimer = 0f;
                return false;
            }

            CharacterMovementIntent intent =
                steering.CreateMoveTowardIntent(
                    context.Position,
                    navigation.CurrentWaypoint,
                    false);

            actionController.SetMovementIntent(intent);
            return true;
        }

        evaluationTimer -= Time.deltaTime;

        if (evaluationTimer > 0f)
            return false;

        evaluationTimer = EvaluationInterval;

        if (!TrySelectBestToken(
                context,
                tokenManager,
                characterEffects,
                out BuffNerfToken selectedToken,
                out Vector3 selectedPosition))
        {
            return false;
        }

        if (!navigation.TryBuildPath(
                context.Position,
                selectedPosition))
        {
            return false;
        }

        // Token detours require a complete path. A partial path is not a
        // reliable basis for leaving the current chase/escape behavior.
        if (navigation.IsPartialPath)
        {
            navigation.ClearPath();
            return false;
        }

        targetToken = selectedToken;
        targetPosition = selectedPosition;
        isPursuingToken = true;

        Debug.Log(
            $"AI TOKEN TARGET SELECTED | Role={context.Role} | " +
            $"Token={targetToken.TokenData.TokenId} | " +
            $"Position={targetPosition}",
            actionController);

        if (!navigation.UpdateWaypoint(context.Position))
        {
            ClearTarget();
            return false;
        }

        CharacterMovementIntent firstIntent =
            steering.CreateMoveTowardIntent(
                context.Position,
                navigation.CurrentWaypoint,
                false);

        actionController.SetMovementIntent(firstIntent);
        return true;
    }

    private bool TrySelectBestToken(
        AIContext context,
        BuffNerfManager tokenManager,
        CharacterBuffNerf characterEffects,
        out BuffNerfToken bestToken,
        out Vector3 bestPosition)
    {
        bestToken = null;
        bestPosition = Vector3.zero;

        if (!TrySampleExpectedFloor(
                context.Position,
                StartSampleRadius,
                out NavMeshHit startHit))
        {
            return false;
        }

        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < tokenManager.SpawnedTokenCount; i++)
        {
            BuffNerfToken token = tokenManager.GetSpawnedTokenAt(i);

            if (token == null || token.TokenData == null)
                continue;

            BuffNerfTokenData data = token.TokenData;

            if (!IsUsefulForRole(context, data, characterEffects))
                continue;

            Vector3 tokenWorldPosition = token.transform.position;

            if (!TrySampleExpectedFloor(
                    tokenWorldPosition,
                    TokenSampleRadius,
                    out NavMeshHit tokenHit))
            {
                continue;
            }

            evaluationPath.ClearCorners();

            bool pathCalculated = NavMesh.CalculatePath(
                startHit.position,
                tokenHit.position,
                NavMesh.AllAreas,
                evaluationPath);

            if (!pathCalculated ||
                evaluationPath.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            Vector3[] corners = evaluationPath.corners;

            if (corners == null || corners.Length < 2)
                continue;

            float pathLength = GetPathLength(corners);

            if (pathLength <= 0f ||
                pathLength > MaximumTokenPathLength)
            {
                continue;
            }

            if (!IsTacticallySafe(
                    context,
                    tokenHit.position))
            {
                continue;
            }

            float priority = GetTokenPriority(
                context,
                data,
                characterEffects);

            if (priority <= 0f)
                continue;

            float score = priority * 10f - pathLength * 0.45f;

            if (score > bestScore)
            {
                bestScore = score;
                bestToken = token;
                bestPosition = tokenHit.position;
            }
        }

        return bestToken != null;
    }

    private bool IsUsefulForRole(
        AIContext context,
        BuffNerfTokenData data,
        CharacterBuffNerf characterEffects)
    {
        // Nerfs are never deliberately collected. The actual pickup system
        // still applies them if a character accidentally touches one.
        if (data.Category != BuffNerfTokenCategory.Buff)
            return false;

        if (!characterEffects.CanApplyToken(data))
            return false;

        // Role restrictions are already enforced by CanApplyToken, but keep
        // the strategic role check explicit for the Chaser-only tag buffs.
        if ((data.EffectType == BuffNerfEffectType.TagSprayRangeMultiplier ||
             data.EffectType == BuffNerfEffectType.TagSprayRadiusMultiplier) &&
            !context.IsChaser)
        {
            return false;
        }

        bool sameTokenActive =
            characterEffects.HasActiveEffect(data.TokenId);

        if (sameTokenActive)
        {
            float remaining =
                characterEffects.GetRemainingDuration(data.TokenId);

            float refreshThreshold =
                data.Duration * SameTokenRefreshThreshold;

            // Refresh only when the effect is running low. Same-token
            // collection refreshes duration; it does not stack strength.
            if (remaining > refreshThreshold)
                return false;
        }
        else
        {
            float currentMultiplier =
                characterEffects.GetMultiplier(data.EffectType);

            float proposedMultiplier =
                currentMultiplier * data.EffectMultiplier;

            bool improvesEffect;

            if (data.EffectType ==
                BuffNerfEffectType.StaminaCostMultiplier)
            {
                // Lower stamina cost is beneficial.
                improvesEffect = proposedMultiplier < currentMultiplier;
            }
            else
            {
                // Higher speed, regeneration, and tag geometry multipliers
                // are beneficial.
                improvesEffect = proposedMultiplier > currentMultiplier;
            }

            if (!improvesEffect)
                return false;
        }

        return true;
    }

    private float GetTokenPriority(
        AIContext context,
        BuffNerfTokenData data,
        CharacterBuffNerf characterEffects)
    {
        float priority;

        switch (data.EffectType)
        {
            case BuffNerfEffectType.SpeedMultiplier:
                priority = 1.2f;
                break;

            case BuffNerfEffectType.StaminaRegenMultiplier:
                priority = context.NormalizedStamina <= 0.75f
                    ? 1.45f
                    : 0.65f;
                break;

            case BuffNerfEffectType.StaminaCostMultiplier:
                priority = context.NormalizedStamina <= 0.8f
                    ? 1.35f
                    : 0.7f;
                break;

            case BuffNerfEffectType.TagSprayRangeMultiplier:
            case BuffNerfEffectType.TagSprayRadiusMultiplier:
                priority = context.IsChaser ? 1.4f : 0f;
                break;

            default:
                priority = 0f;
                break;
        }

        if (characterEffects.HasActiveEffect(data.TokenId))
            priority *= 0.8f;

        return priority;
    }

    private bool IsTacticallySafe(
        AIContext context,
        Vector3 tokenPosition)
    {
        bool hasThreatInformation =
            context.OpponentVisible ||
            !float.IsInfinity(context.TimeSinceOpponentSeen);

        if (!hasThreatInformation)
            return true;

        Vector3 threatPosition = context.OpponentVisible
            ? context.OpponentPosition
            : context.LastKnownOpponentPosition;

        float currentThreatDistance =
            Vector3.Distance(context.Position, threatPosition);

        float tokenThreatDistance =
            Vector3.Distance(tokenPosition, threatPosition);

        if (context.IsChaser)
        {
            // Do not abandon an immediate tag/pursuit opportunity.
            if (context.OpponentVisible &&
                currentThreatDistance <= ChaserImmediatePursuitDistance)
            {
                return false;
            }

            // When searching from a last-known position, avoid detours that
            // move substantially farther away from the last known target.
            return tokenThreatDistance <=
                   currentThreatDistance + MaximumChaserThreatDetour;
        }

        if (context.IsEvader)
        {
            if (currentThreatDistance <= EvaderEmergencyDistance)
                return false;

            if (context.OpponentVisible &&
                currentThreatDistance < MinimumThreatDistanceForEvaderDetour)
            {
                return false;
            }

            return tokenThreatDistance >=
                   currentThreatDistance + MinimumEvaderEscapeGain;
        }

        return false;
    }

    private bool CanContinuePursuit(
        AIContext context,
        BuffNerfToken token,
        CharacterBuffNerf characterEffects)
    {
        if (token == null || token.TokenData == null)
            return false;

        if (!IsUsefulForRole(context, token.TokenData, characterEffects))
            return false;

        return IsTacticallySafe(context, targetPosition);
    }

    private bool TrySampleExpectedFloor(
        Vector3 requestedPosition,
        float radius,
        out NavMeshHit hit)
    {
        if (!NavMesh.SamplePosition(
                requestedPosition,
                out hit,
                radius,
                NavMesh.AllAreas))
        {
            return false;
        }

        if (Mathf.Abs(hit.position.y - requestedPosition.y) >
            MaximumVerticalSampleOffset)
        {
            hit = default;
            return false;
        }

        return true;
    }

    private float GetPathLength(Vector3[] corners)
    {
        float length = 0f;

        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(
                corners[i - 1],
                corners[i]);
        }

        return length;
    }

    private void ClearTarget()
    {
        targetToken = null;
        targetPosition = Vector3.zero;
        isPursuingToken = false;
        navigation.ClearPath();
    }

    public void CancelPursuit()
    {
        if (isPursuingToken)
            ClearTarget();

        evaluationTimer = EvaluationInterval;
    }

    public void ResetForNewRound()
    {
        ClearTarget();
        evaluationTimer = 0f;
    }
}
