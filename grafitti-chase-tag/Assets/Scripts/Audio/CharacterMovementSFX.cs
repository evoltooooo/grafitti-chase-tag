using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class CharacterMovementSFX : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CharacterMotor characterMotor;
    [SerializeField] private CharacterActionRuntime actionRuntime;
    [SerializeField] private AudioSource movementAudioSource;

    [Header("Locomotion SFX")]
    [SerializeField] private AudioClip normalMovementSFX;
    [SerializeField] private AudioClip sprintSFX;

    [Range(0f, 1f)]
    [SerializeField] private float normalMovementVolume = 0.5f;

    [Range(0f, 1f)]
    [SerializeField] private float sprintVolume = 0.7f;

    [Header("Playback Settings")]
    [Min(0f)]
    [SerializeField] private float minimumMovementSpeed = 0.2f;

    [Min(0.01f)]
    [SerializeField] private float volumeFadeSpeed = 4f;

    private float targetVolume;
    private bool isRegisteredWithAudioManager;

    private void Awake()
    {
        if (characterMotor == null)
            characterMotor = GetComponent<CharacterMotor>();

        if (actionRuntime == null)
            actionRuntime = GetComponent<CharacterActionRuntime>();

        if (movementAudioSource == null)
            movementAudioSource = GetComponent<AudioSource>();

        movementAudioSource.playOnAwake = false;
        movementAudioSource.loop = true;
        movementAudioSource.spatialBlend = 0f;
        movementAudioSource.volume = 0f;

        TryRegisterSFXSource();
    }

    private void Update()
    {
        // AudioManager may be initialized after this component due to scene
        // execution order, so retry registration until it becomes available.
        TryRegisterSFXSource();
        UpdateMovementSFX();
    }

    private void TryRegisterSFXSource()
    {
        if (isRegisteredWithAudioManager ||
            movementAudioSource == null ||
            AudioManager.Instance == null)
        {
            return;
        }

        AudioManager.Instance.RegisterSFXSource(movementAudioSource);
        isRegisteredWithAudioManager = true;
    }

    private void UpdateMovementSFX()
    {
        // Do not restart a paused loop from Update while the game is paused.
        if (AudioManager.Instance != null &&
            AudioManager.Instance.IsSFXPaused)
        {
            return;
        }

        if (characterMotor == null ||
            movementAudioSource == null)
        {
            targetVolume = 0f;
            UpdateVolume();
            return;
        }

        bool actionExecuting =
            actionRuntime != null &&
            actionRuntime.IsExecuting;

        bool isMoving =
            characterMotor.HorizontalSpeed >
            minimumMovementSpeed;

        bool shouldPlay =
            characterMotor.IsGrounded &&
            isMoving &&
            !characterMotor.IsSliding &&
            !actionExecuting;

        if (!shouldPlay)
        {
            targetVolume = 0f;
            UpdateVolume();
            return;
        }

        AudioClip targetClip;

        if (characterMotor.IsSprinting)
        {
            targetClip = sprintSFX;
            targetVolume = sprintVolume;
        }
        else
        {
            targetClip = normalMovementSFX;
            targetVolume = normalMovementVolume;
        }

        if (targetClip == null)
        {
            targetVolume = 0f;
            UpdateVolume();
            return;
        }

        // Switch audio only when the movement type changes.
        if (movementAudioSource.clip != targetClip)
        {
            movementAudioSource.Stop();
            movementAudioSource.clip = targetClip;
            movementAudioSource.loop = true;
            movementAudioSource.Play();
        }
        else if (!movementAudioSource.isPlaying)
        {
            movementAudioSource.Play();
        }

        UpdateVolume();
    }

    private void UpdateVolume()
    {
        movementAudioSource.volume =
            Mathf.MoveTowards(
                movementAudioSource.volume,
                targetVolume,
                volumeFadeSpeed * Time.deltaTime
            );

        if (targetVolume <= 0f &&
            movementAudioSource.volume <= 0.001f &&
            movementAudioSource.isPlaying)
        {
            movementAudioSource.Stop();
        }
    }

    private void OnDisable()
    {
        if (isRegisteredWithAudioManager &&
            AudioManager.Instance != null &&
            movementAudioSource != null)
        {
            AudioManager.Instance.UnregisterSFXSource(movementAudioSource);
        }

        isRegisteredWithAudioManager = false;

        if (movementAudioSource != null)
        {
            movementAudioSource.Stop();
            movementAudioSource.volume = 0f;
        }
    }
}
