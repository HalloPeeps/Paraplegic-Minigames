using UnityEngine;

public class TourettesEffect : StatusEffect
{
    bool applied;

    public override void Begin()
    {
        var pointer = PointerService.Instance;
        var text = TextInputService.Instance;
        if (pointer == null) { Debug.LogWarning("TourettesEffect: there is no PointerService in the scene."); return; }

        pointer.AcquireVirtual();
        pointer.ClickRepeat *= 2;
        pointer.AddJolt();
        if (text != null) text.Repeat *= 2;
        applied = true;
    }

    public override void End()
    {
        var pointer = PointerService.Instance;
        var text = TextInputService.Instance;
        if (!applied || pointer == null) return;

        pointer.ClickRepeat = Mathf.Max(1, pointer.ClickRepeat / 2);
        pointer.RemoveJolt();
        pointer.ReleaseVirtual();
        if (text != null) text.Repeat = Mathf.Max(1, text.Repeat / 2);
        pointer.JoltRate = 1f;
        applied = false;
    }

    void Update()
    {
        if (applied && PointerService.Instance != null) PointerService.Instance.JoltRate = ProbabilityScale;
    }
}
