using System;
using System.Collections.Generic;

public enum MatchPhase
{
    NotStarted,
    Reveal,
    CoinToss,
    Turn,
    ReadyCheck,
    Minigame,
    Results,
}

public enum PlayCheck
{
    Ok,
    WrongPhase,
    NotInHand,
    Blocked,
    RestrictionOnlyOnYourTurn,
    TooManyRestrictions,
    NoValidTarget,
    CurseLimit,
    NuhUhNeedsTarget,
    InvalidTarget,
    NotYourTurn,
    CannotTurn,
}

public enum PendingKind
{
    SwapOwn,
    SwapTheirs,
    ForceTarget,
    NullifyTarget,
    CurseCard,
    Discard,
}

public class PendingAction
{
    public PendingKind kind;
    public int seat;
    public CardData ownCard;
    public int discardCount;
}

public class TableCard
{
    public CardData card;
    public int owner;
    public int target;
    public bool nullified;
    public bool sideways;
    public bool locked;
}

public class StackEntry
{
    public int seat;
    public CardData card;
    public bool cancelled;
}

public class RoundOutcome
{
    public readonly int[] score = new int[2];
    public readonly bool[] failed = new bool[2];
    public readonly bool[] lostLife = new bool[2];
    public readonly bool[] gainedLife = new bool[2];
    public readonly int[] appliedRestrictions = new int[2];
    public bool tie;
    public bool bothLoseOnTie;
}

public class PlayerState
{
    public int lives;
    public readonly List<CardData> hand = new List<CardData>();
    public readonly List<TableCard> table = new List<TableCard>();
    public int restrictionsPlacedThisTurn;
    public int cursesThisTurn;
    public int cursePending;
    public bool endTurnConfirmed;
    public bool ready;
    public bool hasResult;
    public MinigameResult result;
}

public partial class GameMatch
{
    public const int SeatCount = 2;
    public const int DrawCardCount = 2;

    public readonly PlayerState[] players = { new PlayerState(), new PlayerState() };
    readonly List<StackEntry> stack = new List<StackEntry>();

    public Deck Deck { get; private set; }
    public MatchPhase Phase { get; private set; }
    public int Round { get; private set; }
    public int FirstSeat { get; private set; }
    public int TurnIndex { get; private set; }
    public RoundOutcome LastOutcome { get; private set; }

    public PendingAction Pending { get; private set; }

    public bool ResponseOpen { get; private set; }

    public int ResponseVersion { get; private set; }
    public IReadOnlyList<StackEntry> Stack => stack;

    public int ResponseSeat => stack.Count == 0 ? -1 : Other(stack[stack.Count - 1].seat);

    public event Action StateChanged;

    public event Action<int, CardData> CardDrawn;

    public event Action<int, CardData> HandCardRemoved;

    public event Action<int, CardData> CardPlayed;

    public event Action<int, int> TableCardChanged;

    public event Action TableReturned;

    public event Action ResponseWindowOpened;

    public event Action<int, CardData> StrategicCancelled;

    public int ActiveSeat => TurnIndex == 0 ? FirstSeat : 1 - FirstSeat;

    public bool IsOver => players[0].lives <= 0 || players[1].lives <= 0;

    public int Winner
    {
        get
        {
            if (players[0].lives > 0 && players[1].lives <= 0) return 0;
            if (players[1].lives > 0 && players[0].lives <= 0) return 1;
            return -1;
        }
    }

    public static int Other(int seat) { return 1 - seat; }

