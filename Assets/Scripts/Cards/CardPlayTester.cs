using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CardPlayTester : MonoBehaviour
{
    [SerializeField] DeckList deckList;
    [SerializeField] CardRow myHand;
    [SerializeField] CardRow opponentHand;
    [SerializeField] CardRow myTable;
    [SerializeField] CardRow opponentTable;
    [SerializeField] DeckPileView pile;
    [SerializeField] Button nextRoundButton;
    [Tooltip("The board panel. The tester switches it on so you can see it over the lobby.")]
    [SerializeField] GameObject boardPanel;

    Deck deck;
    readonly List<CardData> opponentSecrets = new List<CardData>();
    int myRestrictions;
    int opponentRestrictions;

    void Start()
    {
        if (deckList == null) { Debug.LogError("CardPlayTester: assign the StandardDeck."); return; }
        if (boardPanel != null) boardPanel.SetActive(true);

        deck = new Deck(deckList, Environment.TickCount);
        for (int i = 0; i < GameRules.StartingHandSize; i++)
        {
            DealMine();
            DealOpponent();
        }

        myHand.CardClicked += OnMyCardClicked;
        if (nextRoundButton != null) nextRoundButton.onClick.AddListener(NextRound);
        UpdatePile();
    }

    void DealMine()
    {
        var c = deck.Draw();
        if (c != null) myHand.AddCard(c, true);
    }

    void DealOpponent()
    {
        var c = deck.Draw();
        if (c == null) return;
        opponentSecrets.Add(c);
        opponentHand.AddHidden();
    }

    void OnMyCardClicked(CardView view)
    {
        var data = view.Data;
        if (data.IsRestriction && !GameRules.CanPlaceRestriction(myRestrictions, false))
        {
            Debug.Log("You can only place " + GameRules.MaxRestrictionsPerTurn + " restriction cards this turn.");
            return;
        }

        myHand.Take(view);
        myTable.Add(view);
        if (data.IsRestriction) myRestrictions++;

        OpponentPlays();
    }

    void OpponentPlays()
    {
        if (opponentHand.Count == 0) return;
        var secret = opponentSecrets[0];
        if (secret.IsRestriction && !GameRules.CanPlaceRestriction(opponentRestrictions, false)) return;

        opponentSecrets.RemoveAt(0);
        var view = opponentHand.TakeAt(0);
        view.SetData(secret);        
        view.SetFaceUp(true);
        opponentTable.Add(view);
        if (secret.IsRestriction) opponentRestrictions++;
    }

    void NextRound()
    {
        var back = new List<CardData>();
        back.AddRange(myTable.Collect());
        back.AddRange(opponentTable.Collect());
        deck.ReturnCards(back);
        myRestrictions = 0;
        opponentRestrictions = 0;

        int mine = GameRules.CardsToDraw(myHand.Count);
        int theirs = GameRules.CardsToDraw(opponentHand.Count);
        for (int i = 0; i < mine; i++) DealMine();
        for (int i = 0; i < theirs; i++) DealOpponent();
        UpdatePile();
    }

    void UpdatePile()
    {
        if (pile != null) pile.SetCount(deck.Count);
    }
}