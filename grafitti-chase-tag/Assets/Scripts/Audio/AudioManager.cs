using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

[RequireComponent(typeof(AudioSource))]
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("SFX Settings")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Range(0f, 1f)]
    [SerializeField] private float sfxVolume = 1f;

    [Header("SFX Voice Pool")]
    [Min(1)]
    [SerializeField] private int pooledVoiceCount = 8;

    [Header("Settings Preview SFX")]
    [SerializeField] private AudioClip settingsSFXPreview;

    [Header("UI Audio Source")]
    [SerializeField] private AudioSource uiSFXSource;

    [Header("UI SFX")]
    [SerializeField] private AudioClip buttonHoverSFX;
    [SerializeField] private AudioClip buttonClickSFX;
    [SerializeField] private AudioClip buttonBackSFX;

    [Header("Role Shuffle SFX")]
    [SerializeField] private AudioClip roleShuffleTickSFX;
    [SerializeField] private AudioClip roleRevealSFX;

    [Header("Countdown SFX")]
    [SerializeField] private AudioClip countdownTickSFX;
    [SerializeField] private AudioClip countdownGoSFX;

    [Header("Tag Result SFX")]
    [SerializeField] private AudioClip playerTaggedSFX;
    [SerializeField] private AudioClip playerEvadedSFX;
    [SerializeField] private AudioClip resultDisplaySFX;

    [Header("Token SFX")]
    [SerializeField] private AudioClip tokenSpawnSFX;

    [Header("BGM Settings")]
    [SerializeField] private AudioSource bgmSource;
    [SerializeField] private AudioMixerGroup bgmMixerGroup;

    [Range(0f, 1f)]
    [SerializeField] private float bgmVolume = 1f;

    [SerializeField, Min(0f)] private float bgmFadeDuration = 1f;

    private Coroutine bgmFadeCoroutine;

    public float SFXVolume => sfxVolume;

    private readonly List<AudioSource> voicePool = new List<AudioSource>();
    private readonly List<float> voiceStartTimes = new List<float>();

    // Character-owned SFX sources (for example, looping footsteps).
    private readonly HashSet<AudioSource> registeredSFXSources =
        new HashSet<AudioSource>();

    // Only sources that were playing when Pause was activated are resumed.
    private readonly HashSet<AudioSource> pausedSFXSources =
        new HashSet<AudioSource>();

    public bool IsSFXPaused { get; private set; }

    private void Awake()
    {
        // Singleton protection.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Initialize the main AudioSource.
        if (sfxSource == null)
            sfxSource = GetComponent<AudioSource>();

        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.spatialBlend = 0f;
        sfxSource.volume = sfxVolume;

        if (sfxMixerGroup != null)
            sfxSource.outputAudioMixerGroup = sfxMixerGroup;

        InitializeVoicePool();
        InitializeUISource();

        InitializeBGM();
    }

    private void InitializeVoicePool()
    {
        voicePool.Clear();
        voiceStartTimes.Clear();

        int count = Mathf.Max(1, pooledVoiceCount);

        for (int i = 0; i < count; i++)
        {
            GameObject voiceObject = new GameObject(
                $"SFX_Voice_{i}"
            );

            voiceObject.transform.SetParent(transform);

            AudioSource voice = voiceObject.AddComponent<AudioSource>();

            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            voice.volume = sfxVolume;

            voice.outputAudioMixerGroup =
                sfxSource.outputAudioMixerGroup;

            voice.priority = sfxSource.priority;

            voicePool.Add(voice);
            voiceStartTimes.Add(0f);
        }
    }

    private void InitializeUISource()
    {
        if (uiSFXSource == null)
        {
            GameObject uiAudioObject =
                new GameObject("UI_SFX_Source");

            uiAudioObject.transform.SetParent(transform);

            uiSFXSource =
                uiAudioObject.AddComponent<AudioSource>();
        }

        uiSFXSource.playOnAwake = false;
        uiSFXSource.loop = false;
        uiSFXSource.spatialBlend = 0f;
        uiSFXSource.volume = sfxVolume;

        if (sfxMixerGroup != null)
            uiSFXSource.outputAudioMixerGroup = sfxMixerGroup;
        else if (sfxSource != null)
            uiSFXSource.outputAudioMixerGroup =
                sfxSource.outputAudioMixerGroup;

        uiSFXSource.priority =
            sfxSource != null ? sfxSource.priority : 128;
    }

    /// <summary>
    /// Plays interface audio independently from gameplay SFX.
    /// This source is intentionally excluded from PauseAllSFX().
    /// </summary>
    private void PlayUISFX(AudioClip clip, float volumeMultiplier = 1f)
    {
        if (clip == null || uiSFXSource == null)
            return;

        uiSFXSource.PlayOneShot(
            clip,
            Mathf.Clamp01(volumeMultiplier)
        );
    }

    public void PlaySettingsSFXPreview()
    {
        PlayUISFX(settingsSFXPreview);
    }

    public void PlaySFX(
        AudioClip clip,
        float volumeMultiplier,
        float startTimeSeconds)
    {
        if (IsSFXPaused || clip == null || sfxSource == null)
            return;

        startTimeSeconds = Mathf.Clamp(
            startTimeSeconds,
            0f,
            clip.length
        );

        if (startTimeSeconds >= clip.length)
            return;

        AudioSource voice = GetAvailableVoice();

        if (voice == null)
            return;

        int voiceIndex = voicePool.IndexOf(voice);

        voice.Stop();

        voice.clip = clip;

        voice.outputAudioMixerGroup =
            sfxSource.outputAudioMixerGroup;

        voice.volume =
            sfxSource.volume * Mathf.Clamp01(volumeMultiplier);

        voice.pitch = sfxSource.pitch;
        voice.spatialBlend = 0f;
        voice.loop = false;
        voice.playOnAwake = false;

        voice.timeSamples = Mathf.FloorToInt(
            startTimeSeconds * clip.frequency
        );

        voiceStartTimes[voiceIndex] = Time.realtimeSinceStartup;

        voice.Play();
    }

    private AudioSource GetAvailableVoice()
    {
        if (voicePool.Count == 0)
            return null;

        // Prefer an AudioSource that is currently idle.
        for (int i = 0; i < voicePool.Count; i++)
        {
            if (!voicePool[i].isPlaying &&
                !pausedSFXSources.Contains(voicePool[i]))
            {
                return voicePool[i];
            }
        }

        // If every source is busy or paused, do not overwrite a paused
        // voice because its playback position must be preserved.
        int oldestVoiceIndex = -1;
        float oldestStartTime = float.MaxValue;

        for (int i = 0; i < voicePool.Count; i++)
        {
            if (pausedSFXSources.Contains(voicePool[i]))
                continue;

            if (voiceStartTimes[i] < oldestStartTime)
            {
                oldestStartTime = voiceStartTimes[i];
                oldestVoiceIndex = i;
            }
        }

        return oldestVoiceIndex >= 0
            ? voicePool[oldestVoiceIndex]
            : null;
    }

    public void PlaySFX(AudioClip clip, float volumeMultiplier)
    {
        if (IsSFXPaused)
            return;

        if (clip == null)
        {
            Debug.LogWarning(
                "AUDIO MANAGER | Cannot play SFX. AudioClip is missing."
            );
            return;
        }

        if (sfxSource == null)
            return;

        sfxSource.PlayOneShot(
            clip,
            Mathf.Clamp01(volumeMultiplier)
        );
    }


    // Plays a configured clip through the pooled SFX AudioSources.
    private void PlayConfiguredSFX(AudioClip clip)
    {
        if (clip == null)
            return;

        PlaySFX(clip, 1f, 0f);
    }

    // UI audio uses its own source so it remains audible while gameplay SFX
    // are paused by PauseManager.
    public void PlayButtonHover()
    {
        PlayUISFX(buttonHoverSFX);
    }

    public void PlayButtonClick()
    {
        PlayUISFX(buttonClickSFX);
    }

    public void PlayButtonBack()
    {
        PlayUISFX(buttonBackSFX);
    }

    // Role Shuffle
    public void PlayRoleShuffleTick()
    {
        PlayConfiguredSFX(roleShuffleTickSFX);
    }

    public void PlayRoleReveal()
    {
        PlayConfiguredSFX(roleRevealSFX);
    }

    // Countdown
    public void PlayCountdownTick()
    {
        PlayConfiguredSFX(countdownTickSFX);
    }

    public void PlayCountdownGo()
    {
        PlayConfiguredSFX(countdownGoSFX);
    }

    // Tag Result
    public void PlayPlayerTagged()
    {
        PlayConfiguredSFX(playerTaggedSFX);
    }

    public void PlayPlayerEvaded()
    {
        PlayConfiguredSFX(playerEvadedSFX);
    }

    public void PlayResultDisplaySFX()
    {
        PlayConfiguredSFX(resultDisplaySFX);
    }

    // Tokens
    public void PlayTokenSpawn()
    {
        PlayConfiguredSFX(tokenSpawnSFX);
    }


    /// <summary>
    /// Registers an AudioSource that plays gameplay SFX outside the pooled
    /// AudioManager voices (for example, character locomotion loops).
    /// </summary>
    public void RegisterSFXSource(AudioSource source)
    {
        if (source == null)
            return;

        registeredSFXSources.Add(source);

        // A source registered while paused must not continue gameplay audio.
        if (IsSFXPaused && source.isPlaying)
        {
            source.Pause();
            pausedSFXSources.Add(source);
        }
    }

    public void UnregisterSFXSource(AudioSource source)
    {
        if (source == null)
            return;

        registeredSFXSources.Remove(source);
        pausedSFXSources.Remove(source);
    }

    /// <summary>
    /// Pauses every currently playing SFX source while leaving BGM alone.
    /// Playback positions are preserved by AudioSource.Pause().
    /// </summary>
    public void PauseAllSFX()
    {
        if (IsSFXPaused)
            return;

        IsSFXPaused = true;
        pausedSFXSources.Clear();

        PauseSFXSource(sfxSource);

        for (int i = 0; i < voicePool.Count; i++)
            PauseSFXSource(voicePool[i]);

        foreach (AudioSource source in registeredSFXSources)
            PauseSFXSource(source);
    }

    /// <summary>
    /// Resumes only the SFX sources that were playing when the game paused.
    /// </summary>
    public void ResumeAllSFX()
    {
        if (!IsSFXPaused)
            return;

        IsSFXPaused = false;

        foreach (AudioSource source in pausedSFXSources)
        {
            if (source != null)
                source.UnPause();
        }

        pausedSFXSources.Clear();
    }

    private void PauseSFXSource(AudioSource source)
    {
        if (source == null || !source.isPlaying)
            return;

        source.Pause();
        pausedSFXSources.Add(source);
    }

    public void SetSFXVolume(float volume)
    {
        sfxVolume = Mathf.Clamp01(volume);

        if (sfxSource != null)
            sfxSource.volume = sfxVolume;

        if (uiSFXSource != null)
            uiSFXSource.volume = sfxVolume;

        for (int i = 0; i < voicePool.Count; i++)
        {
            if (voicePool[i] != null)
                voicePool[i].volume = sfxVolume;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void InitializeBGM()
    {
        if (bgmSource == null)
        {
            GameObject bgmObject = new GameObject("BGM_Source");
            bgmObject.transform.SetParent(transform);

            bgmSource = bgmObject.AddComponent<AudioSource>();
        }

        bgmSource.playOnAwake = false;
        bgmSource.loop = true;
        bgmSource.spatialBlend = 0f;
        bgmSource.volume = 0f;

        if (bgmMixerGroup != null)
            bgmSource.outputAudioMixerGroup = bgmMixerGroup;
    }

    public void PlayBGM(AudioClip clip, bool loop = true)
    {
        if (clip == null || bgmSource == null)
            return;

        // Avoid restarting the same track unnecessarily.
        if (bgmSource.clip == clip && bgmSource.isPlaying)
        {
            bgmSource.loop = loop;
            return;
        }

        StopBGMFade();

        bgmSource.Stop();
        bgmSource.clip = clip;
        bgmSource.loop = loop;
        bgmSource.volume = 0f;
        bgmSource.Play();

        bgmFadeCoroutine = StartCoroutine(
            FadeBGM(bgmVolume, bgmFadeDuration)
        );
    }

    public void FadeOutBGM(Action onComplete)
    {
        if (bgmSource == null || !bgmSource.isPlaying)
        {
            onComplete?.Invoke();
            return;
        }

        StopBGMFade();

        bgmFadeCoroutine = StartCoroutine(
            FadeOutBGMCoroutine(onComplete)
        );
    }

    private IEnumerator FadeOutBGMCoroutine(Action onComplete)
    {
        yield return FadeBGM(0f, bgmFadeDuration);

        bgmSource.Stop();
        bgmSource.clip = null;

        bgmFadeCoroutine = null;

        onComplete?.Invoke();
    }

    private IEnumerator FadeBGM(float targetVolume, float duration)
    {
        float startVolume = bgmSource.volume;

        if (duration <= 0f)
        {
            bgmSource.volume = targetVolume;
            yield break;
        }

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            bgmSource.volume = Mathf.Lerp(
                startVolume,
                targetVolume,
                Mathf.Clamp01(elapsed / duration)
            );

            yield return null;
        }

        bgmSource.volume = targetVolume;
    }

    public void SetBGMVolume(float volume)
    {
        bgmVolume = Mathf.Clamp01(volume);

        if (bgmSource != null && bgmSource.isPlaying)
            bgmSource.volume = bgmVolume;
    }

    private void StopBGMFade()
    {
        if (bgmFadeCoroutine == null)
            return;

        StopCoroutine(bgmFadeCoroutine);
        bgmFadeCoroutine = null;
    }
}
