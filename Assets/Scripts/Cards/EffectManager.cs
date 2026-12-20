using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns restriction cards into running status effects. Give it the cards that are applied to this player
/// and it creates each card's effect and starts it. ClearAll stops and removes them all.
/// No prefabs are needed: the effects are created by code from the card's kind.
/// You normally don't touch this directly: EffectSystem adds it and fills in its settings.
/// </summary>
public class EffectManager : MonoBehaviour
{
    [Header("Probabilities")]
    [Tooltip("Scales every random chance in the effects at once. 1 is normal, 2 is twice as likely, 0 turns them all off.")]
    [Min(0f)] [SerializeField] float probabilityScale = 1f;

    [Header("Deaf")]
    [SerializeField] AudioClip deafMusic;
    [Tooltip("1000 means a 1 in 1000 chance, rolled once when the effect starts.")]
    [Min(1)] [SerializeField] int deafMusicOneIn = 1000;

    [Header("Schizophrenia")]
    [SerializeField] Sprite[] schizophreniaImages;
    [Tooltip("1000 means a 1 in 1000 chance every frame.")]
    [Min(1)] [SerializeField] int schizophreniaOneInFrames = 1000;
    [Min(0.1f)] [SerializeField] float schizophreniaFadeSeconds = 1.5f;

    [Tooltip("Where effects are created. Leave empty to use this object.")]
    [SerializeField] Transform effectsParent;

    readonly List<StatusEffect> active = new List<StatusEffect>();

    public int ActiveCount => active.Count;

    /// <summary>The global probability multiplier. Can be changed while the game runs.</summary>
    public float ProbabilityScale { get => probabilityScale; set => probabilityScale = Mathf.Max(0f, value); }

    public AudioClip DeafMusic { get => deafMusic; set => deafMusic = value; }
    public int DeafMusicOneIn { get => deafMusicOneIn; set => deafMusicOneIn = Mathf.Max(1, value); }
    public Sprite[] SchizophreniaImages { get => schizophreniaImages; set => schizophreniaImages = value; }
    public int SchizophreniaOneInFrames { get => schizophreniaOneInFrames; set => schizophreniaOneInFrames = Mathf.Max(1, value); }
    public float SchizophreniaFadeSeconds { get => schizophreniaFadeSeconds; set => schizophreniaFadeSeconds = Mathf.Max(0.1f, value); }

    /// <summary>Starts the effect of every card in the list. Cards that have no effect are skipped.</summary>
    public void Apply(IEnumerable<CardData> cards)
    {
        foreach (var card in cards) Apply(card);
    }

    public void Apply(CardData card)
    {
        if (card == null) return;

        var effect = Create(card.Kind);
        if (effect == null) return;   // strategic cards have no status effect

        effect.Manager = this;
        active.Add(effect);
        effect.Begin();
    }

    StatusEffect Create(CardKind kind)
    {
        if (CardKinds.CategoryOf(kind) != CardCategory.Restriction) return null;

        var go = new GameObject(kind + "Effect");
        go.transform.SetParent(effectsParent != null ? effectsParent : transform, false);

        switch (kind)
        {
            case CardKind.Blindness:
                return go.AddComponent<BlindnessEffect>();

            case CardKind.Deaf:
                var deaf = go.AddComponent<DeafEffect>();
                deaf.music = deafMusic;
                deaf.musicOneIn = deafMusicOneIn;
                return deaf;

            case CardKind.Schizophrenia:
                var schizo = go.AddComponent<SchizophreniaEffect>();
                schizo.images = schizophreniaImages;
                schizo.chancePerFrame = 1f / Mathf.Max(1, schizophreniaOneInFrames);
                schizo.fadeSeconds = schizophreniaFadeSeconds;
                return schizo;

            case CardKind.Fingerless:
                return go.AddComponent<FingerlessEffect>();

            case CardKind.Scissorhands:
                return go.AddComponent<ScissorhandsEffect>();

            case CardKind.Tourettes:
                return go.AddComponent<TourettesEffect>();
        }

        Destroy(go);
        return null;
    }

    /// <summary>Stops every running effect and removes it.</summary>
    public void ClearAll()
    {
        foreach (var e in active)
        {
            if (e == null) continue;
            e.End();
            Destroy(e.gameObject);
        }
        active.Clear();
    }

    void OnDisable()
    {
        ClearAll();
    }
}