    public void StartMatch(DeckList list, int seed, IList<CardData> seat0Cards = null, IList<CardData> seat1Cards = null)
    {
        Deck = new Deck(list, seed);
        Round = 1;
        FirstSeat = 0;
        TurnIndex = 0;
        LastOutcome = null;
        Pending = null;
        ResponseOpen = false;
        stack.Clear();

        foreach (var p in players)
        {
            p.lives = GameRules.StartingLives;
            p.hand.Clear();
            p.table.Clear();
            p.cursePending = 0;
            ResetFlags(p);
        }

        for (int seat = 0; seat < SeatCount; seat++)
        {
            var wanted = seat == 0 ? seat0Cards : seat1Cards;
            if (wanted == null) continue;
            foreach (var card in wanted)
            {
                if (players[seat].hand.Count >= GameRules.StartingHandSize) break;
                if (card == null || !Deck.Take(card)) continue;
                players[seat].hand.Add(card);
                CardDrawn?.Invoke(seat, card);
            }
        }

        for (int i = 0; i < GameRules.StartingHandSize; i++)
            for (int seat = 0; seat < SeatCount; seat++)
                if (players[seat].hand.Count < GameRules.StartingHandSize) DrawCard(seat);

        Phase = MatchPhase.Reveal;
        StateChanged?.Invoke();
    }

    public void BeginReveal()
    {
        foreach (var p in players) p.ready = false;
        Phase = MatchPhase.Reveal;
        StateChanged?.Invoke();
    }

    public void BeginCoinToss(int firstSeat)
    {
        FirstSeat = firstSeat;
        Phase = MatchPhase.CoinToss;
        StateChanged?.Invoke();
    }

    public void BeginTurns()
    {
        TurnIndex = 0;
        Pending = null;
        ResponseOpen = false;
        stack.Clear();
        foreach (var p in players) ResetFlags(p);
        Phase = MatchPhase.Turn;
        StateChanged?.Invoke();
    }

    static void ResetFlags(PlayerState p)
    {
        p.restrictionsPlacedThisTurn = 0;
        p.cursesThisTurn = 0;
        p.endTurnConfirmed = false;
        p.ready = false;
        p.hasResult = false;
        p.result = default;
    }

    CardData DrawCard(int seat)
    {
        var card = Deck.Draw();
        if (card == null) return null;

        var p = players[seat];
        p.hand.Add(card);
        CardDrawn?.Invoke(seat, card);

        if (card.IsRestriction && p.cursePending > 0)
        {
            p.cursePending--;
            MoveToTable(seat, card, seat, true);
        }
        return card;
    }

    void MoveToTable(int seat, CardData card, int target, bool locked = false)
    {
        var p = players[seat];
        p.hand.Remove(card);
        bool onSelf = card.IsRestriction && target == seat;
        p.table.Add(new TableCard { card = card, owner = seat, target = target, sideways = onSelf, locked = onSelf && locked });
        players[0].endTurnConfirmed = false;
        players[1].endTurnConfirmed = false;
        CardPlayed?.Invoke(seat, card);
    }

    void RemoveFromHand(int seat, CardData card)
    {
        players[seat].hand.Remove(card);
        HandCardRemoved?.Invoke(seat, card);
    }

    public PlayCheck CheckPlay(int seat, CardData card)
    {
        if (Phase != MatchPhase.Turn) return PlayCheck.WrongPhase;
        if (card == null || !players[seat].hand.Contains(card)) return PlayCheck.NotInHand;
        if (Pending != null) return PlayCheck.Blocked;

        if (ResponseOpen)
        {
            if (card.Kind != CardKind.NuhUh || seat != ResponseSeat) return PlayCheck.Blocked;
            return PlayCheck.Ok;
        }
        if (card.Kind == CardKind.NuhUh) return PlayCheck.NuhUhNeedsTarget;

        var p = players[seat];
        if (card.IsRestriction)
        {
            if (seat != ActiveSeat) return PlayCheck.RestrictionOnlyOnYourTurn;
            if (!GameRules.CanPlaceRestriction(p.restrictionsPlacedThisTurn, false)) return PlayCheck.TooManyRestrictions;
            return PlayCheck.Ok;
        }

        switch (card.Kind)
        {
            case CardKind.Swap:

                if (p.hand.Count < 2 || players[Other(seat)].hand.Count < 1) return PlayCheck.NoValidTarget;
                break;
            case CardKind.Force:
                if (ValidTableTargets(seat, PendingKind.ForceTarget).Count == 0) return PlayCheck.NoValidTarget;
                break;
            case CardKind.Nullify:
                if (ValidTableTargets(seat, PendingKind.NullifyTarget).Count == 0) return PlayCheck.NoValidTarget;
                break;
            case CardKind.Curse:
                if (p.cursesThisTurn > 0) return PlayCheck.CurseLimit;
                if (!HandHasRestriction(seat)) return PlayCheck.NoValidTarget;
                break;
        }
        return PlayCheck.Ok;
    }

