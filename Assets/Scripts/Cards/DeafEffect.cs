using UnityEngine;

/// <summary>
/// Deaf: the player hears pure white noise. Once, when the minigame starts, there is a 1 in "musicOneIn"
/// chance that the music plays instead. EffectManager fills in the music from its own Deaf Music slot.
/// </summary>
public class DeafEffect : StatusEffect
{
    [Tooltip("Your music. Empty means white noise only.")]
    public AudioClip music;
    [Tooltip("1000 means a 1 in 1000 chance, rolled once when the minigame starts.")]
    public int musicOneIn = 1000;
    [Range(0f, 1f)] public float noiseVolume = 0.4f;
    [Range(0f, 1f)] public float musicVolume = 0.8f;

    AudioSource source;
    AudioClip generatedNoise;

    public override void Begin()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 0f;   // plain stereo, not 3D
        source.loop = true;

        // 1 in musicOneIn, scaled by the global probability multiplier.
        float chance = Mathf.Clamp01(ProbabilityScale / Mathf.Max(1, musicOneIn));
        bool playMusic = music != null && UnityEngine.Random.value < chance;
        if (playMusic)
        {
            source.clip = music;
            source.volume = musicVolume;
        }
        else
        {
            generatedNoise = MakeWhiteNoise();
            source.clip = generatedNoise;
            source.volume = noiseVolume;
        }
        source.Play();
    }

    public override void End()
    {
        if (source != null) source.Stop();
        if (generatedNoise != null) Destroy(generatedNoise);
    }

    static AudioClip MakeWhiteNoise()
    {
        const int sampleRate = 44100;
        var data = new float[sampleRate * 2];   // 2 seconds, looped
        var rng = new System.Random();
        for (int i = 0; i < data.Length; i++) data[i] = (float)(rng.NextDouble() * 2.0 - 1.0);

        var clip = AudioClip.Create("WhiteNoise", data.Length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
