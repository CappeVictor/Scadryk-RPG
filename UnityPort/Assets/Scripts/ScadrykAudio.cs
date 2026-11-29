using System.Collections;
using UnityEngine;

public enum ScadrykCue { Sword, Dash, Pulse, Power, Warning, Impact, Hurt, Portal, Victory, Memory, LaneWarning, VolleyWarning, AreaWarning, SupportWarning, FinalBossWarning, PlayerStrike, PlayerFinisher, PlayerPowerImpact, CoastalCurrent, EchoReleased, FinalVolleyWarning, FinalStarfallWarning, FinalWaveWarning, SaltCrosswind, NimaFarewell, VerdantCrescentImpact, SaltburstImpact, TidebreakerImpact, SupportHeal, DryFootstep, SaltFootstep, WetFootstep, BellRefrainWarning, SaltFractureWarning }

/// <summary>Original, lightweight synthesized motifs and combat signals; no external audio assets.</summary>
public sealed class ScadrykAudio : MonoBehaviour
{
    private const int SampleRate = 22050;
    private static ScadrykAudio instance;
    private AudioSource music, transitionMusic, combatMusic, effects;
    private readonly AudioSource[] warningVoices = new AudioSource[MaxConcurrentWarningCues];
    private readonly float[] warningVoiceEndsAt = new float[MaxConcurrentWarningCues];
    private readonly float[] warningVoiceGains = new float[MaxConcurrentWarningCues];
    private readonly ulong[] warningVoiceTokens = new ulong[MaxConcurrentWarningCues];
    private static ulong nextWarningToken;
    internal bool WarningsPaused { get; private set; }
    private Coroutine musicTransition;
    private float musicEnvelope = 1f, transitionEnvelope, combatEnvelope, combatTarget;
    private float warningMixEnvelope, warningDuckUntil;
    private const float ContextFadeDuration = 1.25f;
    private const float CombatIntensityFadeDuration = 0.85f;
    internal const float WarningMusicDuckLevel = 0.62f;
    internal const float WarningEffectsDuckLevel = 0.72f;
    internal const int MaxConcurrentWarningCues = 4;
    private const float WarningPan = 0.45f;
    private const float WarningCenterWidth = 1.25f;
    private AudioClip[] biomeLoops;
    private AudioClip combatLoop;
    private AudioClip[] cueClips;
    private readonly float[] nextCueAt = new float[System.Enum.GetValues(typeof(ScadrykCue)).Length];
    internal bool HasCue(ScadrykCue cue) => cueClips != null && (int)cue >= 0 && (int)cue < cueClips.Length;
    internal string CueClipName(ScadrykCue cue) => HasCue(cue) && cueClips[(int)cue] != null ? cueClips[(int)cue].name : string.Empty;
    internal float CueDuration(ScadrykCue cue) => HasCue(cue) && cueClips[(int)cue] != null ? cueClips[(int)cue].length : 0f;
    internal bool HasCombatLayer => combatMusic != null && combatMusic.clip != null && combatMusic.clip == combatLoop;