    public PlayCheck TryPlayCard(int seat, CardData card)
    {
        var check = CheckPlay(seat, card);
        if (check != PlayCheck.Ok) return check;

        var p = players[seat];
        if (card.IsRestriction)
        {
            p.restrictionsPlacedThisTurn++;
            MoveToTable(seat, card, Other(seat));
        }
        else
        {
            if (card.Kind == CardKind.Curse) p.cursesThisTurn++;
            MoveToTable(seat, card, seat);
            stack.Add(new StackEntry { seat = seat, card = card });
            ResponseOpen = true;
            ResponseVersion++;
            ResponseWindowOpened?.Invoke();
        }
        StateChanged?.Invoke();
        return PlayCheck.Ok;
    }

    bool HandHasRestriction(int seat)
    {
        foreach (var c in players[seat].hand)
            if (c != null && c.IsRestriction) return true;
        return false;
    }

    public List<int> ValidTableTargets(int seat, PendingKind kind)
    {
        var result = new List<int>();
        var table = players[Other(seat)].table;
        for (int i = 0; i < table.Count; i++)
        {
            var tc = table[i];
            if (!tc.card.IsRestriction || tc.nullified) continue;
            if (kind == PendingKind.ForceTarget && (tc.target != seat || tc.sideways)) continue;
            result.Add(i);
        }
        return result;
    }

    public void CloseResponseWindow()
    {
        if (!ResponseOpen) return;
        ResponseOpen = false;

        for (int i = stack.Count - 1; i >= 1; i--)
            if (!stack[i].cancelled) stack[i - 1].cancelled = true;

        var entries = new List<StackEntry>(stack);
        stack.Clear();

        foreach (var e in entries)
            if (e.cancelled) StrategicCancelled?.Invoke(e.seat, e.card);

        var bottom = entries[0];
        if (!bottom.cancelled) ExecuteStrategic(bottom.seat, bottom.card);

        StateChanged?.Invoke();
    }

    void ExecuteStrategic(int seat, CardData card)
    {
        var p = players[seat];
        switch (card.Kind)
        {
            case CardKind.Draw:
                for (int i = 0; i < DrawCardCount; i++) DrawCard(seat);
                int over = p.hand.Count - GameRules.MaxHandSize;
                if (over > 0) Pending = new PendingAction { kind = PendingKind.Discard, seat = seat, discardCount = over };
                break;

            case CardKind.Mulligan:
                var old = new List<CardData>(p.hand);
                foreach (var c in old) RemoveFromHand(seat, c);
                for (int i = 0; i < old.Count; i++) DrawCard(seat);
                Deck.ReturnCards(old);
                break;

            case CardKind.Swap:
                Pending = new PendingAction { kind = PendingKind.SwapOwn, seat = seat };
                break;
            case CardKind.Force:
                Pending = new PendingAction { kind = PendingKind.ForceTarget, seat = seat };
                break;
            case CardKind.Nullify:
                Pending = new PendingAction { kind = PendingKind.NullifyTarget, seat = seat };
                break;
            case CardKind.Curse:
                Pending = new PendingAction { kind = PendingKind.CurseCard, seat = seat };
                break;
        }
    }

