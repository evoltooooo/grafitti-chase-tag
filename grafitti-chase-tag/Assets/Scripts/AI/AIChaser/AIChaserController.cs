using UnityEngine;

public class AIChaserController
{
    private readonly CharacterMotor characterMotor;
    private readonly CharacterTagDetector tagDetector;
    private readonly AIChaser chaser;
    private readonly AIChaserDecision chaserDecision;
    private readonly AIChaserCommitment chaserCommitment;
    private readonly AIChaserTactics tactics;

    private const float TagAttemptInterval = 0.2f;
    private float tagAttemptTimer;

    public AIChaserController(
        CharacterMotor characterMotor,
        CharacterTagDetector tagDetector,
        float destinationRepathDistance,
        float pathRetryInterval,
        float minPredictionTime,
        float maxPredictionTime,
        float minInterceptLeadTime,
        float maxInterceptLeadTime,
        float minimumChaserStateTime,
        float chaserSlideCooldown,
        float parkourCheckInterval,
        float slideDetectionDistance,
        float slideLowDetectionHeight,
        float slideHighDetectionHeight,
        LayerMask slideObstacleMask,
        AIActionChainPlanner actionChainPlanner)
    {
        this.characterMotor = characterMotor;
        this.tagDetector = tagDetector;

        AISteering steering =
            new AISteering();

        AINavigation navigation =
            new AINavigation();

        AIPrediction prediction =
            new AIPrediction();

        AIIntercept intercept =
            new AIIntercept();

        AIChaserMovement movement =
            new AIChaserMovement();

        AIChaserDestination destination =
            new AIChaserDestination(
                prediction,
                intercept,
                minPredictionTime,
                maxPredictionTime,
                minInterceptLeadTime,
                maxInterceptLeadTime
            );

        chaser =
            new AIChaser(
                steering,
                navigation,
                destination,
                movement,
                destinationRepathDistance,
                pathRetryInterval
            );

        chaserDecision =
            new AIChaserDecision();

        chaserCommitment =
            new AIChaserCommitment(
                minimumChaserStateTime
            );

        chaserCommitment.SetInitialState(
            AIChaserState.Pursue
        );

        tactics = new AIChaserTactics(
            characterMotor,
            chaserSlideCooldown,
            parkourCheckInterval,
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            actionChainPlanner
        );
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController)
    {
        chaserCommitment.Update(
            Time.deltaTime
        );

        tactics.UpdateTimer();

        UpdateState(context);

        // Detect before deciding whether to sprint.
        bool lowObstacleAhead =
            tactics.UpdateSlideDetection(context);

        // Feed the same detection result into movement.
        chaser.Update(
            context,
            actionController,
            lowObstacleAhead
        );

        // A valid Tag opportunity must be handled before optional parkour
        // tactics. Otherwise Climb or Vault can start first and make the
        // character busy before the Tag request is evaluated.
        bool tagStarted =
            TryTagOpponent(
                context,
                actionController
            );

        // Do not start a competing parkour action in the same frame that
        // the Tag request was accepted.
        if (!tagStarted)
        {
            UpdateTactics(
                context,
                actionController
            );
        }
    }

    private void UpdateState(
        AIContext context)
    {
        AIChaserState desiredState =
            chaserDecision.Decide(context);

        AIChaserState currentState =
            chaser.CurrentState;

        // =====================================================
        // CRITICAL TRANSITION
        // =====================================================

        bool forceSearch =
            !context.OpponentVisible &&
            currentState != AIChaserState.Search;

        if (forceSearch)
        {
            chaserCommitment.ForceState(
                AIChaserState.Search
            );

            chaser.SetState(
                AIChaserState.Search
            );

            return;
        }

        // =====================================================
        // IMMEDIATE REACQUISITION
        // =====================================================

        // Search has no value once the Player is visible again. Switch
        // immediately instead of waiting for the normal commitment timer;
        // otherwise the Chaser can stand still for up to the commitment
        // duration while it is already seeing the target.
        if (context.OpponentVisible &&
            currentState == AIChaserState.Search)
        {
            chaserCommitment.ForceState(desiredState);
            chaser.SetState(desiredState);
            return;
        }

        // =====================================================
        // NORMAL TRANSITION
        // =====================================================

        if (desiredState != currentState)
        {
            bool changed =
                chaserCommitment.TryChangeState(
                    desiredState
                );

            if (changed)
            {
                chaser.SetState(
                    desiredState
                );
            }
        }
    }

