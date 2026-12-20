using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Paraplegic/Deck List", fileName = "StandardDeck")]
public class DeckList : ScriptableObject
{
    [Tooltip("The back of every card: your 6 hand-drawn frames, each 500 x 700. Shown for your opponent's hand and for the deck pile.")]
    [SerializeField] Sprite[] cardBackFrames;
    [SerializeField] List<CardData> cards = new List<CardData>();

    public Sprite[] CardBackFrames => cardBackFrames;
    public IReadOnlyList<CardData> Cards => cards;

    public int TotalCards
    {
        get
        {
            int n = 0;
            foreach (var c in cards) if (c != null) n += c.CopiesInDeck;
            return n;
        }
    }

    public List<CardData> BuildDeck()
    {
        var deck = new List<CardData>();
        foreach (var c in cards)
        {
            if (c == null) continue;
            for (int i = 0; i < c.CopiesInDeck; i++) deck.Add(c);
        }
        return deck;
    }

    public CardData Find(int id)
    {
        foreach (var c in cards)
            if (c != null && c.Id == id) return c;
        return null;
    }

#if UNITY_EDITOR
    public void EditorSet(List<CardData> list)
    {
        cards = list;
    }
#endif
}