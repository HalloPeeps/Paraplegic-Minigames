using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class TurnFlow : MonoBehaviour
{
    const int HumanSeat = 0;

    int viewSeat;

    public bool IsOnline => online;

    bool humanPlayerTwo => !online;
    int Me => viewSeat;
    int Opp => 1 - viewSeat;

    [Header("Board (the objects you built for the card tester)")]
    [SerializeField] DeckList deckList;
    [SerializeField] CardRow myHand;
    [SerializeField] CardRow opponentHand;
    [SerializeField] CardRow myTable;
    [SerializeField] CardRow opponentTable;
    [SerializeField] DeckPileView pile;
    [SerializeField] GameObject boardPanel;
    [Tooltip("The old 'Next round' button from the card tester. It gets hidden. Can be empty.")]
    [SerializeField] Button nextRoundButton;

    [Header("Game parts")]
    [SerializeField] MinigameManager minigames;
    [Tooltip("The EffectSystem object. Can be empty if there is one in the scene.")]
    [SerializeField] EffectSystem effects;

    [Header("Timing (seconds)")]
    [Min(0.5f)] [SerializeField] float coinFlipSeconds = 1.5f;
    [Min(0.5f)] [SerializeField] float coinResultSeconds = 1.5f;
    [Min(1f)] [SerializeField] float resultsSeconds = 6f;
    [Tooltip("Online: how long the winner screen stays before everyone is sent back to the front page.")]
    [Min(1f)] [SerializeField] float gameOverSeconds = 6f;
    [Tooltip("After a strategic card is played, how long the other player has to answer with Nuh Uh before it happens.")]
    [Min(1f)] [SerializeField] float responseSeconds = 5f;

    [Header("Start")]
    [Tooltip("Starts a match as soon as you press Play (for testing). Turn off once the lobby starts the game, and call StartMatch().")]
    [SerializeField] bool startOnPlay = true;

    [Header("Two players on this computer (when Online is off)")]
    [Tooltip("When the screen changes to the other player, show a black 'pass the mouse' screen first so nobody sees the other hand. Untick to switch instantly.")]
    [SerializeField] bool handoffScreens = true;

    [Header("Online")]
    [Tooltip("Tick to play over the internet. The lobby leader is the host: they run the rules and are Player 1. The other player's game copies the host's and sends their moves to it. The match starts when the leader starts the game in the lobby.")]
    [SerializeField] bool online = false;
    [Tooltip("The 'game started' placeholder panel of your lobby (GamePanel). It is hidden when the online match starts. Can be empty.")]
    [SerializeField] GameObject lobbyGamePanel;

    [Header("Testing")]
    [Tooltip("These go into the first player's starting hand first (up to 3, the rest of the hand is random), so you can try a card without waiting to draw it. Leave empty for a normal game.")]
    [SerializeField] CardData[] testCards;
    [Tooltip("Same, for Player 2's starting hand.")]
    [FormerlySerializedAs("player2TestCards")]
    [SerializeField] CardData[] player2TestCards;
    [Tooltip("Writes what happens with the cards to the Console, to help find problems.")]
    [SerializeField] bool logCards = true;

    GameMatch match;
    Coroutine matchRoutine;
    MinigameData currentMinigame;
    bool gameOver;
    bool newGameRequested;
    bool minigameHooked;
    float responseDeadline;
    float nextCountdownRefresh;
    string lastPendingKey = "";

    int requestedSeat = -1;
    MatchPhase followPhase = MatchPhase.NotStarted;
    int followTurnKey = -1;
    bool chainActive;
    int chainReturnSeat;
    int minigameSeat;
    bool minigameFinished;
    bool minigameRunning;
    bool coverClicked;

    MatchNet net;
    MatchRecorder recorder;
    bool onlineActive;
    bool isHost;
    bool helloReceived;
    bool gotFirstBatch;
    int clientMinigameRound = -1;

    bool returning;
    bool returnScheduled;

    bool IsHostOnline => onlineActive && isHost;
    bool IsClientOnline => onlineActive && !isHost;

    GameObject uiCanvas;
    GameObject overlay;
    GameObject cover;
    Button actionButton, switchButton, coverButton, overlayButton;
    TextMeshProUGUI actionLabel, phaseText, statusText, opponentStateText, opponentLivesText, myLivesText, overlayTitle, overlayBody;
    TextMeshProUGUI viewerText, coverTitle, coverBody, coverLabel, overlayButtonLabel;
    string flashMessage = "";
    float flashUntil;

    void Awake()
    {
        match = new GameMatch();
        BuildUi();
    }

    void HookMatch()
    {
        match.StateChanged += OnStateChanged;
        match.CardDrawn += OnCardDrawn;
        match.CardPlayed += OnCardPlayed;
        match.HandCardRemoved += OnHandCardRemoved;
        match.TableCardChanged += OnTableCardChanged;
        match.TableReturned += OnTableReturned;
        match.ResponseWindowOpened += OnResponseWindowOpened;
        match.StrategicCancelled += OnStrategicCancelled;
    }

    void UnhookMatch()
    {
        if (match == null) return;
        match.StateChanged -= OnStateChanged;
        match.StateChanged -= SendBatchToClient;
        match.CardDrawn -= OnCardDrawn;
        match.CardPlayed -= OnCardPlayed;
        match.HandCardRemoved -= OnHandCardRemoved;
        match.TableCardChanged -= OnTableCardChanged;
        match.TableReturned -= OnTableReturned;
        match.ResponseWindowOpened -= OnResponseWindowOpened;
        match.StrategicCancelled -= OnStrategicCancelled;
    }

    void Start()
    {
        HookMatch();
        if (LobbyManager.Instance != null) LobbyManager.Instance.Left += OnLobbyLeft;

        if (myHand != null) myHand.CardClicked += OnMyCardClicked;
        if (opponentHand != null) opponentHand.CardClicked += OnOpponentHandClicked;
        if (opponentTable != null) opponentTable.CardClicked += OnOpponentTableClicked;
        if (myTable != null) myTable.CardClicked += OnMyTableClicked;
        if (nextRoundButton != null) nextRoundButton.gameObject.SetActive(false);

        if (online) StartCoroutine(OnlineStartup());
        else if (startOnPlay) StartMatch();
    }

    void OnDestroy()
    {
        UnhookMatch();
        if (LobbyManager.Instance != null) LobbyManager.Instance.Left -= OnLobbyLeft;
        if (myHand != null) myHand.CardClicked -= OnMyCardClicked;
        if (opponentHand != null) opponentHand.CardClicked -= OnOpponentHandClicked;
        if (opponentTable != null) opponentTable.CardClicked -= OnOpponentTableClicked;
        if (myTable != null) myTable.CardClicked -= OnMyTableClicked;
        if (minigames != null) minigames.MinigameFinished -= OnMinigameFinished;
        if (recorder != null) recorder.Dispose();
        if (net != null)
        {
            net.Received -= OnNetMessage;
            net.Disconnected -= OnNetDisconnected;
            net.Unregister();
        }
    }

    public void StartMatch()
    {
        if (matchRoutine != null) return;
        if (deckList == null || myHand == null || opponentHand == null || myTable == null || opponentTable == null)
        {
            Debug.LogError("TurnFlow: the Board slots (Deck List and the four card rows) are not all filled in.");
            return;
        }
        if (minigames == null || minigames.Count == 0)
        {
            Debug.LogError("TurnFlow: assign the Minigames object, and put at least one minigame in its Library.");
            return;
        }

        if (!minigameHooked)
        {
            minigames.MinigameFinished += OnMinigameFinished;
            minigameHooked = true;
        }
        ShowBoardPanel();
        StopStrayMinigame();

        viewSeat = 0;
        requestedSeat = -1;
        followPhase = MatchPhase.NotStarted;
        followTurnKey = -1;
        chainActive = false;
        switchButton.gameObject.SetActive(false);
        viewerText.gameObject.SetActive(humanPlayerTwo);

        matchRoutine = StartCoroutine(MatchRoutine());
    }

    void ShowBoardPanel()
    {
        uiCanvas.SetActive(true);
        if (boardPanel == null) return;
        boardPanel.SetActive(true);
        boardPanel.transform.SetAsLastSibling();
        uiCanvas.SetActive(true);
    }

    IEnumerator MatchRoutine()
    {
        var rng = new System.Random();
        match.StartMatch(deckList, rng.Next(), testCards, player2TestCards);

        while (true)
        {
            currentMinigame = minigames.PickRandom(rng);
            match.MinigameIndex = minigames.IndexOf(currentMinigame);
            match.PerfectScore = currentMinigame != null && currentMinigame.PanelPrefab != null ? currentMinigame.PanelPrefab.PerfectScore : 0;
            match.BeginReveal();
            ShowOverlay(currentMinigame != null ? currentMinigame.DisplayName : "Minigame", RevealText(currentMinigame));
            yield return new WaitUntil(() => match.players[0].ready && match.players[1].ready);
            StopStrayMinigame();

            int first = rng.Next(2);
            match.BeginCoinToss(first);
            ShowOverlay("Coin toss", "Flipping...");
            yield return new WaitForSeconds(coinFlipSeconds);
            ShowOverlayFor(() => "Coin toss", () => NameOf(first) + (first == Me && !humanPlayerTwo ? " go first!" : " goes first!"));
            yield return new WaitForSeconds(coinResultSeconds);
            HideOverlay();

            match.BeginTurns();
            yield return new WaitUntil(() => match.Phase == MatchPhase.ReadyCheck);

            yield return new WaitUntil(() => match.Phase == MatchPhase.Minigame);
            if (humanPlayerTwo)
            {
                for (int seat = 0; seat < GameMatch.SeatCount; seat++)
                {
                    ShowMinigameCover(seat);
                    coverClicked = false;
                    yield return new WaitUntil(() => coverClicked);
                    HideCover();

                    StartMinigameFor(seat);
                    yield return new WaitUntil(() => minigameFinished);
                }
            }
            else
            {
                StartMinigameFor(HumanSeat);
            }

            yield return new WaitUntil(() => match.Phase == MatchPhase.Results);
            ShowOverlayFor(() => "Round results", () => ResultsText(match.LastOutcome));
            yield return new WaitForSeconds(resultsSeconds);
            HideOverlay();

            if (match.IsOver)
            {
                SetGameOver(true);
                int winner = match.Winner;
                ShowOverlayFor(() => Verdict(winner), () => online ? "Going back to the start..." : "Press New game to play again.");
                RefreshUi();

                if (online)
                {
                    yield return new WaitForSeconds(gameOverSeconds + 1.5f);
                    ReturnToFront();
                    yield break;
                }

                newGameRequested = false;
                yield return new WaitUntil(() => newGameRequested);

                SetGameOver(false);
                HideOverlay();
                SendToClient(Wire.Pack(Wire.ClearBoard));
                ClearBoardViews();
                viewSeat = 0;
                requestedSeat = -1;
                followPhase = MatchPhase.NotStarted;
                followTurnKey = -1;
                chainActive = false;
                match.StartMatch(deckList, rng.Next(), testCards, player2TestCards);
                continue;
            }

            match.NextRound();
        }
    }

    void Log(string message)
    {
        if (logCards) Debug.Log("[Cards] " + message);
    }

    void StartMinigameFor(int seat)
    {
        minigameSeat = seat;
        minigameFinished = false;

        if (currentMinigame == null || currentMinigame.PanelPrefab == null)
        {
            Debug.LogError("TurnFlow: this minigame has no panel prefab, so it is scored 0.");
            SubmitFor(seat, new MinigameResult(0, false));
            minigameFinished = true;
            return;
        }

        if (boardPanel != null) boardPanel.SetActive(false);
        uiCanvas.SetActive(false);

        var fx = effects != null ? effects : EffectSystem.Instance;
        if (fx != null) fx.Apply(match.AppliedRestrictionCards(seat));
        else Debug.LogWarning("TurnFlow: there is no EffectSystem in the scene, so restrictions have no effect.");

        minigameRunning = true;
        minigames.Run(currentMinigame);
    }

    void StopStrayMinigame()
    {
        if (minigames != null && !minigameRunning) minigames.Stop();
    }

    void OnMinigameFinished(MinigameResult result)
    {
        if (match.Phase != MatchPhase.Minigame) return;
        if (match.players[minigameSeat].hasResult) return;

        minigameRunning = false;

        var fx = effects != null ? effects : EffectSystem.Instance;
        if (fx != null) fx.ClearAll();

        if (boardPanel != null) boardPanel.SetActive(true);
        uiCanvas.SetActive(true);

        if (humanPlayerTwo && minigameSeat < GameMatch.SeatCount - 1) ShowMinigameCover(minigameSeat + 1);

        SubmitFor(minigameSeat, result);
        minigameFinished = true;
    }

    void ShowMinigameCover(int seat)
    {
        var sb = new StringBuilder();
        if (currentMinigame != null) sb.Append(currentMinigame.DisplayName).Append("\n\n");
        sb.Append("Restrictions on ").Append(NameOf(seat)).Append(": ").Append(Names(match.AppliedRestrictionCards(seat)));
        sb.Append("\n\nPass the mouse to ").Append(NameOf(seat)).Append(", then click Start.");
        ShowCover(NameOf(seat) + " plays the minigame", sb.ToString(), "Start", () => coverClicked = true);
    }

    IEnumerator OnlineStartup()
    {
        var lobby = LobbyManager.Instance;
        if (lobby == null)
        {
            Debug.LogError("TurnFlow: Online is ticked, but there is no LobbyManager in the scene.");
            yield break;
        }
        if (deckList == null || myHand == null || opponentHand == null || myTable == null || opponentTable == null)
        {
            Debug.LogError("TurnFlow: the Board slots (Deck List and the four card rows) are not all filled in.");
            yield break;
        }
        if (minigames == null || minigames.Count == 0)
        {
            Debug.LogError("TurnFlow: assign the Minigames object, and put at least one minigame in its Library.");
            yield break;
        }

        yield return new WaitUntil(() => lobby.GameStarted);

        if (lobbyGamePanel != null) lobbyGamePanel.SetActive(false);
        ShowBoardPanel();
        StopStrayMinigame();
        switchButton.gameObject.SetActive(false);
        viewerText.gameObject.SetActive(false);
        ShowOverlayLocal("Connecting...", "");

        float waited = 0f;
        while (!MatchNet.IsReady)
        {
            waited += Time.unscaledDeltaTime;
            if (waited > 30f)
            {
                Debug.LogError("TurnFlow: the network did not start. Check that there is a NetworkManager in the scene and that the lobby was created with a Relay network.");
                ShowOverlayLocal("Could not connect", "The game connection did not start.");
                yield break;
            }
            yield return null;
        }

        isHost = MatchNet.IsHost;
        net = new MatchNet();
        net.Received += OnNetMessage;
        net.Disconnected += OnNetDisconnected;
        if (!net.Register())
        {
            Debug.LogError("TurnFlow: could not register for network messages.");
            yield break;
        }
        onlineActive = true;

        if (!minigameHooked)
        {
            minigames.MinigameFinished += OnMinigameFinished;
            minigameHooked = true;
        }

        if (isHost)
        {
            ShowOverlayLocal("Waiting for the other player...", "");
            yield return new WaitUntil(() => helloReceived);
            HideOverlayLocal();

            recorder = new MatchRecorder(match, 1);
            match.StateChanged += SendBatchToClient;
            StartMatch();
        }
        else
        {
            match.MakeReplica();
            viewSeat = 1;
            while (!gotFirstBatch)
            {
                net.SendToHost(Wire.Pack(Wire.Hello));
                yield return new WaitForSeconds(1f);
            }
        }
    }

    void OnNetDisconnected()
    {
        if (returning || gameOver) return;
        ShowOverlayLocal("Disconnected", "The other player left the game.\nGoing back to the start...");
        ScheduleReturn(3f);
    }

    void OnLobbyLeft()
    {
        if (!onlineActive || returning || gameOver) return;
        ShowOverlayLocal("Disconnected", "The game was closed.\nGoing back to the start...");
        ScheduleReturn(2f);
    }

    void ScheduleReturn(float seconds)
    {
        if (returnScheduled || returning) return;
        returnScheduled = true;
        StartCoroutine(ReturnAfter(seconds));
    }

    IEnumerator ReturnAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        ReturnToFront();
    }

    async void ReturnToFront()
    {
        if (returning) return;
        returning = true;

        ResetToIdle();

        var lobby = LobbyManager.Instance;
        try
        {
            if (lobby != null && lobby.InSession) await lobby.LeaveAsync();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("TurnFlow: leaving the lobby failed: " + e.Message);
        }

        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();

        var ui = FindFirstObjectByType<LobbyUI>(FindObjectsInactive.Include);
        if (ui != null) ui.ShowTitle();

        returning = false;
        returnScheduled = false;
        if (online) StartCoroutine(OnlineStartup());
    }

    void ResetToIdle()
    {
        StopAllCoroutines();

        if (minigames != null) minigames.Stop();
        var fx = effects != null ? effects : EffectSystem.Instance;
        if (fx != null) { fx.ClearAll(); fx.HideLives(); }

        if (recorder != null) { recorder.Dispose(); recorder = null; }
        if (net != null)
        {
            net.Received -= OnNetMessage;
            net.Disconnected -= OnNetDisconnected;
            net.Unregister();
            net = null;
        }

        UnhookMatch();
        match = new GameMatch();
        HookMatch();

        ClearBoardViews();
        if (opponentHand != null) opponentHand.SetPickMode(false);
        if (opponentTable != null) opponentTable.SetPickMode(false);
        if (myTable != null) myTable.SetPickMode(false);
        HideCover();
        overlay.SetActive(false);
        if (boardPanel != null) boardPanel.SetActive(false);
        uiCanvas.SetActive(false);

        matchRoutine = null;
        onlineActive = false;
        isHost = false;
        helloReceived = false;
        gotFirstBatch = false;
        clientMinigameRound = -1;
        gameOver = false;
        newGameRequested = false;
        minigameRunning = false;
        minigameFinished = false;
        coverClicked = false;
        requestedSeat = -1;
        followPhase = MatchPhase.NotStarted;
        followTurnKey = -1;
        chainActive = false;
        viewSeat = 0;
        lastPendingKey = "";
        flashUntil = 0f;
        currentMinigame = null;
    }

    void SendToClient(byte[] data)
    {
        if (IsHostOnline) net.SendToOther(data);
    }

    void SendToHost(byte[] data)
    {
        if (IsClientOnline) net.SendToHost(data);
    }

    void SendBatchToClient()
    {
        if (!IsHostOnline || recorder == null) return;
        var events = recorder.Take();
        SendToClient(Wire.Pack(Wire.Batch, w => match.WriteBatchBody(w, 1, events)));
    }

    void OnNetMessage(ulong sender, byte[] data)
    {
        if (data == null || data.Length == 0 || !onlineActive) return;

        using (var stream = new MemoryStream(data))
        using (var reader = new BinaryReader(stream))
        {
            byte type = reader.ReadByte();
            if (isHost) HandleCommand(type, reader);
            else HandleHostMessage(type, reader);
        }
    }

    void HandleCommand(byte type, BinaryReader r)
    {
        const int seat = 1;
        PlayCheck check = PlayCheck.Ok;
        bool reply = false;

        switch (type)
        {
            case Wire.Hello:
                if (!helloReceived) helloReceived = true;
                else if (matchRoutine != null) SendToClient(Wire.Pack(Wire.Batch, w => match.WriteBatchBody(w, 1, new List<MatchEvent>())));
                return;

            case Wire.Play:
                check = match.TryPlayCard(seat, deckList.Find(r.ReadInt32()));
                reply = true;
                break;
            case Wire.Toggle:
                check = match.TryToggleSideways(seat, r.ReadInt32());
                reply = true;
                break;
            case Wire.ChooseOwn:
                check = match.ChooseOwnCard(seat, deckList.Find(r.ReadInt32()));
                reply = true;
                break;
            case Wire.ChooseOpp:
                check = match.ChooseOpponentHandCard(seat, r.ReadInt32());
                reply = true;
                break;
            case Wire.ChooseTable:
                int owner = r.ReadByte();
                int index = r.ReadInt32();
                check = match.ChooseTableCard(seat, owner, index);
                reply = true;
                break;

            case Wire.LetHappen:
                if (match.ResponseOpen && match.ResponseSeat == seat) match.CloseResponseWindow();
                return;
            case Wire.EndTurn:
                match.SetEndTurnConfirmed(seat, r.ReadBoolean());
                return;
            case Wire.Ready:
                match.SetReady(seat);
                return;
            case Wire.Submit:
                int score = r.ReadInt32();
                bool failed = r.ReadBoolean();
                match.SubmitResult(seat, new MinigameResult(score, failed));
                return;
            case Wire.NewGame:
                if (gameOver) newGameRequested = true;
                return;
        }

        if (reply && check != PlayCheck.Ok)
        {
            byte code = (byte)check;
            SendToClient(Wire.Pack(Wire.Refused, w => w.Write(code)));
        }
    }

    void HandleHostMessage(byte type, BinaryReader r)
    {
        switch (type)
        {
            case Wire.Batch:
                match.ReadBatchBody(r, deckList);
                if (!gotFirstBatch)
                {
                    gotFirstBatch = true;
                    HideOverlayLocal();
                }
                EnsureRowsMatch();
                match.RaiseStateChanged();
                CheckClientMinigame();
                break;

            case Wire.Overlay:
                string title = r.ReadString();
                string body = r.ReadString();
                ShowOverlayLocal(title, body);
                break;

            case Wire.HideOverlay:
                HideOverlayLocal();
                break;

            case Wire.Refused:
                Report((PlayCheck)r.ReadByte());
                break;

            case Wire.GameOver:
                gameOver = r.ReadBoolean();
                RefreshUi();
                if (gameOver) ScheduleReturn(gameOverSeconds);
                break;

            case Wire.ClearBoard:
                ClearBoardViews();
                clientMinigameRound = -1;
                break;
        }
    }

    void EnsureRowsMatch()
    {
        var me = match.players[Me];
        var opp = match.players[Opp];
        if (myHand.Count != me.hand.Count || opponentHand.Count != opp.hand.Count ||
            myTable.Count != me.table.Count || opponentTable.Count != opp.table.Count)
        {
            RebuildBoard();
        }
    }

    void CheckClientMinigame()
    {
        if (match.Phase != MatchPhase.Minigame)
        {
            clientMinigameRound = -1;
            StopStrayMinigame();
            return;
        }
        if (clientMinigameRound == match.Round || match.players[Me].hasResult) return;

        clientMinigameRound = match.Round;
        currentMinigame = minigames.Get(match.MinigameIndex);
        StartMinigameFor(Me);
    }

    PlayCheck CmdPlay(CardData card)
    {
        if (!IsClientOnline) return match.TryPlayCard(Me, card);

        var check = match.CheckPlay(Me, card);
        if (check == PlayCheck.Ok) SendToHost(Wire.Pack(Wire.Play, w => w.Write(card.Id)));
        return check;
    }

    PlayCheck CmdToggle(int index)
    {
        if (!IsClientOnline) return match.TryToggleSideways(Me, index);
        SendToHost(Wire.Pack(Wire.Toggle, w => w.Write(index)));
        return PlayCheck.Ok;
    }

    PlayCheck CmdChooseOwn(CardData card)
    {
        if (!IsClientOnline) return match.ChooseOwnCard(Me, card);
        SendToHost(Wire.Pack(Wire.ChooseOwn, w => w.Write(card.Id)));
        return PlayCheck.Ok;
    }

    PlayCheck CmdChooseOppHand(int index)
    {
        if (!IsClientOnline) return match.ChooseOpponentHandCard(Me, index);
        SendToHost(Wire.Pack(Wire.ChooseOpp, w => w.Write(index)));
        return PlayCheck.Ok;
    }

    PlayCheck CmdChooseTable(int ownerSeat, int index)
    {
        if (!IsClientOnline) return match.ChooseTableCard(Me, ownerSeat, index);
        SendToHost(Wire.Pack(Wire.ChooseTable, w => { w.Write((byte)ownerSeat); w.Write(index); }));
        return PlayCheck.Ok;
    }

    void CmdLetHappen()
    {
        if (!IsClientOnline) match.CloseResponseWindow();
        else SendToHost(Wire.Pack(Wire.LetHappen));
    }

    bool CmdEndTurn(bool confirm)
    {
        if (!IsClientOnline) return match.SetEndTurnConfirmed(Me, confirm);
        SendToHost(Wire.Pack(Wire.EndTurn, w => w.Write(confirm)));
        return true;
    }

    bool CmdReady()
    {
        if (!IsClientOnline) return match.SetReady(Me);
        SendToHost(Wire.Pack(Wire.Ready));
        return true;
    }

    void CmdNewGame()
    {
        if (!IsClientOnline) newGameRequested = true;
        else SendToHost(Wire.Pack(Wire.NewGame));
    }

    void SubmitFor(int seat, MinigameResult result)
    {
        if (!IsClientOnline) match.SubmitResult(seat, result);
        else SendToHost(Wire.Pack(Wire.Submit, w => { w.Write(result.score); w.Write(result.failed); }));
    }

    void OnMyCardClicked(CardView view)
    {
        if (view == null || view.Data == null) return;

        var pending = match.Pending;
        if (pending != null)
        {
            if (pending.seat != Me)
            {
                Flash("Wait for " + OppNameLower + " to finish choosing.");
                return;
            }
            switch (pending.kind)
            {
                case PendingKind.SwapOwn:
                case PendingKind.CurseCard:
                case PendingKind.Discard:
                    Report(CmdChooseOwn(view.Data));
                    break;
                default:
                    Flash(PendingText(pending));
                    break;
            }
            return;
        }

        Report(CmdPlay(view.Data));
    }

    void OnMyTableClicked(CardView view)
    {
        Report(CmdToggle(myTable.IndexOf(view)));
    }

    void OnOpponentHandClicked(CardView view)
    {
        var pending = match.Pending;
        if (pending == null || pending.seat != Me || pending.kind != PendingKind.SwapTheirs) return;
        Report(CmdChooseOppHand(opponentHand.IndexOf(view)));
    }

    void OnOpponentTableClicked(CardView view)
    {
        var pending = match.Pending;
        if (pending == null || pending.seat != Me) return;
        if (pending.kind != PendingKind.ForceTarget && pending.kind != PendingKind.NullifyTarget) return;
        Report(CmdChooseTable(Opp, opponentTable.IndexOf(view)));
    }

    void OnActionClicked()
    {
        if (gameOver) { CmdNewGame(); return; }

        if (match.Phase == MatchPhase.Turn && match.ResponseOpen && match.ResponseSeat == Me)
        {
            CmdLetHappen();
            return;
        }

        switch (match.Phase)
        {
            case MatchPhase.Turn:
                bool confirm = !match.players[Me].endTurnConfirmed;
                bool otherConfirmed = match.players[Opp].endTurnConfirmed;
                if (CmdEndTurn(confirm) && humanPlayerTwo && confirm && !otherConfirmed)
                    RequestView(Opp);
                break;
            case MatchPhase.ReadyCheck:
                bool otherReady = match.players[Opp].ready;
                if (CmdReady() && humanPlayerTwo && !otherReady)
                    RequestView(Opp);
                break;
        }
    }

    void OnRevealReadyClicked()
    {
        if (match.Phase != MatchPhase.Reveal) return;

        if (humanPlayerTwo)
        {
            match.SetReady(0);
            match.SetReady(1);
        }
        else
        {
            CmdReady();
        }
    }

    void OnSwitchClicked()
    {
        if (!humanPlayerTwo || match.Pending != null || match.ResponseOpen) return;
        requestedSeat = -1;
        SetViewNow(Opp);
    }

    void Report(PlayCheck check)
    {
        if (check != PlayCheck.Ok) Log("Refused: " + check);
        switch (check)
        {
            case PlayCheck.Ok: break;
            case PlayCheck.WrongPhase: Flash("You can't do that right now."); break;
            case PlayCheck.Blocked: Flash(match.ResponseOpen ? "A card is waiting for a response." : "Finish the current choice first."); break;
            case PlayCheck.RestrictionOnlyOnYourTurn: Flash("Restriction cards can only be played on your own turn."); break;
            case PlayCheck.TooManyRestrictions: Flash("Only " + GameRules.MaxRestrictionsPerTurn + " restriction cards per turn."); break;
            case PlayCheck.NoValidTarget: Flash("That card has nothing to act on right now."); break;
            case PlayCheck.CurseLimit: Flash("Only one Curse per turn."); break;
            case PlayCheck.NuhUhNeedsTarget: Flash("Nuh Uh can only be played in response to a strategic card."); break;
            case PlayCheck.InvalidTarget: Flash("You can't pick that."); break;
            case PlayCheck.NotYourTurn: Flash("You can only turn your cards during your own turn."); break;
            case PlayCheck.CannotTurn: Flash("That card can't be turned."); break;
        }
    }

    void OnCardDrawn(int seat, CardData card)
    {
        if (seat == Me) myHand.AddCard(card, true);
        else opponentHand.AddHidden();
        UpdatePile();
    }

    void OnCardPlayed(int seat, CardData card)
    {
        Log(NameOf(seat) + " placed " + card.DisplayName);
        var row = seat == Me ? myTable : opponentTable;
        CardView view;

        if (seat == Me)
        {
            view = myHand.Find(card);
            if (view == null) view = row.AddCard(card, true);
            else { myHand.Take(view); row.Add(view); }
        }
        else
        {
            if (opponentHand.Count == 0) view = row.AddCard(card, true);
            else
            {
                view = opponentHand.TakeAt(0);
                view.SetData(card);
                view.SetFaceUp(true);
                row.Add(view);
            }
        }

        var table = match.players[seat].table;
        if (table.Count > 0 && table[table.Count - 1].sideways)
        {
            view.Sideways = true;
            row.Relayout();
        }
    }

    void OnHandCardRemoved(int seat, CardData card)
    {
        if (seat == Me)
        {
            myHand.Remove(myHand.Find(card));
        }
        else if (opponentHand.Count > 0)
        {
            opponentHand.Remove(opponentHand.Cards[0]);
        }
    }

    void OnTableCardChanged(int owner, int index)
    {
        var row = owner == Me ? myTable : opponentTable;
        if (index < 0 || index >= row.Count) return;

        var view = row.Cards[index];
        var tableCard = match.players[owner].table[index];
        view.SetFaceUp(!tableCard.nullified);
        view.Sideways = tableCard.sideways;
        row.Relayout();
    }

    void OnTableReturned()
    {
        myTable.Collect();
        opponentTable.Collect();
        UpdatePile();
    }

    void OnResponseWindowOpened()
    {
        if (match.Stack.Count > 0) Log("Waiting for " + NameOf(match.ResponseSeat) + " to answer " + match.Stack[match.Stack.Count - 1].card.DisplayName);

        if (humanPlayerTwo)
        {
            if (!HoldsNuhUh(match.ResponseSeat)) StartCoroutine(CloseWindowSoon(match.ResponseVersion));
            return;
        }

        responseDeadline = Time.time + responseSeconds;
        if (!IsClientOnline) StartCoroutine(ResponseTimeout(match.ResponseVersion));
    }

    bool HoldsNuhUh(int seat)
    {
        foreach (var c in match.players[seat].hand)
            if (c.Kind == CardKind.NuhUh) return true;
        return false;
    }

    IEnumerator CloseWindowSoon(int version)
    {
        yield return new WaitForSeconds(0.3f);
        if (match.ResponseOpen && match.ResponseVersion == version) match.CloseResponseWindow();
    }

    IEnumerator ResponseTimeout(int version)
    {
        yield return new WaitForSeconds(responseSeconds);
        if (match.ResponseOpen && match.ResponseVersion == version) match.CloseResponseWindow();
    }

    void OnStrategicCancelled(int seat, CardData card)
    {
        Log(NameOf(seat) + "'s " + card.DisplayName + " was cancelled");
        Flash((seat == Me ? "Your " : (humanPlayerTwo ? OppName + "'s " : "The opponent's ")) + card.DisplayName + " was cancelled.");
    }

    void ClearBoardViews()
    {
        myHand.Collect();
        opponentHand.Collect();
        myTable.Collect();
        opponentTable.Collect();
    }

    string NameOf(int seat)
    {
        if (humanPlayerTwo) return "Player " + (seat + 1);
        return seat == Me ? "You" : "Opponent";
    }

    string OppName => humanPlayerTwo ? "Player " + (Opp + 1) : "Opponent";
    string OppNameLower => humanPlayerTwo ? "Player " + (Opp + 1) : "the opponent";

    void OnStateChanged()
    {
        AutoFollow();
        RefreshUi();
    }

    void AutoFollow()
    {
        if (!humanPlayerTwo || gameOver) return;
        int want = -1;

        if (match.Phase != followPhase)
        {
            followPhase = match.Phase;
            if (followPhase == MatchPhase.ReadyCheck) want = 0;
            if (followPhase != MatchPhase.Turn) chainActive = false;
        }

        if (match.Phase == MatchPhase.Turn)
        {
            int turnKey = match.Round * 2 + match.TurnIndex;
            if (turnKey != followTurnKey)
            {
                followTurnKey = turnKey;
                chainActive = false;
                want = match.ActiveSeat;
            }

            if (match.Pending != null)
            {
                if (match.Pending.seat != viewSeat) want = match.Pending.seat;
            }
            else if (match.ResponseOpen)
            {
                if (!chainActive)
                {
                    chainActive = true;
                    chainReturnSeat = GameMatch.Other(match.ResponseSeat);
                }
                if (match.ResponseSeat != viewSeat && HoldsNuhUh(match.ResponseSeat)) want = match.ResponseSeat;
            }
            else if (chainActive)
            {
                chainActive = false;
                want = chainReturnSeat;
            }
        }

        if (want >= 0) RequestView(want);
    }

    void RequestView(int seat)
    {
        if (!humanPlayerTwo) return;
        requestedSeat = seat;
    }

    void ApplyRequestedView()
    {
        int seat = requestedSeat;
        requestedSeat = -1;
        if (seat < 0 || seat == viewSeat) return;

        if (handoffScreens)
        {
            ShowCover(NameOf(seat) + "'s screen", "Pass the mouse to " + NameOf(seat) + ", then click Continue.", "Continue", () =>
            {
                HideCover();
                SetViewNow(seat);
            });
        }
        else
        {
            SetViewNow(seat);
        }
    }

    void SetViewNow(int seat)
    {
        viewSeat = seat;
        RebuildBoard();
        RefreshUi();
    }

    void RebuildBoard()
    {
        ClearBoardViews();

        foreach (var card in match.players[Me].hand) myHand.AddCard(card, true);
        for (int i = 0; i < match.players[Opp].hand.Count; i++) opponentHand.AddHidden();

        RebuildTable(myTable, Me);
        RebuildTable(opponentTable, Opp);
        UpdatePile();
    }

    void RebuildTable(CardRow row, int seat)
    {
        var table = match.players[seat].table;
        for (int i = 0; i < table.Count; i++)
        {
            var view = row.AddCard(table[i].card, !table[i].nullified);
            view.Sideways = table[i].sideways;
        }
        row.Relayout();
    }

    void ShowCover(string title, string body, string buttonLabel, System.Action onClick)
    {
        coverTitle.text = title;
        coverBody.text = NoOrphans(body);
        coverLabel.text = buttonLabel;
        coverButton.onClick.RemoveAllListeners();
        coverButton.onClick.AddListener(() => onClick());
        cover.SetActive(true);
    }

    void HideCover()
    {
        cover.SetActive(false);
    }

    void UpdatePile()
    {
        if (pile != null && (match.IsReplica || match.Deck != null)) pile.SetCount(match.DeckCount);
    }

    static string RevealText(MinigameData data)
    {
        if (data == null) return "";
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(data.Rules)) sb.Append("<b>Rules</b>\n").Append(data.Rules).Append("\n\n");
        if (!string.IsNullOrEmpty(data.HowToPlay)) sb.Append("<b>How to play</b>\n").Append(data.HowToPlay).Append("\n\n");
        if (!string.IsNullOrEmpty(data.HowToWin)) sb.Append("<b>How to win</b>\n").Append(data.HowToWin);
        return sb.ToString();
    }

    static string Names(List<CardData> cards)
    {
        if (cards.Count == 0) return "none";
        var parts = new List<string>();
        foreach (var c in cards) parts.Add(c.DisplayName);
        return string.Join(", ", parts);
    }

    string ResultsText(RoundOutcome o)
    {
        var sb = new StringBuilder();
        int a = humanPlayerTwo ? 0 : Me;
        int b = 1 - a;
        sb.Append(NameOf(a)).Append(": ").Append(o.failed[a] ? "FAILED" : o.score[a].ToString());
        sb.Append("     ").Append(NameOf(b)).Append(": ").Append(o.failed[b] ? "FAILED" : o.score[b].ToString()).Append("\n\n");

        if (o.tie) sb.Append("Tied. Nobody loses a life.\n");
        if (o.bothLoseOnTie) sb.Append("Tied below a perfect score. Both lose a life.\n");
        AppendLifeLine(sb, o, a);
        AppendLifeLine(sb, o, b);
        return sb.ToString();
    }

    void AppendLifeLine(StringBuilder sb, RoundOutcome o, int seat)
    {
        string who = NameOf(seat);
        bool you = who == "You";
        if (o.lostLife[seat])
            sb.Append(who).Append(o.failed[seat] ? " failed and " : (o.bothLoseOnTie ? " tied below perfect and " : " scored lower and ")).Append(you ? "lose" : "loses").Append(" a life.\n");
        if (o.gainedLife[seat])
            sb.Append(who).Append(you ? " survive " : " survives ").Append(o.appliedRestrictions[seat]).Append(" restrictions and ").Append(you ? "gain" : "gains").Append(" a life.\n");
    }

    string PendingText(PendingAction p)
    {
        if (p.seat != Me) return OppName + " is choosing...";
        switch (p.kind)
        {
            case PendingKind.SwapOwn: return "Swap: click a card in YOUR hand to give away.";
            case PendingKind.SwapTheirs: return "Swap: click a card in " + (humanPlayerTwo ? OppName + "'s" : "the OPPONENT'S") + " hand to take.";
            case PendingKind.ForceTarget: return "Force: click one of " + (humanPlayerTwo ? OppName + "'s" : "the opponent's") + " restriction cards that is hitting you.";
            case PendingKind.NullifyTarget: return "Nullify: click one of " + (humanPlayerTwo ? OppName + "'s" : "the opponent's") + " restriction cards.";
            case PendingKind.CurseCard: return "Curse: click a restriction card in your hand to play on yourself.";
            case PendingKind.Discard: return "Your hand is over the limit. Click " + p.discardCount + " card(s) in your hand to put back.";
        }
        return "";
    }

    static string NoOrphans(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd();
            if (line.IndexOf('<') >= 0) continue;

            int last = line.LastIndexOf(' ');
            if (last <= 0) continue;

            int start = line.LastIndexOf(' ', last - 1) + 1;
            lines[i] = line.Substring(0, start) + "<nobr>" + line.Substring(start) + "</nobr>";
        }
        return string.Join("\n", lines);
    }

    void Flash(string message)
    {
        flashMessage = message;
        flashUntil = Time.time + 3f;
        RefreshUi();
    }

    void Update()
    {
        if (requestedSeat >= 0) ApplyRequestedView();
        if (online && lobbyGamePanel != null && lobbyGamePanel.activeSelf && LobbyManager.Instance != null && LobbyManager.Instance.GameStarted) lobbyGamePanel.SetActive(false);

        if (flashUntil > 0f && Time.time >= flashUntil)
        {
            flashUntil = 0f;
            RefreshUi();
        }

        if (match != null && !humanPlayerTwo && match.ResponseOpen && Time.time >= nextCountdownRefresh)
        {
            nextCountdownRefresh = Time.time + 0.25f;
            RefreshUi();
        }
    }

    void RefreshUi()
    {
        if (match == null || phaseText == null) return;

        var me = match.players[Me];
        var opp = match.players[Opp];

        opponentLivesText.text = OppName + ": " + opp.lives + (opp.lives == 1 ? " life" : " lives");
        var fx = effects != null ? effects : EffectSystem.Instance;
        if (fx != null)
        {
            if (match.Phase == MatchPhase.NotStarted) fx.HideLives();
            else fx.SetLives(me.lives);
            myLivesText.gameObject.SetActive(false);
        }
        else
        {
            myLivesText.text = "You: " + me.lives + (me.lives == 1 ? " life" : " lives");
            myLivesText.gameObject.SetActive(true);
        }
        UpdatePile();

        var pending = match.Pending;
        string pendingKey = pending == null ? "" : pending.kind + " for " + (pending.seat == Me ? "you" : "the opponent");
        if (pendingKey != lastPendingKey)
        {
            lastPendingKey = pendingKey;
            if (pendingKey != "") Log("Waiting for a pick: " + pendingKey);
        }
        bool myPick = pending != null && pending.seat == Me;
        opponentHand.SetPickMode(myPick && pending.kind == PendingKind.SwapTheirs);
        opponentTable.SetPickMode(myPick && (pending.kind == PendingKind.ForceTarget || pending.kind == PendingKind.NullifyTarget));

        bool canTurn = !gameOver && match.Phase == MatchPhase.Turn && pending == null && !match.ResponseOpen && match.ActiveSeat == Me;
        myTable.SetPickMode(canTurn);

        string round = "Round " + match.Round;
        string phase = "", status = "", opState = "", button = null;

        if (gameOver)
        {
            phase = "Game over";
            button = online ? null : "New game";
        }
        else
        {
            switch (match.Phase)
            {
                case MatchPhase.Reveal:
                    phase = round + "\nNew minigame";
                    break;
                case MatchPhase.CoinToss:
                    phase = round + "\nCoin toss";
                    break;
                case MatchPhase.Turn:
                    bool mine = match.ActiveSeat == Me;
                    phase = round + (mine ? "\nYour turn" : "\n" + OppName + "'s turn");

                    if (pending != null)
                    {
                        status = PendingText(pending);
                    }
                    else if (match.ResponseOpen)
                    {
                        var top = match.Stack[match.Stack.Count - 1];
                        int secs = Mathf.CeilToInt(Mathf.Max(0f, responseDeadline - Time.time));
                        string countdown = humanPlayerTwo ? "" : " (" + secs + ")";
                        if (match.ResponseSeat == Me)
                        {
                            status = OppName + " played " + top.card.DisplayName + ". Click a Nuh Uh in your hand to cancel it, or let it happen." + countdown;
                            button = "Let it happen";
                        }
                        else
                        {
                            status = "You played " + top.card.DisplayName + ". Waiting to see if " + OppNameLower + " cancels it..." + countdown;
                        }
                    }
                    else
                    {
                        status = mine ? "Play cards, then press End turn.\nClick a restriction you placed to turn it onto yourself."
                                      : "You can play strategic cards. Press End turn when you are done.";
                        button = me.endTurnConfirmed ? "Waiting for " + (humanPlayerTwo ? OppName : "opponent") + "...\n(click to cancel)" : "End turn?";
                        opState = opp.endTurnConfirmed ? OppName + " is ready to end the turn." : OppName + " is still deciding.";
                    }
                    break;
                case MatchPhase.ReadyCheck:
                    phase = round + "\nGet ready";
                    status = (currentMinigame != null ? currentMinigame.DisplayName + " is next.\n" : "")
                           + "Restrictions on you: " + Names(match.AppliedRestrictionCards(Me)) + "\n"
                           + "Restrictions on " + (humanPlayerTwo ? OppName : "opponent") + ": " + Names(match.AppliedRestrictionCards(Opp));
                    button = me.ready ? "Waiting for " + (humanPlayerTwo ? OppName : "opponent") + "..." : "Ready!";
                    opState = opp.ready ? OppName + " is ready." : OppName + " is not ready yet.";
                    break;
                case MatchPhase.Minigame:

                    phase = round + "\nMinigame";
                    status = "Waiting for " + (humanPlayerTwo ? OppName : "opponent") + " to finish...";
                    break;
                case MatchPhase.Results:
                    phase = round + "\nResults";
                    break;
            }
        }

        if (Time.time < flashUntil && !string.IsNullOrEmpty(flashMessage)) status = flashMessage;

        phaseText.text = phase;

        bool revealing = !gameOver && match.Phase == MatchPhase.Reveal && overlay.activeSelf;
        overlayButton.gameObject.SetActive(revealing);
        if (revealing)
        {
            bool iAmReady = !humanPlayerTwo && match.players[Me].ready;
            overlayButton.interactable = !iAmReady;
            overlayButtonLabel.text = iAmReady ? "Waiting for the other player..." : "I'm ready";
        }

        if (humanPlayerTwo)
        {
            viewerText.text = NameOf(Me) + "'s screen";
            switchButton.gameObject.SetActive(!gameOver && (match.Phase == MatchPhase.Turn || match.Phase == MatchPhase.ReadyCheck)
                                              && pending == null && !match.ResponseOpen);
        }
        statusText.text = NoOrphans(status);
        opponentStateText.text = NoOrphans(opState);
        actionButton.gameObject.SetActive(button != null);
        if (button != null) actionLabel.text = button;
    }

    void ShowOverlay(string title, string body)
    {
        ShowOverlayLocal(title, body);
        SendToClient(Wire.Pack(Wire.Overlay, w => { w.Write(title); w.Write(body); }));
    }

    void ShowOverlayFor(System.Func<string> title, System.Func<string> body)
    {
        ShowOverlayLocal(title(), body());
        if (!IsHostOnline) return;

        int saved = viewSeat;
        viewSeat = 1;
        string otherTitle = title();
        string otherBody = body();
        viewSeat = saved;
        SendToClient(Wire.Pack(Wire.Overlay, w => { w.Write(otherTitle); w.Write(otherBody); }));
    }

    void HideOverlay()
    {
        HideOverlayLocal();
        SendToClient(Wire.Pack(Wire.HideOverlay));
    }

    void ShowOverlayLocal(string title, string body)
    {
        overlayTitle.text = title;
        overlayBody.text = NoOrphans(body);
        overlay.SetActive(true);
        RefreshUi();
    }

    void HideOverlayLocal()
    {
        overlay.SetActive(false);
        RefreshUi();
    }

    string Verdict(int winner)
    {
        if (winner < 0) return "Draw";
        if (humanPlayerTwo) return NameOf(winner) + " wins!";
        return winner == Me ? "You win!" : "You lose";
    }

    void SetGameOver(bool value)
    {
        gameOver = value;
        SendToClient(Wire.Pack(Wire.GameOver, w => w.Write(value)));
    }

    void BuildUi()
    {
        uiCanvas = new GameObject("TurnFlowCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        uiCanvas.transform.SetParent(transform, false);

        var canvas = uiCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;

        var scaler = uiCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        Transform root = uiCanvas.transform;

        overlay = new GameObject("Overlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        overlay.transform.SetParent(root, false);
        var dimRect = (RectTransform)overlay.transform;
        dimRect.anchorMin = Vector2.zero;
        dimRect.anchorMax = Vector2.one;
        dimRect.offsetMin = Vector2.zero;
        dimRect.offsetMax = Vector2.zero;
        overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);

        var panel = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(overlay.transform, false);
        var panelRect = (RectTransform)panel.transform;
        panelRect.anchorMin = panelRect.anchorMax = Center;
        panelRect.pivot = Center;
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(1200f, 740f);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.88f);

        overlayTitle = MakeText(panel.transform, "Title", Center, Center, new Vector2(0f, 285f), new Vector2(1100f, 120f), 72f, TextAlignmentOptions.Center);
        overlayTitle.fontStyle = FontStyles.Bold;
        overlayBody = MakeText(panel.transform, "Body", Center, Center, new Vector2(0f, -35f), new Vector2(1100f, 430f), 36f, TextAlignmentOptions.Top);
        overlayButton = MakeButton(panel.transform, "ReadyButton", new Vector2(0f, -305f), new Vector2(520f, 90f), out overlayButtonLabel);
        overlayButton.onClick.AddListener(OnRevealReadyClicked);
        overlayButton.gameObject.SetActive(false);
        overlay.SetActive(false);

        phaseText = MakeText(root, "Phase", Center, Center, new Vector2(-800f, 255f), new Vector2(330f, 100f), 40f, TextAlignmentOptions.Center);
        phaseText.fontStyle = FontStyles.Bold;
        statusText = MakeText(root, "Status", Center, Center, new Vector2(-800f, 130f), new Vector2(330f, 150f), 24f, TextAlignmentOptions.Top);
        actionButton = MakeButton(root, "ActionButton", new Vector2(-800f, -20f), new Vector2(300f, 100f), out actionLabel);
        actionButton.onClick.AddListener(OnActionClicked);
        opponentStateText = MakeText(root, "OpponentState", Center, Center, new Vector2(-800f, -115f), new Vector2(330f, 70f), 22f, TextAlignmentOptions.Top);

        opponentLivesText = MakeText(root, "OpponentLives", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -20f), new Vector2(520f, 80f), 48f, TextAlignmentOptions.TopRight);
        myLivesText = MakeText(root, "MyLives", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(520f, 80f), 48f, TextAlignmentOptions.TopLeft);

        viewerText = MakeText(root, "Viewer", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(800f, 80f), 52f, TextAlignmentOptions.Top);
        viewerText.fontStyle = FontStyles.Bold;
        viewerText.gameObject.SetActive(false);

        TextMeshProUGUI switchLabel;
        switchButton = MakeButton(root, "SwitchButton", new Vector2(-800f, -215f), new Vector2(300f, 80f), out switchLabel);
        switchLabel.text = "Switch screen";
        switchLabel.fontSize = 28f;
        switchButton.onClick.AddListener(OnSwitchClicked);
        switchButton.gameObject.SetActive(false);

        cover = new GameObject("Cover", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cover.transform.SetParent(root, false);
        var coverRect = (RectTransform)cover.transform;
        coverRect.anchorMin = Vector2.zero;
        coverRect.anchorMax = Vector2.one;
        coverRect.offsetMin = Vector2.zero;
        coverRect.offsetMax = Vector2.zero;
        cover.GetComponent<Image>().color = Color.black;

        coverTitle = MakeText(cover.transform, "Title", Center, Center, new Vector2(0f, 230f), new Vector2(1500f, 120f), 72f, TextAlignmentOptions.Center);
        coverTitle.fontStyle = FontStyles.Bold;
        coverBody = MakeText(cover.transform, "Body", Center, Center, new Vector2(0f, 20f), new Vector2(1400f, 320f), 36f, TextAlignmentOptions.Top);
        coverButton = MakeButton(cover.transform, "Button", new Vector2(0f, -270f), new Vector2(420f, 120f), out coverLabel);
        cover.SetActive(false);

        actionButton.gameObject.SetActive(false);
    }

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    static TextMeshProUGUI MakeText(Transform parent, string name, Vector2 anchor, Vector2 pivot,
                                    Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var text = go.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.alignment = align;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    static Button MakeButton(Transform parent, string name, Vector2 position, Vector2 size, out TextMeshProUGUI label)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = Center;
        rect.pivot = Center;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var image = go.GetComponent<Image>();
        image.color = new Color(0.12f, 0.12f, 0.12f, 0.95f);
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        label = MakeText(go.transform, "Label", Center, Center, Vector2.zero, size, 30f, TextAlignmentOptions.Center);
        var labelRect = (RectTransform)label.transform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(8f, 4f);
        labelRect.offsetMax = new Vector2(-8f, -4f);
        return button;
    }
}