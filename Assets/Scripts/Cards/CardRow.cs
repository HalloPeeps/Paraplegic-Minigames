using System;
using System.Collections.Generic;
using UnityEngine;

public class CardRow : MonoBehaviour
{
    [SerializeField] CardView cardPrefab;
    [Tooltip("The empty object whose position and width define the row. Leave empty to use this object.")]
    [SerializeField] RectTransform container;
    [Tooltip("Used only for the card back frames. Can be empty.")]
    [SerializeField] DeckList deckList;

    [Header("Look")]
    [Tooltip("1 = full hand size (240 x 336). 0.65 = smaller, for the table.")]
    [SerializeField] float cardScale = 1f;
    [Tooltip("Space between cards when there is room.")]
    [SerializeField] float gap = 16f;
    [Tooltip("How far a hovered card rises.")]
    [SerializeField] float hoverLift = 90f;
    [Tooltip("New cards fly in from here (for example the deck pile). Can be empty.")]
    [SerializeField] Transform spawnFrom;

    [Header("Mouse")]
    [SerializeField] bool hoverEnabled = true;
    [SerializeField] bool clickEnabled = true;

    readonly List<CardView> cards = new List<CardView>();
    CardView hovered;
    bool baseHover, baseClick, pickMode;

    public event Action<CardView> CardClicked;

    public IReadOnlyList<CardView> Cards => cards;
    public int Count => cards.Count;

    void Awake()
    {
        if (container == null) container = (RectTransform)transform;
        baseHover = hoverEnabled;
        baseClick = clickEnabled;
    }

    public void SetPickMode(bool on)
    {
        if (on == pickMode) return;
        pickMode = on;
        hoverEnabled = on || baseHover;
        clickEnabled = on || baseClick;
        foreach (var c in cards) if (c != null) c.Interactable = hoverEnabled || clickEnabled;
        if (!on) { hovered = null; Relayout(); }
    }

    public int IndexOf(CardView view)
    {
        return cards.IndexOf(view);
    }

    public void Remove(CardView view)
    {
        if (view == null) return;
        Take(view);
        Destroy(view.gameObject);
    }

    public CardView AddCard(CardData data, bool faceUp)
    {
        var view = Instantiate(cardPrefab, container, false);
        view.Setup(data, deckList != null ? deckList.CardBackFrames : null, faceUp);
        if (spawnFrom != null)
        {
            view.transform.position = spawnFrom.position;
            view.transform.localScale = Vector3.one * (cardScale * 0.5f);
        }
        Adopt(view);
        if (spawnFrom == null) view.SnapToTarget();
        return view;
    }

    public CardView AddHidden()
    {
        return AddCard(null, false);
    }

    public void Add(CardView view)
    {
        view.transform.SetParent(container, true);
        Adopt(view);
    }

    void Adopt(CardView view)
    {
        view.Clicked -= HandleClicked;
        view.HoverChanged -= HandleHover;
        view.Clicked += HandleClicked;
        view.HoverChanged += HandleHover;
        view.Interactable = hoverEnabled || clickEnabled;
        cards.Add(view);
        Relayout();
    }

    public CardView Find(CardData data)
    {
        foreach (var c in cards)
            if (c != null && c.Data == data) return c;
        return null;
    }

    public CardView Take(CardView view)
    {
        if (!cards.Remove(view)) return view;
        view.Clicked -= HandleClicked;
        view.HoverChanged -= HandleHover;
        if (hovered == view) hovered = null;
        Relayout();
        return view;
    }

    public CardView TakeAt(int index)
    {
        return Take(cards[index]);
    }

    public List<CardData> Collect()
    {
        var result = new List<CardData>();
        foreach (var c in cards)
        {
            if (c == null) continue;
            if (c.Data != null) result.Add(c.Data);
            Destroy(c.gameObject);
        }
        cards.Clear();
        hovered = null;
        return result;
    }

    void HandleClicked(CardView view)
    {
        if (clickEnabled) CardClicked?.Invoke(view);
    }

    void HandleHover(CardView view, bool over)
    {
        if (!hoverEnabled) return;
        if (over) hovered = view;
        else if (hovered == view) hovered = null;
        Relayout();
    }

    public void Relayout()
    {
        int n = cards.Count;
        if (n == 0) return;

        float upright = CardLayout.HandWidth * cardScale;
        float sideways = CardLayout.HandHeight * cardScale;
        var widths = new float[n];
        for (int i = 0; i < n; i++) widths[i] = cards[i].Sideways ? sideways : upright;

        var centers = new float[n];
        for (int i = 1; i < n; i++)
            centers[i] = centers[i - 1] + (widths[i - 1] + widths[i]) * 0.5f + gap;

        float edges = (widths[0] + widths[n - 1]) * 0.5f;
        float maxWidth = container.rect.width;
        if (n > 1 && maxWidth > 0f && centers[n - 1] + edges > maxWidth && centers[n - 1] > 0f)
        {
            float factor = Mathf.Max(0f, maxWidth - edges) / centers[n - 1];
            for (int i = 0; i < n; i++) centers[i] *= factor;
        }
        float start = -centers[n - 1] * 0.5f;

        for (int i = 0; i < n; i++)
        {
            var c = cards[i];
            bool up = c == hovered;
            c.TargetPosition = new Vector2(start + centers[i], up ? hoverLift : 0f);
            c.TargetScale = cardScale * (up ? CardLayout.HoverScale : 1f);
            c.transform.SetSiblingIndex(i);
        }
        if (hovered != null) hovered.transform.SetAsLastSibling();
    }
}