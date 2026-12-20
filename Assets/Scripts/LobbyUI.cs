using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class LobbyUI : MonoBehaviour
{
    [Header("Panels")]
    [Tooltip("Optional. The 'press Play' screen. Leave empty to skip it.")]
    [SerializeField] GameObject titlePanel;
    [SerializeField] GameObject menuPanel;
    [SerializeField] GameObject roomPanel;
    [Tooltip("Optional. Shown on top while Create or Join is connecting.")]
    [SerializeField] GameObject loadingPanel;
    [SerializeField] GameObject gamePanel;

    [Header("Title panel")]
    [SerializeField] Button playButton;

    [Header("Menu panel")]
    [SerializeField] TMP_InputField nameInput;
    [SerializeField] TMP_InputField codeInput;
    [SerializeField] Button createButton;
    [SerializeField] Button joinButton;
    [SerializeField] TMP_Text menuStatusText;

    [Header("Room panel")]
    [SerializeField] TMP_Text roomCodeText;
    [SerializeField] TMP_Text roomStatusText;
    [Tooltip("Exactly two entries: leader slot first, then the other player")]
    [SerializeField] TMP_Text[] slotNameTexts = new TMP_Text[2];
    [SerializeField] TMP_Text[] slotTagTexts = new TMP_Text[2];
    [SerializeField] Button startButton;
    [SerializeField] Button leaveButton;

    [Header("Fired when the leader starts the game")]
    [SerializeField] UnityEvent onGameStarted;

    LobbyManager lobby;
    bool pastTitle;
    bool boardTakesOver;

    void Start()
    {
        var flow = FindFirstObjectByType<TurnFlow>(FindObjectsInactive.Include);
        boardTakesOver = flow != null && flow.IsOnline;

        lobby = LobbyManager.Instance;
        if (lobby == null)
        {
            Debug.LogError("LobbyUI: there is no LobbyManager in the scene. Add the LobbyManager component to an empty GameObject.");
            return;
        }

        lobby.Changed += Refresh;
        lobby.Error += ShowError;
        lobby.GameStartedEvent += HandleGameStarted;
        lobby.Left += Refresh;

        pastTitle = titlePanel == null;
        if (playButton != null) playButton.onClick.AddListener(OnPlayClicked);
        createButton.onClick.AddListener(OnCreateClicked);
        joinButton.onClick.AddListener(OnJoinClicked);
        startButton.onClick.AddListener(OnStartClicked);
        leaveButton.onClick.AddListener(OnLeaveClicked);

        menuStatusText.text = "";
        roomStatusText.text = "";
        if (loadingPanel != null) loadingPanel.SetActive(false);
        if (pastTitle) _ = lobby.PrepareAsync();
        Refresh();
    }

    void OnDestroy()
    {
        if (lobby == null) return;
        lobby.Changed -= Refresh;
        lobby.Error -= ShowError;
        lobby.GameStartedEvent -= HandleGameStarted;
        lobby.Left -= Refresh;
    }

    public void ShowTitle()
    {
        pastTitle = titlePanel == null;
        if (menuStatusText != null) menuStatusText.text = "";
        if (lobby != null) Refresh();
    }

    void OnPlayClicked()
    {
        pastTitle = true;
        _ = lobby.PrepareAsync();
        Refresh();
    }

    async void OnCreateClicked()
    {
        SetMenuBusy(true, "Creating lobby...");
        await lobby.CreateAsync(CleanName());
        SetMenuBusy(false, lobby.InSession ? "" : null);
    }

    async void OnJoinClicked()
    {
        SetMenuBusy(true, "Joining...");
        await lobby.JoinAsync(codeInput.text, CleanName());
        SetMenuBusy(false, lobby.InSession ? "" : null);
    }

    async void OnStartClicked()
    {
        startButton.interactable = false;
        await lobby.StartGameAsync();
        Refresh();
    }

    async void OnLeaveClicked()
    {
        leaveButton.interactable = false;
        await lobby.LeaveAsync();
        leaveButton.interactable = true;
    }

    void SetMenuBusy(bool busy, string message)
    {
        if (loadingPanel != null) loadingPanel.SetActive(busy);
        createButton.interactable = !busy;
        joinButton.interactable = !busy;
        if (message != null) menuStatusText.text = message;
    }

    string CleanName()
    {
        string n = (nameInput.text ?? "").Trim();
        if (n.Length > 12) n = n.Substring(0, 12);
        if (n.Length == 0) n = "Player" + Random.Range(100, 1000);
        return n;
    }

    void ShowError(string message)
    {
        menuStatusText.text = message;
        roomStatusText.text = message;
    }

    void HandleGameStarted()
    {
        onGameStarted?.Invoke();
    }

    void Refresh()
    {
        bool inRoom = lobby.InSession;
        bool started = inRoom && lobby.GameStarted;

        if (titlePanel != null) titlePanel.SetActive(!pastTitle && !inRoom);
        menuPanel.SetActive(pastTitle && !inRoom);
        roomPanel.SetActive(inRoom && !started);
        if (gamePanel != null) gamePanel.SetActive(started && !boardTakesOver);

        if (!inRoom || started) return;

        roomCodeText.text = lobby.JoinCode;

        var players = lobby.GetPlayers();
        for (int i = 0; i < 2; i++)
        {
            if (i < players.Count)
            {
                var p = players[i];
                slotNameTexts[i].text = p.Name;
                slotTagTexts[i].text = p.IsLeader && p.IsYou ? "You (Leader)" : p.IsYou ? "You" : p.IsLeader ? "Leader" : "Ready";
            }
            else
            {
                slotNameTexts[i].text = "Waiting for player...";
                slotTagTexts[i].text = "";
            }
        }

        bool full = players.Count >= LobbyManager.MaxPlayers;
        startButton.gameObject.SetActive(lobby.IsHost);
        startButton.interactable = lobby.IsHost && full;
        roomStatusText.text = lobby.IsHost
            ? (full ? "Ready to start" : "Share the code with your opponent")
            : "Waiting for the leader to start...";
    }
}