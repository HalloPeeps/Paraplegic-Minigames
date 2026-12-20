using UnityEngine;

public class BlindnessEffect : StatusEffect
{
    public override void Begin()
    {
        if (EffectOverlay.Instance == null) { Debug.LogWarning("BlindnessEffect: there is no EffectOverlay in the scene."); return; }
        EffectOverlay.Instance.SetBlackout(true);
    }

    public override void End()
    {
        if (EffectOverlay.Instance != null) EffectOverlay.Instance.SetBlackout(false);
    }
}