    public PlayCheck ChooseOwnCard(int seat, CardData card)
    {
        if (Pending == null || Pending.seat != seat) return PlayCheck.WrongPhase;
        var p = players[seat];
        if (card == null || !p.hand.Contains(card)) return PlayCheck.NotInHand;

        switch (Pending.kind)
        {
            case PendingKind.SwapOwn:
                Pending = new PendingAction { kind = PendingKind.SwapTheirs, seat = seat, ownCard = card };
                break;

            case PendingKind.CurseCard:
                if (!card.IsRestriction) return PlayCheck.InvalidTarget;
                MoveToTable(seat, card, seat, true);
                players[Other(seat)].cursePending++;
                Pending = null;
                break;

            case PendingKind.Discard:
                RemoveFromHand(seat, card);
                Deck.ReturnCards(new List<CardData> { card });
                Pending.discardCount--;
                if (Pending.discardCount <= 0) Pending = null;
                break;

            default:
                return PlayCheck.InvalidTarget;
        }
        StateChanged?.Invoke();
        return PlayCheck.Ok;
    }

    public PlayCheck ChooseOpponentHandCard(int seat, int handIndex)
    {
        if (Pending == null || Pending.seat != seat) return PlayCheck.WrongPhase;
        if (Pending.kind != PendingKind.SwapTheirs) return PlayCheck.InvalidTarget;

        int opp = Other(seat);
        var theirHand = players[opp].hand;
        if (handIndex < 0 || handIndex >= theirHand.Count) return PlayCheck.InvalidTarget;

        var mine = Pending.ownCard;
        var theirs = theirHand[handIndex];
        if (!players[seat].hand.Contains(mine)) return PlayCheck.NotInHand;

        RemoveFromHand(seat, mine);
        theirHand.RemoveAt(handIndex);
        HandCardRemoved?.Invoke(opp, theirs);

        players[seat].hand.Add(theirs);
        theirHand.Add(mine);
        CardDrawn?.Invoke(seat, theirs);
        CardDrawn?.Invoke(opp, mine);

        Pending = null;
        StateChanged?.Invoke();
        return PlayCheck.Ok;
    }

    public PlayCheck ChooseTableCard(int seat, int ownerSeat, int tableIndex)
    {
        if (Pending == null || Pending.seat != seat) return PlayCheck.WrongPhase;
        if (Pending.kind != PendingKind.ForceTarget && Pending.kind != PendingKind.NullifyTarget) return PlayCheck.InvalidTarget;
        if (ownerSeat != Other(seat)) return PlayCheck.InvalidTarget;
        if (!ValidTableTargets(seat, Pending.kind).Contains(tableIndex)) return PlayCheck.InvalidTarget;

        var tc = players[ownerSeat].table[tableIndex];
        if (Pending.kind == PendingKind.ForceTarget)
        {
            tc.target = tc.owner;
            tc.sideways = true;
            tc.locked = true;
        }
        else
        {
            tc.nullified = true;
        }

        Pending = null;
        TableCardChanged?.Invoke(ownerSeat, tableIndex);
        StateChanged?.Invoke();
        return PlayCheck.Ok;
    }

    public PlayCheck TryToggleSideways(int seat, int tableIndex)
    {
        if (Phase != MatchPhase.Turn) return PlayCheck.WrongPhase;
        if (Pending != null || ResponseOpen) return PlayCheck.Blocked;
        if (seat != ActiveSeat) return PlayCheck.NotYourTurn;

        var table = players[seat].table;
        if (tableIndex < 0 || tableIndex >= table.Count) return PlayCheck.InvalidTarget;

        var tc = table[tableIndex];
        if (!tc.card.IsRestriction || tc.nullified || tc.locked) return PlayCheck.CannotTurn;

        tc.sideways = !tc.sideways;
        tc.target = tc.sideways ? tc.owner : Other(tc.owner);

        players[0].endTurnConfirmed = false;
        players[1].endTurnConfirmed = false;
        TableCardChanged?.Invoke(seat, tableIndex);
        StateChanged?.Invoke();
        return PlayCheck.Ok;
    }

