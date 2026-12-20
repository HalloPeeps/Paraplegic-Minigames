using System.Collections.Generic;
using System.IO;

public enum MatchEventType : byte
{
    CardDrawn = 0,
    HandCardRemoved = 1,
    CardPlayed = 2,
    TableCardChanged = 3,
    TableReturned = 4,
    ResponseWindowOpened = 5,
    StrategicCancelled = 6,
}

public struct MatchEvent
{
    public MatchEventType type;
    public int seat;
    public int cardId;
    public int index;
}

public class MatchRecorder
{
    readonly GameMatch match;
    readonly int forSeat;
    readonly List<MatchEvent> events = new List<MatchEvent>();

    public MatchRecorder(GameMatch match, int forSeat)
    {
        this.match = match;
        this.forSeat = forSeat;
        match.CardDrawn += OnDrawn;
        match.HandCardRemoved += OnRemoved;
        match.CardPlayed += OnPlayed;
        match.TableCardChanged += OnTableChanged;
        match.TableReturned += OnReturned;
        match.ResponseWindowOpened += OnResponse;
        match.StrategicCancelled += OnCancelled;
    }

    public void Dispose()
    {
        match.CardDrawn -= OnDrawn;
        match.HandCardRemoved -= OnRemoved;
        match.CardPlayed -= OnPlayed;
        match.TableCardChanged -= OnTableChanged;
        match.TableReturned -= OnReturned;
        match.ResponseWindowOpened -= OnResponse;
        match.StrategicCancelled -= OnCancelled;
    }

    public List<MatchEvent> Take()
    {
        var copy = new List<MatchEvent>(events);
        events.Clear();
        return copy;
    }

    int Visible(int seat, CardData card)
    {
        return card != null && seat == forSeat ? card.Id : -1;
    }

    void OnDrawn(int seat, CardData card)
    {
        events.Add(new MatchEvent { type = MatchEventType.CardDrawn, seat = seat, cardId = Visible(seat, card) });
    }

    void OnRemoved(int seat, CardData card)
    {
        events.Add(new MatchEvent { type = MatchEventType.HandCardRemoved, seat = seat, cardId = Visible(seat, card) });
    }

    void OnPlayed(int seat, CardData card)
    {
        events.Add(new MatchEvent { type = MatchEventType.CardPlayed, seat = seat, cardId = card != null ? card.Id : -1 });
    }

    void OnTableChanged(int owner, int index)
    {
        events.Add(new MatchEvent { type = MatchEventType.TableCardChanged, seat = owner, index = index, cardId = -1 });
    }

    void OnReturned()
    {
        events.Add(new MatchEvent { type = MatchEventType.TableReturned, cardId = -1 });
    }

    void OnResponse()
    {
        events.Add(new MatchEvent { type = MatchEventType.ResponseWindowOpened, cardId = -1 });
    }

    void OnCancelled(int seat, CardData card)
    {
        events.Add(new MatchEvent { type = MatchEventType.StrategicCancelled, seat = seat, cardId = card != null ? card.Id : -1 });
    }
}

public partial class GameMatch
{
    public bool IsReplica { get; private set; }

    public int MinigameIndex { get; set; }

    int replicaDeckCount;

    public int DeckCount
    {
        get
        {
            if (IsReplica) return replicaDeckCount;
            return Deck != null ? Deck.Count : 0;
        }
    }

    public void MakeReplica()
    {
        IsReplica = true;
    }

    public void RaiseStateChanged()
    {
        StateChanged?.Invoke();
    }

    public void WriteBatchBody(BinaryWriter w, int forSeat, List<MatchEvent> events)
    {
        w.Write((byte)Phase);
        w.Write(Round);
        w.Write((byte)FirstSeat);
        w.Write((byte)TurnIndex);
        w.Write(DeckCount);
        w.Write(MinigameIndex);
        w.Write(ResponseOpen);
        w.Write(ResponseVersion);

        w.Write((byte)stack.Count);
        foreach (var e in stack)
        {
            w.Write((byte)e.seat);
            w.Write(e.card != null ? e.card.Id : -1);
            w.Write(e.cancelled);
        }

        w.Write(Pending != null);
        if (Pending != null)
        {
            w.Write((byte)Pending.kind);
            w.Write((byte)Pending.seat);
            w.Write(Pending.ownCard != null && Pending.seat == forSeat ? Pending.ownCard.Id : -1);
            w.Write(Pending.discardCount);
        }

        for (int seat = 0; seat < SeatCount; seat++)
        {
            var p = players[seat];
            w.Write(p.lives);

            w.Write((byte)p.hand.Count);
            foreach (var c in p.hand) w.Write(seat == forSeat && c != null ? c.Id : -1);

            w.Write((byte)p.table.Count);
            foreach (var tc in p.table)
            {
                w.Write(tc.card.Id);
                w.Write((byte)tc.owner);
                w.Write((byte)tc.target);
                w.Write(tc.nullified);
                w.Write(tc.sideways);
                w.Write(tc.locked);
            }

            w.Write(p.restrictionsPlacedThisTurn);
            w.Write(p.cursesThisTurn);
            w.Write(p.cursePending);
            w.Write(p.endTurnConfirmed);
            w.Write(p.ready);
            w.Write(p.hasResult);
            w.Write(p.result.score);
            w.Write(p.result.failed);
        }

        w.Write(LastOutcome != null);
        if (LastOutcome != null)
        {
            for (int s = 0; s < SeatCount; s++)
            {
                w.Write(LastOutcome.score[s]);
                w.Write(LastOutcome.failed[s]);
                w.Write(LastOutcome.lostLife[s]);
                w.Write(LastOutcome.gainedLife[s]);
                w.Write(LastOutcome.appliedRestrictions[s]);
            }
            w.Write(LastOutcome.tie);
            w.Write(LastOutcome.bothLoseOnTie);
        }

        w.Write(events.Count);
        foreach (var e in events)
        {
            w.Write((byte)e.type);
            w.Write((byte)e.seat);
            w.Write(e.cardId);
            w.Write(e.index);
        }
    }

