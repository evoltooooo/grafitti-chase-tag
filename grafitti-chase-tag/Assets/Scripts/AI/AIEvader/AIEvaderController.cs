using UnityEngine;
public class AIEvaderController
{
    private readonly AIEvader evader;
    private readonly AIEvaderTactics tactics;
    private readonly AIEvaderDropPlanner dropPlanner;

    public AIEvaderController(
        CharacterMotor characterMotor,
        float destinationRepathDistance,
        float pathRetryInterval,
        float evaderSlideCooldown,
        float slideDetectionDistance,
        float slideLowDetectionHeight,
        float slideHighDetectionHeight,
        LayerMask slideObstacleMask,
        Transform selfTransform,
        LayerMask dropLandingMask,
        float maximumDropHeight,
        float dropApproachDistance,
        AIActionChainPlanner actionChainPlanner)
    {
        AISteering steering = new AISteering();
        AINavigation navigation = new AINavigation();

        AIEvaderDecision decision =
            new AIEvaderDecision();

        AIEvaderDestination destination =
            new AIEvaderDestination();

        AIEvaderMovement movement =
            new AIEvaderMovement(
                steering,
                navigation,
                destinationRepathDistance,
                pathRetryInterval);

        dropPlanner = new AIEvaderDropPlanner();

        evader = new AIEvader(
            decision,
            destination,
            movement,
            dropPlanner,
            selfTransform,
            dropLandingMask,
            maximumDropHeight,
            dropApproachDistance
        );

        tactics = new AIEvaderTactics(
            characterMotor,
            movement,
            evaderSlideCooldown,
            slideDetectionDistance,
            slideLowDetectionHeight,
            slideHighDetectionHeight,
            slideObstacleMask,
            actionChainPlanner);
    }

    public void Update(
        AIContext context,
        CharacterActionController actionController)
    {
        tactics.UpdateTimer();

        // Detect a low obstacle before the Evader chooses its movement intent.
        // This mirrors the Chaser pipeline and lets the Evader prepare to slide
        // during the same frame instead of discovering the obstacle afterward.
        bool lowObstacleAhead =
            tactics.UpdateSlideDetection(context);

        evader.Update(
            context,
            actionController,
            lowObstacleAhead);

        tactics.Update(
            context,
            actionController,
            evader.WantsToSprint,
            evader.IsApproachingFinalCorner);
    }

    public void InvalidateNavigationAfterClimb()
    {
        evader.InvalidateNavigationAfterClimb();
    }

    public bool CanDivertForToken =>
        evader.CanDivertForToken;

    public void ResetForNewRound()
    {
        evader.ResetForNewRound();
        tactics.ResetForNewRound();
    }
}
