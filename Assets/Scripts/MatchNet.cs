using System;
using System.IO;
using Unity.Collections;
using Unity.Netcode;

public static class Wire
{
    public const byte Batch = 1;
    public const byte Overlay = 2;
    public const byte HideOverlay = 3;
    public const byte Refused = 4;
    public const byte GameOver = 5;
    public const byte ClearBoard = 6;

    public const byte Hello = 10;
    public const byte Play = 11;
    public const byte Toggle = 12;
    public const byte ChooseOwn = 13;
    public const byte ChooseOpp = 14;
    public const byte ChooseTable = 15;
    public const byte LetHappen = 16;
    public const byte EndTurn = 17;
    public const byte Ready = 18;
    public const byte Submit = 19;
    public const byte NewGame = 20;

    public static byte[] Pack(byte type, Action<BinaryWriter> fill = null)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(type);
            if (fill != null) fill(writer);
            writer.Flush();
            return stream.ToArray();
        }
    }
}

public class MatchNet
{
    public const string Channel = "paraplegic.match";

    public event Action<ulong, byte[]> Received;

    public event Action Disconnected;

    bool registered;

    public static bool IsReady
    {
        get
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return false;
            return nm.IsServer || nm.IsConnectedClient;
        }
    }

    public static bool IsHost
    {
        get
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer;
        }
    }

    public bool Register()
    {
        if (registered) return true;
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) return false;
        nm.CustomMessagingManager.RegisterNamedMessageHandler(Channel, OnMessage);
        nm.OnClientDisconnectCallback += OnClientDisconnect;
        registered = true;
        return true;
    }

    public void Unregister()
    {
        if (!registered) return;
        registered = false;
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnClientDisconnectCallback -= OnClientDisconnect;
        if (nm.CustomMessagingManager != null) nm.CustomMessagingManager.UnregisterNamedMessageHandler(Channel);
    }

    void OnClientDisconnect(ulong clientId)
    {
        Disconnected?.Invoke();
    }

    void OnMessage(ulong senderClientId, FastBufferReader reader)
    {
        reader.ReadValueSafe(out byte[] data);
        Received?.Invoke(senderClientId, data);
    }

    public void SendToHost(byte[] data)
    {
        Send(NetworkManager.ServerClientId, data);
    }

    public void SendToOther(byte[] data)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        foreach (ulong id in nm.ConnectedClientsIds)
        {
            if (id != NetworkManager.ServerClientId) Send(id, data);
        }
    }

    void Send(ulong target, byte[] data)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null || data == null) return;

        using (var writer = new FastBufferWriter(data.Length + 16, Allocator.Temp))
        {
            writer.WriteValueSafe(data);
            nm.CustomMessagingManager.SendNamedMessage(Channel, target, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }
    }
}