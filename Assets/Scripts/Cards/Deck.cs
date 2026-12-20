using System.Collections.Generic;

public class Deck
{
    readonly List<CardData> cards;
    readonly System.Random rng;

    public int Count => cards.Count;

    public Deck(DeckList list, int seed)
    {
        cards = list.BuildDeck();
        rng = new System.Random(seed);
        Shuffle();
    }

    public void Shuffle()
    {
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }

    public CardData Draw()
    {
        if (cards.Count == 0) return null;
        var top = cards[cards.Count - 1];
        cards.RemoveAt(cards.Count - 1);
        return top;
    }

    public bool Take(CardData card)
    {
        return cards.Remove(card);
    }

    public void ReturnCards(IEnumerable<CardData> returned)
    {
        cards.AddRange(returned);
        Shuffle();
    }
}