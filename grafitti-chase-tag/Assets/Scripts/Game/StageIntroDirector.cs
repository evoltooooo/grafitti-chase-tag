using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;

public class StageIntroDirector : MonoBehaviour
{
    [Header("Timeline")]
    [SerializeField] private PlayableDirector playableDirector;

    [Header("Round Manager")]
    [SerializeField] private RoundManager roundManager;

    [Header("Debug Scene (Optional)")]
    [SerializeField] private DebugSceneSettings debugSceneSettings;

    [Header("Gameplay UI")]
    [SerializeField] private GameObject gameplayHUDRoot;

    [Header("Skip UI")]
    [SerializeField] private TMP_Text skipHintText;

    [Header("Cutscene Objects")]
    [SerializeField] private GameObject fadeOverlayRoot;
    [SerializeField] private CanvasGroup fadeOverlayGroup;

    private InputManager inputManager;

    private bool isPlaying;
    private bool introCompleted;
    private bool skipHintRevealed;

    private void Awake()
    {
        if (playableDirector == null)
            playableDirector = GetComponent<PlayableDirector>();

        if (playableDirector == null)
        {
            Debug.LogError(
                "STAGE INTRO | PlayableDirector reference is missing.",
                this
            );

            enabled = false;
            return;
        }

        if (roundManager == null)
        {
            Debug.LogError(
                "STAGE INTRO | RoundManager reference is missing.",
                this
            );

            enabled = false;
            return;
        }

        // Timeline playback is controlled by this script.
        playableDirector.playOnAwake = false;

        // Listen for natural Timeline completion.
        playableDirector.stopped += OnTimelineStopped;

        if (skipHintText != null)
            skipHintText.gameObject.SetActive(false);
        
        // Hide gameplay HUD while the intro is playing.
        if (gameplayHUDRoot != null)
            gameplayHUDRoot.SetActive(false);
    }

    public void SetInputManager(InputManager manager)
    {
        if (inputManager != null)
            inputManager.SkipIntroPressed -= OnSkipIntroPressed;

        inputManager = manager;

        if (inputManager != null)
            inputManager.SkipIntroPressed += OnSkipIntroPressed;
    }

    private void Start()
    {
        if (debugSceneSettings != null &&
            debugSceneSettings.SkipStageIntro)
        {
            // Wait until GameplayCharacterSpawner has initialized both
            // characters and RoundManager before bypassing the intro.
            StartCoroutine(SkipIntroAfterCharacterInitialization());
            return;
        }

        if (playableDirector.playableAsset == null)
        {
            Debug.LogError(
                "STAGE INTRO | No Timeline asset is assigned.",
                this
            );

            return;
        }

        StartIntro();
    }

    private IEnumerator SkipIntroAfterCharacterInitialization()
    {
        yield return new WaitUntil(() =>
            roundManager != null && roundManager.IsInitialized
        );

        CompleteIntro();
    }

    private void StartIntro()
    {
        isPlaying = true;
        skipHintRevealed = false;

        if (skipHintText != null)
            skipHintText.gameObject.SetActive(false);

        playableDirector.Play();

    }

    private void OnSkipIntroPressed()
    {
        if (!isPlaying || introCompleted)
            return;

        if (!skipHintRevealed)
        {
            skipHintRevealed = true;

            if (skipHintText != null)
                skipHintText.gameObject.SetActive(true);


            return;
        }

        SkipIntro();
    }

    private void SkipIntro()
    {

        CompleteIntro();
    }

    private void OnTimelineStopped(PlayableDirector stoppedDirector)
    {
        if (stoppedDirector != playableDirector)
            return;

        if (introCompleted)
            return;


        CompleteIntro();
    }
    
    private void CompleteIntro()
    {
        if (introCompleted)
            return;

        // Prevent duplicate completion.
        introCompleted = true;
        isPlaying = false;

        // 1. Stop and disable the entire Timeline.
        if (playableDirector != null)
        {
            playableDirector.playOnAwake = false;
            playableDirector.Stop();
            playableDirector.enabled = false;
        }

        // 2. Stop and disable the FadeOverlay Animator.
        if (fadeOverlayRoot != null)
        {
            Animator fadeAnimator =
                fadeOverlayRoot.GetComponent<Animator>();

            if (fadeAnimator != null)
            {
                fadeAnimator.enabled = false;
            }

            fadeOverlayRoot.SetActive(false);
        }

        // 3. Reset CanvasGroup.
        if (fadeOverlayGroup != null)
        {
            fadeOverlayGroup.alpha = 0f;
            fadeOverlayGroup.interactable = false;
            fadeOverlayGroup.blocksRaycasts = false;
        }

        // 4. Hide skip instruction.
        if (skipHintText != null)
        {
            skipHintText.gameObject.SetActive(false);
        }

        // 5. Restore the gameplay HUD. The role-shuffle controller may
        // hide it again during its presentation; when shuffle is skipped,
        // the HUD must still become visible.
        if (gameplayHUDRoot != null)
        {
            bool shouldShowHUD =
                debugSceneSettings == null ||
                debugSceneSettings.EnableGameplayHUD;

            gameplayHUDRoot.SetActive(shouldShowHUD);
        }

        // Continue gameplay initialization after character spawning.
        roundManager.StartGameAfterIntro();

    }

    private void OnDestroy()
    {
        if (playableDirector != null)
            playableDirector.stopped -= OnTimelineStopped;

        if (inputManager != null)
            inputManager.SkipIntroPressed -= OnSkipIntroPressed;
    }
}
