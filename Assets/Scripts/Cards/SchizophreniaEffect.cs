using UnityEngine;


public class SchizophreniaEffect : StatusEffect
{
    [Tooltip("The pictures to flash. One is picked at random each time.")]
    public Sprite[] images;
    [Tooltip("0.001 is 1 in 1000 per frame.")]
    public float chancePerFrame = 0.001f;
    public float fadeSeconds = 1.5f;

    bool running;

    public override void Begin()
    {
        if (EffectOverlay.Instance == null) { Debug.LogWarning("SchizophreniaEffect: there is no EffectOverlay in the scene."); return; }
        if (images == null || images.Length == 0)
            Debug.LogWarning("SchizophreniaEffect: no images assigned, so it will flash plain white.");
        running = true;
    }

    void Update()
    {
        if (!running) return;
        if (UnityEngine.Random.value >= chancePerFrame * ProbabilityScale) return;

        Sprite pick = (images != null && images.Length > 0) ? images[UnityEngine.Random.Range(0, images.Length)] : null;
        EffectOverlay.Instance.Flash(pick, fadeSeconds);
    }

    public override void End()
    {
        running = false;
        if (EffectOverlay.Instance != null) EffectOverlay.Instance.ClearFlash();
    }
}
