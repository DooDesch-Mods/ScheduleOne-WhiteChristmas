using System.Reflection;
using Il2CppFishNet;
using Il2CppFishNet.Broadcast;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using MelonLoader;
using Newtonsoft.Json;

namespace WhiteChristmas.Net;

/// <summary>
/// Messages between the machines of a co-op session. A message is a topic and a JSON body. In single player the host
/// side and the client side are the same machine, and everything is delivered directly.
/// </summary>
internal static class Bus
{
    private const int LongestPacket = 60000;

    private static NetworkManager? _manager;
    private static bool _serializers, _greeted;
    private static readonly HashSet<int> Peers = new();
    private static readonly Dictionary<string, Action<int, string>> OnHost = new();
    private static readonly Dictionary<string, Action<string>> OnEveryone = new();

    private static Il2CppSystem.Action<NetworkConnection, WcToHost>? _hostReceiver;
    private static Il2CppSystem.Action<WcFromHost>? _clientReceiver;
    private static Il2CppSystem.Action<Writer, WcToHost>? _toHostWriter;
    private static Il2CppSystem.Func<Reader, WcToHost>? _toHostReader;
    private static Il2CppSystem.Action<Writer, WcFromHost>? _fromHostWriter;
    private static Il2CppSystem.Func<Reader, WcFromHost>? _fromHostReader;
    private static MethodInfo? _sendTo;
    // FishNet reads a packet and calls its handler in one synchronous step, so the text waits here for that call.
    private static string? _outgoing, _incoming;

    internal static bool IsHost => InstanceFinder.NetworkManager != null && InstanceFinder.NetworkManager.IsServer;
    internal static int LocalPeer => Player.Local?.Connection?.ClientId ?? -1;

    /// <summary>A player with this mod joined and can receive messages. Raised on the host.</summary>
    internal static event Action<int>? PeerJoined;

    /// <summary>Handles a request on the host: (peer that asked, body).</summary>
    internal static void HandleOnHost<T>(string topic, Action<int, T> handler) =>
        OnHost[topic] = (peer, body) => handler(peer, JsonConvert.DeserializeObject<T>(body)!);

    /// <summary>Handles something the host announced; runs on every machine, the host included.</summary>
    internal static void HandleEverywhere<T>(string topic, Action<T> handler) =>
        OnEveryone[topic] = body => handler(JsonConvert.DeserializeObject<T>(body)!);

    /// <summary>Asks the host. Returns false, with a log line, when there is no connection.</summary>
    internal static bool ToHost(string topic, object body)
    {
        string text = topic + "\n" + JsonConvert.SerializeObject(body);
        if (IsHost) { Arrived(LocalPeer, text); return true; }
        if (!Connected()) { Core.Log.Warning($"net: {topic} not sent, no connection to the host"); return false; }
        _outgoing = text;
        try { _manager!.ClientManager.Broadcast(new WcToHost(), Channel.Reliable); return true; }
        finally { _outgoing = null; }
    }

    /// <summary>Host only: tells every machine, this one included.</summary>
    internal static void ToEveryone(string topic, object body)
    {
        string text = topic + "\n" + JsonConvert.SerializeObject(body);
        if (!IsHost) { Core.Log.Warning($"net: {topic} not announced, this machine is not the host"); return; }
        Announced(text);
        foreach (int peer in Peers.ToList()) if (peer != LocalPeer) SendTo(peer, text);
    }

    /// <summary>Host only: tells one player.</summary>
    internal static void ToPeer(int peer, string topic, object body)
    {
        string text = topic + "\n" + JsonConvert.SerializeObject(body);
        if (peer == LocalPeer) { Announced(text); return; }
        if (Peers.Contains(peer)) SendTo(peer, text);
        else Core.Log.Warning($"net: {topic} not sent, player {peer} does not have the mod or has left");
    }

