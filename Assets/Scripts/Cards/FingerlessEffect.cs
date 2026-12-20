using UnityEngine;

/// <summary>Fingerless: the cursor moves slowly. 0.3 means 30% of normal speed.</summary>
public class FingerlessEffect : StatusEffect
{
    [Range(0.05f, 1f)] [SerializeField] float speed = 0.3f;

    bool applied;

    public override void Begin()
    {
        var pointer = PointerService.Instance;
        if (pointer == null) { Debug.LogWarning("FingerlessEffect: there is no PointerService in the scene."); return; }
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