    public void ReadBatchBody(BinaryReader r, DeckList list)
    {
        Phase = (MatchPhase)r.ReadByte();
        Round = r.ReadInt32();
        FirstSeat = r.ReadByte();
        TurnIndex = r.ReadByte();
        replicaDeckCount = r.ReadInt32();
        MinigameIndex = r.ReadInt32();
        ResponseOpen = r.ReadBoolean();
        ResponseVersion = r.ReadInt32();

        stack.Clear();
        int stackCount = r.ReadByte();
        for (int i = 0; i < stackCount; i++)
        {
            var entry = new StackEntry();
            entry.seat = r.ReadByte();
            entry.card = list.Find(r.ReadInt32());
            entry.cancelled = r.ReadBoolean();
            stack.Add(entry);
        }

        if (r.ReadBoolean())
        {
            var pending = new PendingAction();
            pending.kind = (PendingKind)r.ReadByte();
            pending.seat = r.ReadByte();
            int own = r.ReadInt32();
            pending.ownCard = own >= 0 ? list.Find(own) : null;
            pending.discardCount = r.ReadInt32();
            Pending = pending;
        }
        else
        {
            Pending = null;
        }

        for (int seat = 0; seat < SeatCount; seat++)
        {
            var p = players[seat];
            p.lives = r.ReadInt32();

            p.hand.Clear();
            int handCount = r.ReadByte();
            for (int i = 0; i < handCount; i++)
            {
                int id = r.ReadInt32();
                p.hand.Add(id >= 0 ? list.Find(id) : null);
            }

            p.table.Clear();
            int tableCount = r.ReadByte();
            for (int i = 0; i < tableCount; i++)
            {
                var tc = new TableCard();
                tc.card = list.Find(r.ReadInt32());
                tc.owner = r.ReadByte();
                tc.target = r.ReadByte();
                tc.nullified = r.ReadBoolean();
                tc.sideways = r.ReadBoolean();
                tc.locked = r.ReadBoolean();
                p.table.Add(tc);
            }

            p.restrictionsPlacedThisTurn = r.ReadInt32();
            p.cursesThisTurn = r.ReadInt32();
            p.cursePending = r.ReadInt32();
            p.endTurnConfirmed = r.ReadBoolean();
            p.ready = r.ReadBoolean();
            p.hasResult = r.ReadBoolean();
            int score = r.ReadInt32();
            bool failed = r.ReadBoolean();
            p.result = new MinigameResult(score, failed);
        }

        if (r.ReadBoolean())
        {
            var o = new RoundOutcome();
            for (int s = 0; s < SeatCount; s++)
            {
                o.score[s] = r.ReadInt32();
                o.failed[s] = r.ReadBoolean();
                o.lostLife[s] = r.ReadBoolean();
                o.gainedLife[s] = r.ReadBoolean();
                o.appliedRestrictions[s] = r.ReadInt32();
            }
            o.tie = r.ReadBoolean();
            o.bothLoseOnTie = r.ReadBoolean();
            LastOutcome = o;
        }
        else
        {
            LastOutcome = null;
        }

        int eventCount = r.ReadInt32();
        for (int i = 0; i < eventCount; i++)
        {
            var e = new MatchEvent();
            e.type = (MatchEventType)r.ReadByte();
            e.seat = r.ReadByte();
            e.cardId = r.ReadInt32();
            e.index = r.ReadInt32();
            Replay(e, list);
        }
    }

    void Replay(MatchEvent e, DeckList list)
    {
        CardData card = e.cardId >= 0 ? list.Find(e.cardId) : null;
        switch (e.type)
        {
            case MatchEventType.CardDrawn: CardDrawn?.Invoke(e.seat, card); break;
            case MatchEventType.HandCardRemoved: HandCardRemoved?.Invoke(e.seat, card); break;
            case MatchEventType.CardPlayed: CardPlayed?.Invoke(e.seat, card); break;
            case MatchEventType.TableCardChanged: TableCardChanged?.Invoke(e.seat, e.index); break;
            case MatchEventType.TableReturned: TableReturned?.Invoke(); break;
            case MatchEventType.ResponseWindowOpened: ResponseWindowOpened?.Invoke(); break;
            case MatchEventType.StrategicCancelled: StrategicCancelled?.Invoke(e.seat, card); break;
        }
    }
}