    private static void SendTo(int peer, string text)
    {
        if (!_manager!.ServerManager.Clients.TryGetValue(peer, out var connection) || connection == null || !connection.Authenticated)
        {
            Peers.Remove(peer);
            Core.Log.Msg($"net: player {peer} has left");
            return;
        }
        if (text.Length > LongestPacket) { Core.Log.Error("net: message too long, " + text.Length); return; }
        _outgoing = text;
        try
        {
            _sendTo ??= _manager.ServerManager.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).Single(m =>
            {
                var p = m.GetParameters();
                return m.Name == "Broadcast" && m.IsGenericMethodDefinition && p.Length == 4 && p[0].ParameterType == typeof(NetworkConnection)
                    && p[1].ParameterType.IsGenericParameter && p[2].ParameterType == typeof(bool) && p[3].ParameterType == typeof(Channel);
            }).MakeGenericMethod(typeof(WcFromHost));
            _sendTo.Invoke(_manager.ServerManager, new object[] { connection, new WcFromHost(), true, Channel.Reliable });
        }
        finally { _outgoing = null; }
    }

    // The server kicks a sender it has not authenticated yet, so a client waits for that.
    private static bool Connected()
    {
        if (_manager == null) return false;
        if (_manager.IsServer) return true;
        var c = _manager.ClientManager.Connection;
        return _manager.IsClient && c != null && c.Authenticated;
    }

    internal static void Begin()
    {
        _greeted = false;
        Peers.Clear();
        OnHost["hello"] = (peer, _) =>
        {
            if (!Peers.Add(peer)) return;
            Core.Log.Msg($"net: player {peer} has the mod");
            PeerJoined?.Invoke(peer);
        };
        Attach();
    }

    internal static void Tick()
    {
        if (_manager == null) Attach();
        if (_greeted || !Connected() || LocalPeer < 0) return;
        _greeted = true;
        ToHost("hello", 1);
    }

    private static void Attach()
    {
        var manager = InstanceFinder.NetworkManager;
        if (manager == null) return;
        Serializers();
        _hostReceiver ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<NetworkConnection, WcToHost>>(
            new Action<NetworkConnection, WcToHost>((connection, _) =>
            {
                string? text = Take();
                if (text == null || connection == null || !connection.Authenticated || !IsHost) { Core.Log.Warning("net: dropped a client message"); return; }
                Arrived(connection.ClientId, text);
            }));
        _clientReceiver ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<WcFromHost>>(
            new Action<WcFromHost>(_ => { string? text = Take(); if (text != null) Announced(text); else Core.Log.Warning("net: empty host message"); }));
        manager.ServerManager.RegisterBroadcast<WcToHost>(_hostReceiver, requireAuthentication: true);
        manager.ClientManager.RegisterBroadcast<WcFromHost>(_clientReceiver);
        _manager = manager;
        Core.Log.Msg("net: ready, " + (IsHost ? "host" : "client"));
    }

    internal static void End()
    {
        Peers.Clear();
        if (_manager == null) return;
        var manager = _manager;
        _manager = null;
        manager.ServerManager.UnregisterBroadcast<WcToHost>(_hostReceiver);
        manager.ClientManager.UnregisterBroadcast<WcFromHost>(_clientReceiver);
    }

    private static string? Take() { string? t = _incoming; _incoming = null; return t; }

    private static void Arrived(int peer, string text) => Deliver(text, (topic, body) =>
    {
        if (OnHost.TryGetValue(topic, out var h)) h(peer, body); else Core.Log.Warning("net: nobody handles " + topic + " on the host");
    });

    private static void Announced(string text) => Deliver(text, (topic, body) =>
    {
        if (OnEveryone.TryGetValue(topic, out var h)) h(body); else Core.Log.Warning("net: nobody handles " + topic);
    });

    // A handler that throws inside FishNet would lose the rest of the packet, and with it messages of the game.
    private static void Deliver(string text, Action<string, string> to)
    {
        int cut = text.IndexOf('\n');
        if (cut <= 0) { Core.Log.Warning("net: malformed message"); return; }
        string topic = text[..cut];
        try { to(topic, text[(cut + 1)..]); }
        catch (Exception e) { Core.Log.Error($"net: handling {topic} failed: {e}"); }
    }

    private static void Serializers()
    {
        if (_serializers) return;
        _toHostWriter = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Writer, WcToHost>>(new Action<Writer, WcToHost>((w, _) => w.WriteString(_outgoing ?? "")));
        _toHostReader = DelegateSupport.ConvertDelegate<Il2CppSystem.Func<Reader, WcToHost>>(new Func<Reader, WcToHost>(r => { _incoming = r.ReadString(); return new WcToHost(); }));
        _fromHostWriter = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Writer, WcFromHost>>(new Action<Writer, WcFromHost>((w, _) => w.WriteString(_outgoing ?? "")));
        _fromHostReader = DelegateSupport.ConvertDelegate<Il2CppSystem.Func<Reader, WcFromHost>>(new Func<Reader, WcFromHost>(r => { _incoming = r.ReadString(); return new WcFromHost(); }));
        GenericWriter<WcToHost>.Write = _toHostWriter;
        GenericReader<WcToHost>.Read = _toHostReader;
        GenericWriter<WcFromHost>.Write = _fromHostWriter;
        GenericReader<WcFromHost>.Read = _fromHostReader;
        _serializers = true;
    }
}

[RegisterTypeInIl2Cpp]
[Il2CppImplements(typeof(IBroadcast))]
public sealed class WcToHost : Il2CppSystem.Object
{
    public WcToHost(IntPtr pointer) : base(pointer) { }
    public WcToHost() : base(ClassInjector.DerivedConstructorPointer<WcToHost>()) => ClassInjector.DerivedConstructorBody(this);
}

[RegisterTypeInIl2Cpp]
[Il2CppImplements(typeof(IBroadcast))]
public sealed class WcFromHost : Il2CppSystem.Object
{
    public WcFromHost(IntPtr pointer) : base(pointer) { }
    public WcFromHost() : base(ClassInjector.DerivedConstructorPointer<WcFromHost>()) => ClassInjector.DerivedConstructorBody(this);
}