    private void Awake()
    {
        ScadrykSettings.InitializeWarningVolume();
        instance = this;
        music = gameObject.AddComponent<AudioSource>();
        music.loop = true;
        music.playOnAwake = false;
        transitionMusic = gameObject.AddComponent<AudioSource>();
        transitionMusic.loop = true;
        transitionMusic.playOnAwake = false;
        combatMusic = gameObject.AddComponent<AudioSource>();
        combatMusic.loop = true;
        combatMusic.playOnAwake = false;
        combatMusic.spatialBlend = 0f;
        combatLoop = MakeCombatLoop();
        combatMusic.clip = combatLoop;
        effects = gameObject.AddComponent<AudioSource>();
        effects.playOnAwake = false;
        for (int voice = 0; voice < warningVoices.Length; voice++)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 32;
            warningVoices[voice] = source;
        }
        biomeLoops = new[] {
            MakeLoop("Roots remember", 110f, new[] { 0, 3, 5, 7 }),
            MakeLoop("Salt remembers", 146.83f, new[] { 0, 2, 7, 5 }),
            MakeLoop("Bells remember", 123.47f, new[] { 0, 5, 2, 7 }),
            MakeLoop("The silence breaks", 82.41f, new[] { 0, 1, 7, 6 })
        };
        cueClips = new[] {
            MakeCue("Nara sword", 410f, 0.16f, 0.46f), MakeCue("Nara dash", 250f, 0.13f, 0.24f),
            MakeCue("Nara pulse", 330f, 0.32f, 0.33f), MakeCue("Nara power charge", 520f, 0.12f, 0.26f),
            MakeCue("Echo warning", 160f, 0.27f, 0.24f), MakeCue("Echo impact", 95f, 0.22f, 0.38f),
            MakeCue("Nara hurt", 135f, 0.25f, 0.4f), MakeCue("Portal passage", 290f, 0.65f, 0.25f),
            MakeCue("Voices return", 440f, 0.9f, 0.32f), MakeCue("Nima remembers", 365f, 0.48f, 0.2f),
            MakeCue("Root lane warning", 112f, 0.34f, 0.3f), MakeCue("Crystal volley warning", 690f, 0.22f, 0.22f),
            MakeCue("Echo area warning", 215f, 0.42f, 0.28f), MakeCue("Weaver support warning", 810f, 0.31f, 0.18f),
            MakeCue("Void herald warning", 146.83f, 0.58f, 0.34f), MakeCue("Nara strike confirmed", 880f, 0.1f, 0.24f),
            MakeCue("Nara finisher confirmed", 660f, 0.2f, 0.36f), MakeCue("Nara power impact", 760f, 0.18f, 0.42f),
            MakeCue("Coastal cross-current", 310f, 0.32f, 0.16f), MakeEchoReleaseCue(),
            MakeNoteMotif("Herald remembered volley", new[] { 392f, 294f, 220f }, 0.12f, 0.055f, 0.26f),
            MakeNoteMotif("Herald falling memory", new[] { 196f, 392f, 587f }, 0.16f, 0.045f, 0.24f),
            MakeNoteMotif("Herald void wave", new[] { 110f, 110f, 165f }, 0.17f, 0.075f, 0.28f),
            MakeCue("Salt grains in the crosswind", 238f, 0.42f, 0.13f), MakeNimaFarewellCue(),
            MakePowerImpactCue("Verdant crescent impact", 440f, 0),
            MakePowerImpactCue("Saltburst impact", 246.94f, 1),
            MakePowerImpactCue("Tidebreaker impact", 146.83f, 2),
            MakeNoteMotif("Weaver heal confirmed", new[] { 523.25f, 783.99f }, 0.105f, 0.02f, 0.2f),
            MakeFootstepCue("Footstep on dry ground", 0.075f, 139f, 0.19f, 0.31f),
            MakeFootstepCue("Footstep on salt", 0.092f, 220f, 0.58f, 0.67f),
            MakeFootstepCue("Footstep in water", 0.135f, 356f, 0.37f, 0.39f),
            MakeNoteMotif("Chorus guardian returning bell", new[] { 329.63f, 220f, 329.63f }, 0.16f, 0.06f, 0.28f),
            MakeNoteMotif("Salt guardian fracture", new[] { 587.33f, 293.66f }, 0.20f, 0.08f, 0.26f)
        };
        ApplyOutputVolumes();
    }

    private void Update()
    {
        combatEnvelope = BlendCombatIntensity(combatEnvelope, combatTarget, Time.unscaledDeltaTime);
        float warningVolume = ScadrykSettings.WarningVolume;
        warningMixEnvelope = BlendWarningMixEnvelope(warningMixEnvelope,
            WarningsPaused || Time.time >= warningDuckUntil ? 0f : warningVolume, Time.unscaledDeltaTime);
        ApplyOutputVolumes();
        if (combatMusic != null)
        {
            if (combatTarget > 0f && !combatMusic.isPlaying) combatMusic.Play();
            else if (combatTarget <= 0f && combatEnvelope <= 0.001f && combatMusic.isPlaying) combatMusic.Stop();
        }
    }

    private void ApplyOutputVolumes()
    {
        float musicVolume = ScadrykSettings.MusicVolume;
        float effectsVolume = ScadrykSettings.EffectsVolume;
        float warningMusicEnvelope = Mathf.Lerp(1f, WarningMusicDuckLevel, warningMixEnvelope);
        if (music != null) music.volume = OutputVolume(musicVolume, 0.34f, musicEnvelope * warningMusicEnvelope);
        if (transitionMusic != null) transitionMusic.volume = OutputVolume(musicVolume, 0.34f, transitionEnvelope * warningMusicEnvelope);
        if (combatMusic != null) combatMusic.volume = OutputVolume(musicVolume, 0.11f, combatEnvelope * warningMusicEnvelope);
        float effectGain = OutputVolume(effectsVolume, 0.65f, Mathf.Lerp(1f, WarningEffectsDuckLevel, warningMixEnvelope));
        if (effects != null) effects.volume = effectGain;

        float now = Time.time;
        int activeWarnings = 0;
        for (int voice = 0; voice < warningVoices.Length; voice++)
            if (warningVoiceEndsAt[voice] > now) activeWarnings++;
        float targetGain = WarningCueVolumeScale(activeWarnings - 1);
        float warningGain = OutputVolume(ScadrykSettings.WarningVolume, 0.65f, 1f);
        for (int voice = 0; voice < warningVoices.Length; voice++)
        {
            if (warningVoiceEndsAt[voice] <= now) continue;
            warningVoiceGains[voice] = Mathf.MoveTowards(warningVoiceGains[voice], targetGain, 9f * Time.unscaledDeltaTime);
            warningVoices[voice].volume = warningGain * warningVoiceGains[voice];
        }
    }

    internal void SetWarningsPaused(bool paused)
    {
        if (WarningsPaused == paused) return;
        WarningsPaused = paused;
        for (int voice = 0; voice < warningVoices.Length; voice++)
        {
            if (warningVoiceEndsAt[voice] <= Time.time) continue;
            if (paused) warningVoices[voice].Pause();
            else warningVoices[voice].UnPause();
        }
    }

    internal void ClearWarningCues()
    {
        for (int voice = 0; voice < warningVoices.Length; voice++)
        {
            warningVoices[voice].Stop();
            warningVoiceEndsAt[voice] = 0f;
            warningVoiceTokens[voice] = 0;
        }
        warningDuckUntil = 0f;
    }

    internal static float OutputVolume(float setting, float channelGain, float envelope) =>
        Mathf.Clamp01(setting) * Mathf.Clamp01(channelGain) * Mathf.Clamp01(envelope);

    public void SetCombatIntensity(float intensity)
    {
        combatTarget = Mathf.Clamp01(intensity);
        if (combatTarget > 0f && combatMusic != null && combatMusic.clip != null && !combatMusic.isPlaying) combatMusic.Play();
    }

    internal static float CombatIntensityFor(int activeEnemies, bool bossEncounter, bool paused)
    {
        if (paused || activeEnemies <= 0) return 0f;
        if (bossEncounter) return 1f;
        return Mathf.Lerp(0.32f, 0.78f, Mathf.Clamp01((activeEnemies - 1f) / 3f));
    }

    internal static float BlendCombatIntensity(float current, float target, float deltaTime) =>
        Mathf.MoveTowards(current, target, Mathf.Max(0f, deltaTime) / CombatIntensityFadeDuration);

    internal static ScadrykCue FootstepCueFor(int biome, bool wet) =>
        wet ? ScadrykCue.WetFootstep : biome == 1 ? ScadrykCue.SaltFootstep : ScadrykCue.DryFootstep;

    internal static float BlendWarningMixEnvelope(float current, float warningVolume, float deltaTime)
    {
        float target = Mathf.Clamp01(warningVolume / ScadrykSettings.DefaultEffectsVolume);
        return Mathf.MoveTowards(current, target, Mathf.Max(0f, deltaTime) / (target > current ? 0.06f : 0.48f));
    }

    internal static float WarningCueVolumeScale(int overlappingWarnings) => 0.8f / Mathf.Sqrt(Mathf.Max(1, overlappingWarnings + 1));
    internal static bool CanPlayWarningCue(int overlappingWarnings) => overlappingWarnings < MaxConcurrentWarningCues;
    internal string BiomeLoopName(int biome) => biomeLoops != null && biome >= 0 && biome < biomeLoops.Length && biomeLoops[biome] != null
        ? biomeLoops[biome].name : string.Empty;
    internal float BiomeLoopDuration(int biome) => biomeLoops != null && biome >= 0 && biome < biomeLoops.Length && biomeLoops[biome] != null
        ? biomeLoops[biome].length : 0f;
    internal static ScadrykCue AbilityImpactCue(int ability) => Mathf.Clamp(ability, 0, 2) switch
    {
        0 => ScadrykCue.VerdantCrescentImpact,
        1 => ScadrykCue.SaltburstImpact,
        _ => ScadrykCue.TidebreakerImpact
    };

    public void SetContext(int biome, bool finalBoss)
    {
        int index = finalBoss ? 3 : Mathf.Clamp(biome, 0, 2);
        AudioClip target = biomeLoops[index];
        if (musicTransition != null)
        {
            if (transitionMusic.clip == target) return;
            StopCoroutine(musicTransition);
            musicTransition = null;
            if (music.clip == target)
            {
                SwapMusicChannels();
                musicTransition = StartCoroutine(CrossfadeMusic());
                return;
            }

            if (transitionEnvelope > musicEnvelope) SwapMusicChannels();
            transitionMusic.Stop();
            transitionEnvelope = 0f;
        }

        if (music.clip == target)
        {
            musicEnvelope = 1f;
            return;
        }

        if (music.clip == null)
        {
            music.clip = target;
            musicEnvelope = 1f;
            music.Play();
            return;
        }

        transitionMusic.clip = target;
        transitionEnvelope = 0f;
        ApplyOutputVolumes();
        transitionMusic.Play();
        musicTransition = StartCoroutine(CrossfadeMusic());
    }

    private void SwapMusicChannels()
    {
        (music, transitionMusic) = (transitionMusic, music);
        (musicEnvelope, transitionEnvelope) = (transitionEnvelope, musicEnvelope);
    }

    internal static Vector2 MusicCrossfadeEnvelopes(float outgoing, float incoming, float progress)
    {
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
        float startAngle = Mathf.Atan2(incoming, outgoing);
        float angle = Mathf.Lerp(startAngle, Mathf.PI * 0.5f, blend);
        float magnitude = Mathf.Lerp(new Vector2(outgoing, incoming).magnitude, 1f, blend);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * magnitude;
    }

    private IEnumerator CrossfadeMusic()
    {
        float outgoingAtStart = musicEnvelope;
        float incomingAtStart = transitionEnvelope;
        float elapsed = 0f;
        while (elapsed < ContextFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            Vector2 envelopes = MusicCrossfadeEnvelopes(outgoingAtStart, incomingAtStart, elapsed / ContextFadeDuration);
            musicEnvelope = envelopes.x;
            transitionEnvelope = envelopes.y;
            yield return null;
        }

        music.Stop();
        SwapMusicChannels();
        musicEnvelope = 1f;
        transitionEnvelope = 0f;
        musicTransition = null;
    }

    public static void Play(ScadrykCue cue) => Play(cue, 0f);

    internal static ulong PlayWarningFrom(ScadrykCue cue, float threatX, float listenerX) =>
        Play(cue, WarningStereoPan(threatX - listenerX));

    internal static int FindWarningVoice(ulong[] tokens, ulong token) =>
        token == 0 ? -1 : System.Array.IndexOf(tokens, token);

    internal static void StopWarning(ulong token)
    {
        ScadrykAudio output = instance;
        if (output == null || token == 0) return;
        int voice = FindWarningVoice(output.warningVoiceTokens, token);
        float now = Time.time;
        if (voice < 0 || output.warningVoiceEndsAt[voice] <= now) return;

        output.warningVoices[voice].Stop();
        output.warningVoiceEndsAt[voice] = 0f;
        output.warningVoiceTokens[voice] = 0;
        float lastWarningEnd = 0f;
        foreach (float endsAt in output.warningVoiceEndsAt)
            if (endsAt > now) lastWarningEnd = Mathf.Max(lastWarningEnd, endsAt);
        output.warningDuckUntil = lastWarningEnd > 0f ? lastWarningEnd + 0.12f : 0f;
    }

    internal static float WarningStereoPan(float horizontalOffset)
    {
        if (horizontalOffset < -WarningCenterWidth) return -WarningPan;
        if (horizontalOffset > WarningCenterWidth) return WarningPan;
        return 0f;
    }

    private static ulong Play(ScadrykCue cue, float warningPan)
    {
        if (instance == null || instance.effects == null) return 0;
        int index = (int)cue;
        if (index < 0 || index >= instance.cueClips.Length || Time.unscaledTime < instance.nextCueAt[index]) return 0;
        bool warning = IsWarningCue(cue);
        ulong token = warning ? instance.TryPlayWarning(instance.cueClips[index], warningPan) : 0;
        if (warning && token == 0) return 0;
        if (!warning) instance.effects.PlayOneShot(instance.cueClips[index]);
        instance.nextCueAt[index] = Time.unscaledTime + (cue == ScadrykCue.Impact || warning ? 0.13f : 0.04f);
        return token;
    }

    private ulong TryPlayWarning(AudioClip clip, float pan)
    {
        float level = ScadrykSettings.WarningVolume;
        if (WarningsPaused || level <= 0f) return 0;
        float now = Time.time;
        int overlapping = 0, available = -1;
        for (int voice = 0; voice < warningVoices.Length; voice++)
        {
            if (warningVoiceEndsAt[voice] > now) overlapping++;
            else if (available < 0) available = voice;
        }
        if (!CanPlayWarningCue(overlapping)) return 0;
        AudioSource output = warningVoices[available];
        warningVoiceGains[available] = WarningCueVolumeScale(overlapping);
        output.volume = OutputVolume(level, 0.65f, warningVoiceGains[available]);
        output.panStereo = pan;
        output.clip = clip;
        output.Play();
        warningVoiceEndsAt[available] = now + clip.length;
        warningDuckUntil = Mathf.Max(warningDuckUntil, warningVoiceEndsAt[available] + 0.12f);
        warningVoiceTokens[available] = ++nextWarningToken;
        return warningVoiceTokens[available];
    }

    private static bool IsWarningCue(ScadrykCue cue) => cue is ScadrykCue.Warning or ScadrykCue.LaneWarning or ScadrykCue.VolleyWarning or
        ScadrykCue.AreaWarning or ScadrykCue.SupportWarning or ScadrykCue.FinalBossWarning or
        ScadrykCue.FinalVolleyWarning or ScadrykCue.FinalStarfallWarning or ScadrykCue.FinalWaveWarning or
        ScadrykCue.BellRefrainWarning or ScadrykCue.SaltFractureWarning;

    private static AudioClip MakeLoop(string name, float root, int[] motifSemitones)
    {
        const float duration = 8f;
        const float sectionCrossfade = 0.32f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        if (motifSemitones == null || motifSemitones.Length == 0) motifSemitones = new[] { 0 };
        float sectionLength = duration / motifSemitones.Length;
        var chordRoots = new float[motifSemitones.Length];
        for (int section = 0; section < motifSemitones.Length; section++)
            chordRoots[section] = root * Mathf.Pow(2f, motifSemitones[section] / 12f);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float edge = Mathf.Min(1f, Mathf.Min(t, duration - t) * 6f);
            int section = Mathf.Min(motifSemitones.Length - 1, Mathf.FloorToInt(t / sectionLength));
            int previousSection = (section + motifSemitones.Length - 1) % motifSemitones.Length;
            float sectionTime = t - section * sectionLength;
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sectionTime / sectionCrossfade));
            float chordRoot = chordRoots[section];
            float previousRoot = chordRoots[previousSection];
            float pad = Mathf.Lerp(
                Mathf.Sin(2f * Mathf.PI * previousRoot * t) * 0.095f + Mathf.Sin(2f * Mathf.PI * previousRoot * 1.5f * t) * 0.045f,
                Mathf.Sin(2f * Mathf.PI * chordRoot * t) * 0.095f + Mathf.Sin(2f * Mathf.PI * chordRoot * 1.5f * t) * 0.045f,
                blend);
            float beat = sectionTime;
            float bellAttack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(beat / 0.018f));
            float bellRoot = chordRoot * 2f;
            float bell = (Mathf.Sin(2f * Mathf.PI * bellRoot * t) + 0.24f * Mathf.Sin(2f * Mathf.PI * bellRoot * 2.01f * t)) *
                bellAttack * Mathf.Exp(-beat * 2.2f) * 0.052f;
            data[i] = (pad * (0.82f + 0.18f * Mathf.Sin(t * 0.8f)) + bell) * edge;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeCombatLoop()
    {
        const float duration = 8f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beat = t % 0.5f;
            int beatInBar = Mathf.FloorToInt(t / 0.5f) % 4;
            float accent = beatInBar == 0 ? 1f : 0.62f;
            float edge = Mathf.Min(1f, Mathf.Min(t, duration - t) * 8f);
            float bass = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.055f +
                Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.025f;
            float pulse = Mathf.Sin(2f * Mathf.PI * 82.41f * beat) * Mathf.Exp(-beat * 13f) * 0.105f * accent;
            float chime = Mathf.Sin(2f * Mathf.PI * 293.66f * t) * Mathf.Exp(-beat * 5f) * 0.035f;
            data[i] = (bass + pulse + chime) * edge;
        }
        AudioClip clip = AudioClip.Create("Scadryk combat undercurrent", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeCue(string name, float frequency, float duration, float strength)
    {
        int count = Mathf.CeilToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float envelope = Mathf.Sin(Mathf.PI * i / count) * Mathf.Exp(-t * 3f);
            float sweep = frequency * (1f + 0.28f * (1f - t / duration));
            data[i] = (Mathf.Sin(2f * Mathf.PI * sweep * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * sweep * 2.01f * t)) * envelope * strength;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeFootstepCue(string name, float duration, float frequency, float noiseMix, float roughness)
    {
        int count = Mathf.CeilToInt(SampleRate * duration);
        var data = new float[count];
        var noise = new System.Random(379);
        float filtered = 0f;
        for (int i = 0; i < count; i++)
        {
            float progress = (float)i / (count - 1);
            float envelope = Mathf.Min(1f, progress * 32f) * (1f - progress) * (1f - progress);
            float t = i / (float)SampleRate;
            filtered = Mathf.Lerp(filtered, (float)noise.NextDouble() * 2f - 1f, roughness);
            float thud = Mathf.Sin(2f * Mathf.PI * frequency * t * (1f - progress * 0.28f));
            data[i] = Mathf.Lerp(thud, filtered, noiseMix) * envelope * 0.15f;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakePowerImpactCue(string name, float root, int character)
    {
        float duration = character == 0 ? 0.25f : character == 1 ? 0.32f : 0.38f;
        int count = Mathf.CeilToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float progress = Mathf.Clamp01(t / duration);
            float sample;
            if (character == 0)
            {
                float sweep = root * Mathf.Lerp(2.25f, 0.72f, progress);
                float edge = Mathf.Sin(Mathf.PI * progress) * Mathf.Exp(-t * 2.4f);
                sample = (Mathf.Sin(2f * Mathf.PI * sweep * t) + 0.24f * Mathf.Sin(2f * Mathf.PI * sweep * 2.03f * t)) * edge * 0.25f;
            }
            else if (character == 1)
            {
                float crack = Mathf.Sin(2f * Mathf.PI * root * 6.7f * t) * Mathf.Exp(-t * 32f) * 0.19f;
                float crystal = Mathf.Sin(2f * Mathf.PI * root * 2.52f * t) * Mathf.Exp(-t * 8f) +
                    0.36f * Mathf.Sin(2f * Mathf.PI * root * 4.03f * t) * Mathf.Exp(-t * 11f);
                sample = crack + crystal * 0.18f * Mathf.Sin(Mathf.PI * progress);
            }
            else
            {
                float swell = Mathf.Sin(Mathf.PI * Mathf.Min(1f, progress * 1.35f));
                float low = Mathf.Sin(2f * Mathf.PI * root * 0.72f * t) * Mathf.Exp(-t * 4f);
                float wash = Mathf.Sin(2f * Mathf.PI * root * (1.6f - progress * 0.55f) * t) * Mathf.Exp(-t * 3.2f);
                sample = (low * 0.28f + wash * 0.12f) * swell;
            }
            data[i] = sample;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeEchoReleaseCue()
    {
        const float firstNoteDuration = 0.22f;
        const float duration = 0.62f;
        int count = Mathf.CeilToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            bool secondNote = t >= firstNoteDuration;
            float noteTime = secondNote ? t - firstNoteDuration : t;
            float noteDuration = secondNote ? duration - firstNoteDuration : firstNoteDuration;
            float frequency = secondNote ? 659.25f : 523.25f;
            float envelope = Mathf.Sin(Mathf.PI * noteTime / noteDuration) * Mathf.Exp(-noteTime * 3.2f);
            float tone = Mathf.Sin(2f * Mathf.PI * frequency * noteTime) +
                0.22f * Mathf.Sin(2f * Mathf.PI * frequency * 2f * noteTime);
            data[i] = tone * envelope * 0.2f;
        }
        AudioClip clip = AudioClip.Create("Liberated echo — rising bell", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeNimaFarewellCue()
    {
        const float noteDuration = 0.24f;
        const float gap = 0.055f;
        float[] notes = { 659.25f, 523.25f, 392f };
        int count = Mathf.CeilToInt(SampleRate * (notes.Length * noteDuration + (notes.Length - 1) * gap));
        float[] data = new float[count];
        float step = noteDuration + gap;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            int note = Mathf.Min(notes.Length - 1, Mathf.FloorToInt(t / step));
            float noteTime = t - note * step;
            if (noteTime >= noteDuration) continue;
            float envelope = Mathf.Sin(Mathf.PI * noteTime / noteDuration) * Mathf.Exp(-noteTime * 2.8f);
            float tone = Mathf.Sin(2f * Mathf.PI * notes[note] * noteTime) +
                0.18f * Mathf.Sin(2f * Mathf.PI * notes[note] * 2f * noteTime);
            data[i] = tone * envelope * 0.16f;
        }
        AudioClip clip = AudioClip.Create("Nima — the last crossing", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeNoteMotif(string name, float[] frequencies, float noteDuration, float gap, float strength)
    {
        int noteCount = frequencies != null ? frequencies.Length : 0;
        if (noteCount == 0) return MakeCue(name, 146.83f, 0.28f, strength);
        int count = Mathf.CeilToInt(SampleRate * (noteCount * noteDuration + (noteCount - 1) * gap));
        float[] data = new float[count];
        float step = noteDuration + gap;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            int note = Mathf.Min(noteCount - 1, Mathf.FloorToInt(t / step));
            float noteTime = t - note * step;
            if (noteTime >= noteDuration) continue;
            float envelope = Mathf.Sin(Mathf.PI * noteTime / noteDuration) * Mathf.Exp(-noteTime * 3.5f);
            float frequency = frequencies[note];
            data[i] = (Mathf.Sin(2f * Mathf.PI * frequency * noteTime) +
                0.24f * Mathf.Sin(2f * Mathf.PI * frequency * 2f * noteTime)) * envelope * strength;
        }
        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
