using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

public class LobbyManager : MonoBehaviour
{
    public static LobbyManager Instance { get; private set; }

    public const int MaxPlayers = 2;
    const string NameKey = "name";

    [Tooltip("ON while testing two browser tabs on one computer: gives each launch its own anonymous identity. Turn OFF later so a refreshed page keeps the same player.")]
    [SerializeField] bool randomProfilePerLaunch = true;

    public struct PlayerInfo
    {
        public string Id;
        public string Name;
        public bool IsLeader;
        public bool IsYou;
    }

    public ISession Session { get; private set; }
    public bool InSession => Session != null;
    public bool IsHost => Session != null && Session.IsHost;
    public string JoinCode => Session != null ? Session.Code : "";
    public bool GameStarted { get; private set; }
    public bool IsBusy { get; private set; }

    public event Action Changed;

    public event Action<string> Error;

    public event Action GameStartedEvent;

    public event Action Left;

    Task readyTask;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        Application.runInBackground = true;
    }

    async Task EnsureReady()
    {
        if (readyTask == null) readyTask = DoEnsureReady();
        try { await readyTask; }
        catch { readyTask = null; throw; }
    }

    async Task DoEnsureReady()
    {
        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
        {
            if (randomProfilePerLaunch)
                AuthenticationService.Instance.SwitchProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
    }

    public async Task PrepareAsync()
    {
        try { await EnsureReady(); }
        catch (Exception e) { Debug.LogWarning("Prepare failed (Create/Join will try again): " + e.Message); }
    }

    public async Task CreateAsync(string playerName)
    {
        if (IsBusy || InSession) return;
        IsBusy = true;
        try
        {
            await EnsureReady();
            PrepareTransport();
            var options = new SessionOptions { MaxPlayers = MaxPlayers }.WithRelayNetwork();
            var session = await MultiplayerService.Instance.CreateSessionAsync(options);
            await Attach(session, playerName);
        }
        catch (Exception e) { Fail(e); }
        finally { IsBusy = false; }
    }

    public async Task JoinAsync(string code, string playerName)
    {
        if (IsBusy || InSession) return;
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) { Error?.Invoke("Enter a lobby code"); return; }
        IsBusy = true;
        try
        {
            await EnsureReady();
            PrepareTransport();
            var session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            await Attach(session, playerName);
        }
        catch (Exception e) { Fail(e); }
        finally { IsBusy = false; }
    }

    void PrepareTransport()
    {
#if UNITY_WEBGL
        var nm = NetworkManager.Singleton;
        var transport = nm != null ? nm.NetworkConfig.NetworkTransport as UnityTransport : null;
        if (transport != null) transport.UseWebSockets = true;
        else Debug.LogWarning("LobbyManager: could not find the Unity Transport on the NetworkManager, so WebSockets were not switched on.");
#endif
    }

    public async Task LeaveAsync()
    {
        var s = Session;
        if (s == null) return;
        Detach();
        try { await s.LeaveAsync(); }
        catch (ObjectDisposedException) {  }
        catch (Exception e) { Debug.LogWarning("Leave failed: " + e.Message); }
        Left?.Invoke();
    }

    public async Task StartGameAsync()
    {
        if (!IsHost || GameStarted) return;
        if (GetPlayers().Count < MaxPlayers) { Error?.Invoke("Waiting for another player"); return; }
        try
        {
            var host = Session.AsHost();
            host.IsLocked = true;
            await host.SavePropertiesAsync();
            MarkStarted();
        }
        catch (Exception e) { Fail(e); }
    }

    async Task Attach(ISession session, string playerName)
    {
        Session = session;
        GameStarted = false;
        session.Changed += OnSessionChanged;
        session.RemovedFromSession += OnRemovedFromSession;

        session.CurrentPlayer.SetProperty(NameKey, new PlayerProperty(playerName));
        await session.SaveCurrentPlayerDataAsync();
        Changed?.Invoke();
    }

    void Detach()
    {
        if (Session == null) return;
        Session.Changed -= OnSessionChanged;
        Session.RemovedFromSession -= OnRemovedFromSession;
        Session = null;
        GameStarted = false;
    }

    void OnSessionChanged()
    {
        if (Session == null) return;
        if (!GameStarted && Session.IsLocked) MarkStarted();
        Changed?.Invoke();
    }

    void OnRemovedFromSession()
    {
        Detach();
        Error?.Invoke("The lobby was closed");
        Left?.Invoke();
    }

    void MarkStarted()
    {
        if (GameStarted) return;
        GameStarted = true;
        GameStartedEvent?.Invoke();
        Changed?.Invoke();
    }

    public List<PlayerInfo> GetPlayers()
    {
        var list = new List<PlayerInfo>();
        if (Session == null) return list;

        foreach (var p in Session.Players)
        {
            string name = "Player";
            if (p.Properties != null && p.Properties.TryGetValue(NameKey, out var prop) && !string.IsNullOrEmpty(prop.Value))
                name = prop.Value;

            list.Add(new PlayerInfo
            {
                Id = p.Id,
                Name = name,
                IsLeader = p.Id == Session.Host,
                IsYou = p.Id == Session.CurrentPlayer.Id,
            });
        }
        list.Sort((a, b) => b.IsLeader.CompareTo(a.IsLeader));
        return list;
    }

    void Fail(Exception e)
    {
        Debug.LogWarning(e);
        string text = e.Message;
        if (e is SessionException se)
        {
            string code = se.Error.ToString();
            if (code.Contains("NotFound")) text = "No lobby with that code";
            else if (code.Contains("Full")) text = "That lobby is full";
            else if (code.Contains("Locked")) text = "That game has already started";
            else text = "Could not connect (" + code + ")";
        }
        Error?.Invoke(text);
    }

    async void OnApplicationQuit()
    {
        if (Session != null) await LeaveAsync();
    }
}