    public bool SetEndTurnConfirmed(int seat, bool confirmed)
    {
        if (Phase != MatchPhase.Turn) return false;
        if (Pending != null || ResponseOpen) return false;
        players[seat].endTurnConfirmed = confirmed;

        if (players[0].endTurnConfirmed && players[1].endTurnConfirmed)
        {
            foreach (var p in players)
            {
                p.endTurnConfirmed = false;
                p.restrictionsPlacedThisTurn = 0;
                p.cursesThisTurn = 0;
            }
            if (TurnIndex == 0)
            {
                TurnIndex = 1;
            }
            else
            {
                foreach (var p in players) p.ready = false;
                Phase = MatchPhase.ReadyCheck;
            }
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool SetReady(int seat)
    {
        if (Phase == MatchPhase.Reveal)
        {
            players[seat].ready = true;
            StateChanged?.Invoke();
            return true;
        }
        if (Phase != MatchPhase.ReadyCheck) return false;
        players[seat].ready = true;

        if (players[0].ready && players[1].ready)
        {
            foreach (var p in players) { p.hasResult = false; p.result = default; }
            Phase = MatchPhase.Minigame;
        }
        StateChanged?.Invoke();
        return true;
    }

    public List<CardData> AppliedRestrictionCards(int seat)
    {
        var list = new List<CardData>();
        foreach (var p in players)
            foreach (var tc in p.table)
                if (tc.card.IsRestriction && !tc.nullified && tc.target == seat) list.Add(tc.card);
        return list;
    }

    public int PerfectScore { get; set; }

    public bool SubmitResult(int seat, MinigameResult result)
    {
        if (Phase != MatchPhase.Minigame || players[seat].hasResult) return false;
        players[seat].hasResult = true;
        players[seat].result = result;

        if (players[0].hasResult && players[1].hasResult) ResolveRound();
        else StateChanged?.Invoke();
        return true;
    }

    void ResolveRound()
    {
        var o = new RoundOutcome();
        bool anyFailed = false;
        for (int s = 0; s < SeatCount; s++)
        {
            o.score[s] = players[s].result.score;
            o.failed[s] = players[s].result.failed;
            if (o.failed[s])
            {
                o.lostLife[s] = true;
                anyFailed = true;
            }
        }

        if (!anyFailed)
        {
            if (o.score[0] == o.score[1])
            {
                if (PerfectScore > 0 && o.score[0] < PerfectScore)
                {
                    o.bothLoseOnTie = true;
                    o.lostLife[0] = true;
                    o.lostLife[1] = true;
                }
                else o.tie = true;
            }
            else o.lostLife[o.score[0] < o.score[1] ? 0 : 1] = true;
        }

        for (int s = 0; s < SeatCount; s++)
        {
            o.appliedRestrictions[s] = AppliedRestrictionCards(s).Count;
            o.gainedLife[s] = GameRules.EarnsLife(o.appliedRestrictions[s], o.failed[s]);
            players[s].lives += (o.gainedLife[s] ? 1 : 0) - (o.lostLife[s] ? 1 : 0);
        }

        LastOutcome = o;
        Phase = MatchPhase.Results;
        StateChanged?.Invoke();
    }

    public void NextRound()
    {
        var back = new List<CardData>();
        foreach (var p in players)
        {
            foreach (var tc in p.table) back.Add(tc.card);
            p.table.Clear();
            ResetFlags(p);
        }
        Pending = null;
        ResponseOpen = false;
        stack.Clear();

        Deck.ReturnCards(back);
        TableReturned?.Invoke();

        Round++;
        for (int seat = 0; seat < SeatCount; seat++)
        {
            int n = GameRules.CardsToDraw(players[seat].hand.Count);
            for (int i = 0; i < n; i++) DrawCard(seat);
        }

        Phase = MatchPhase.Reveal;
        StateChanged?.Invoke();
    }
}