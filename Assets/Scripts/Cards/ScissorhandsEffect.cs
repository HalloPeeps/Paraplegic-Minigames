using UnityEngine;

public class ScissorhandsEffect : StatusEffect
{
    [Range(1f, 10f)] [SerializeField] float speed = 4f;

    bool applied;

    public override void Begin()
    {
        var pointer = PointerService.Instance;
        if (pointer == null) { Debug.LogWarning("ScissorhandsEffect: there is no PointerService in the scene."); return; }
        pointer.AcquireVirtual();
        pointer.MultiplySensitivity(speed);
        applied = true;
    }

    public override void End()
    {
        var pointer = PointerService.Instance;
        if (!applied || pointer == null) return;
        pointer.DivideSensitivity(speed);
        pointer.ReleaseVirtual();
        applied = false;
    }
}
