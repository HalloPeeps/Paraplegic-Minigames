using UnityEngine;


public abstract class StatusEffect : MonoBehaviour
{
    public EffectManager Manager { get; set; }

    protected float ProbabilityScale => Manager != null ? Manager.ProbabilityScale : 1f;

    public abstract void Begin();
    public virtual void End() { }
}