    public void InvalidateNavigationAfterClimb()
    {
        chaser.InvalidateNavigationAfterClimb();
    }

    public bool HasReachedPartialPathEnd()
    {
        return chaser.HasReachedPartialPathEnd();
    }

    public bool CanDivertForToken(AIContext context)
    {
        // Full-arena awareness means the Chaser no longer enters Search
        // because of field-of-view or line-of-sight loss. Permit token
        // evaluation only when the Player is outside the immediate pursuit
        // radius. AITokenEvaluator still checks whether the token route is
        // tactically safe and does not create an excessive detour.
        float opponentDistance =
            Vector3.Distance(context.Position, context.OpponentPosition);

        bool opponentIsNotAnImmediateThreat =
            context.OpponentVisible &&
            opponentDistance > 9f;

        return opponentIsNotAnImmediateThreat &&
               !chaser.IsFollowingPartialPath &&
               !chaser.HasReachedPartialPathEnd() &&
               !chaser.IsAscendingPartialPath();
    }

    private void UpdateTactics(
        AIContext context,
        CharacterActionController actionController)
    {
        tactics.Update(
            context,
            chaser.CurrentState,
            actionController,
            chaser.HasReachedPartialPathEnd(),
            chaser.IsAscendingPartialPath()
        );
    }

    public void ResetForNewRound()
    {
        chaser.ResetForNewRound();
        chaserCommitment.ResetForNewRound();
        tactics.ResetForNewRound();

        tagAttemptTimer = 0f;

    }

    private bool TryTagOpponent(
        AIContext context,
        CharacterActionController actionController)
    {
        tagAttemptTimer -= Time.deltaTime;

        if (context.Role != CharacterRoleType.Chaser)
            return false;

        if (!context.OpponentVisible)
            return false;

        if (context.IsExecutingAction)
            return false;

        if (!context.IsGrounded)
            return false;

        if (tagDetector == null)
            return false;

        // Wait until the Tag attempt cooldown expires.
        if (tagAttemptTimer > 0f)
            return false;

        Vector3 toOpponent =
            context.OpponentPosition - context.Position;

        // Tag detection uses a horizontal cone, but the AI must not attempt
        // to tag an opponent standing on a different platform directly above
        // or below it. Character roots are both positioned near their feet,
        // so this vertical separation check rejects cross-floor attempts.
        const float maximumTagVerticalSeparation = 1.25f;

        if (Mathf.Abs(toOpponent.y) > maximumTagVerticalSeparation)
            return false;

        Vector3 horizontalToOpponent = toOpponent;
        horizontalToOpponent.y = 0f;

        float distance = horizontalToOpponent.magnitude;

        // Use the actual effective Tag range.
        float maximumTagDistance =
            tagDetector.EffectiveTagDistance;

        // Do not attempt Tag while the opponent is too far away.
        if (distance > maximumTagDistance)
            return false;

        // The tag detector uses a forward-facing horizontal cone. Check
        // the same effective half-angle here so the AI does not waste a
        // full Tag action while looking away from a visible Player.
        Vector3 forward = characterMotor.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude <= 0.001f ||
            horizontalToOpponent.sqrMagnitude <= 0.001f)
        {
            return false;
        }

        float angle = Vector3.Angle(
            forward.normalized,
            horizontalToOpponent.normalized
        );

        // The opponent Transform is only an approximation of the target
        // collider's closest point, so allow a small margin here. The
        // CharacterTagDetector remains the final authority on success.
        const float colliderAlignmentMargin = 5f;

        if (angle >
            tagDetector.EffectiveTagHalfAngle + colliderAlignmentMargin)
        {
            return false;
        }

        // Throttle attempts so the AI does not request Tag every frame.
        bool tagPerformed =
            actionController.RequestTag();

        tagAttemptTimer = tagPerformed
            ? TagAttemptInterval
            : 0.1f;

        return tagPerformed;
    }
}
