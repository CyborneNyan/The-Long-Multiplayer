using System;
using System.Linq;
using System.Runtime.Loader;
using Il2Cpp;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using TLDMultiplayer.Sync;
using UnityEngine;
using static UnityEngine.Object;

// Beide Seiten laden die gleichen Produktionsklassen mit getrennten statischen Feldern.
public static class Side
{
    private static ulong Other => PeerConnections.IsHost ? 2UL : 1UL;
    private static bool _lost;
    public static void Start(bool host)
    {
        PeerConnections.Init();
        PeerConnections.IsHost = host;
        PeerConnections.ConnectionLost += id => _lost = true;
        ItemSync.Init();
        ContainerSync.Init();
        PeerConnections.Add(Other);
        var hello = new MessageWriter(host ? MessageId.Hello : MessageId.Welcome)
            .WriteInt(ModInfo.ProtocolVersion).WriteString(ModInfo.Version);
        Receive(hello.ToArray());
        SteamP2P.Sent.Clear();
    }

    public static void Receive(byte[] data) => SteamP2P.MessageReceived(Other, data);
    public static void Scene(string name)
    {
        PlayerSync.LocalScene = name;
        World.Clear();
    }

    public static void FailSpawn(bool fail) => GameManager.Manager.FailSpawn = fail;
    public static void Inspect(bool active) => GameManager.Manager.m_InspectModeActive = active;
    public static byte[][] Tick(float now, bool fail)
    {
        Time.unscaledTime = now;
        SteamP2P.Fail = fail;
        ItemSync.Update(now);
        SteamP2P.Fail = false;
        byte[][] sent = SteamP2P.Sent.ToArray();
        SteamP2P.Sent.Clear();
        return sent;
    }

    public static void Spawn(int x, int units, int hp, bool drop)
    {
        var item = new GearItem { CurrentHP = hp };
        item.transform.position.x = x;
        item.transform.rotation.w = 1;
        item.m_StackableItem.m_Units = units;
        World.Add(item);
        if (drop) ItemSync.OnLocalDropped(item);
    }

    public static string State() => string.Join(",", World.Where(WorldItemSync.IsWorld)
        .OrderBy(x => x.transform.position.x)
        .Select(x => $"{x.transform.position.x}/{x.m_StackableItem.m_Units}/{x.CurrentHP}")) + "|" + Inventory.Count;
    public static void Pickup(int x, bool direct)
    {
        var gear = World.First(g => WorldItemSync.IsWorld(g) && g.transform.position.x == x);
        if (direct) new Inventory().AddGear(gear, true);
        else GameManager.Manager.ProcessPickupItemInteraction(gear, false, false, false);
    }

    public static void ContainerTest()
    {
        var box = ContainerManager.m_Containers[0];
        box.m_Items.Add(1);
        Receive(new MessageWriter(MessageId.ContainerSearched).WriteString("Lake").WriteString("box").WriteULong(Other).ToArray());
        ContainerSync.Update(20);
        ContainerSync.BeforeOpen(box, "first");
        if (!box.IsEmpty()) throw new Exception("Erste Leerung fehlt");
        box.m_Items.Add(2);
        Time.unscaledTime += 5;
        ContainerSync.BeforeOpen(box, "second");
        if (box.m_Items.Single() != 2) throw new Exception("Einlagerung gelöscht");
        var records = new SessionRecords("test", r => ApplyResult.Done);
        records.Remember("old", "Lake", new byte[] { 99 }, true);
        PeerConnections.RemoveAll(false);
        NetworkSession.Ended();
        Start(true);
        PeerConnections.RemoveAll(false);
        PeerConnections.Add(Other);
        Receive(new MessageWriter(MessageId.Hello).WriteInt(ModInfo.ProtocolVersion).WriteString(ModInfo.Version).ToArray());
        if (SteamP2P.Sent.Any(p => p[0] != (byte)MessageId.Welcome)) throw new Exception("Alte Lobbydaten");
    }

    public static void BackgroundTest()
    {
        Time.unscaledTime = 20;
        Receive(new MessageWriter(MessageId.Background).WriteBool(true).ToArray());
        PeerConnections.Update(90);
        if (_lost) throw new Exception("Hintergrund-Zeitlimit");
        Time.unscaledTime = 90;
        Receive(new MessageWriter(MessageId.Background).WriteBool(false).ToArray());
        PeerConnections.Update(101);
        if (!_lost) throw new Exception("Normales Zeitlimit");
    }
}

internal class Program
{
    private class Peer
    {
        private readonly Type _side = new AssemblyLoadContext(null).LoadFromAssemblyPath(typeof(Side).Assembly.Location).GetType("Side");
        public object Call(string method, params object[] args) => _side.GetMethod(method).Invoke(null, args);
        public byte[][] Tick(float now, bool fail = false) => (byte[][])Call("Tick", now, fail);
        public void Send(Peer other, float now)
        {
            foreach (var b in Tick(now)) other.Call("Receive", b);
        }
        public void Check(string state)
        {
            if ((string)Call("State") != state) throw new Exception($"Erwartet {state}, erhalten {Call("State")}");
        }
    }

    private static void Main()
    {
        Peer h = new(), c = new();
        h.Call("Start", true);
        c.Call("Start", false);
        h.Call("Spawn", 0, 5, 0, false);
        h.Call("Spawn", 1, 2, 20, false);
        c.Call("Spawn", 0, 1, 80, false);
        c.Call("Spawn", 4, 1, 90, false);
        c.Send(h, 10);
        h.Send(c, 10);
        h.Send(c, 14);
        h.Tick(15, true);
        var parts = h.Tick(18);
        if (parts.Length != 2) throw new Exception("Byte-Limit oder Wiederholung");
        c.Call("Receive", parts[1]);
        c.Send(h, 18);
        c.Check("0/1/80,4/1/90|0");
        c.Call("Receive", parts[0]);
        c.Tick(19); // Empfangsbestätigung verloren
        c.Check("0/5/0,1/2/20|0");
        h.Send(c, 21);
        c.Send(h, 21);
        h.Tick(21);
        if (h.Tick(25).Length != 0) throw new Exception("Wiederholung trotz Bestätigung");
        Console.WriteLine("OK  Teilung, Sendefehler, vertauschte Teile, ACK-Verlust, Menge und HP 0");

        c.Call("Pickup", 0, false);
        c.Send(h, 26);
        h.Send(c, 26);
        h.Call("Pickup", 0, false);
        h.Check("0/5/0,1/2/20|0");
        c.Send(h, 26);
        h.Send(c, 26);
        c.Send(h, 26);
        h.Check("1/2/20|0");
        c.Check("1/2/20|1");
        c.Call("Pickup", 1, true);
        h.Call("Pickup", 1, true);
        h.Call("Spawn", 3, 2, 20, true);
        c.Send(h, 27);
        h.Send(c, 27);
        c.Send(h, 27);
        h.Check("3/2/20|1");
        c.Check("3/2/20|1");
        Console.WriteLine("OK  Beide Rennfälle, Aufheben und direktes Ablegen, keine Spiel-GUID");

        c.Call("Spawn", 5, 1, 55, true);
        c.Send(h, 28);
        h.Send(c, 28);
        c.Send(h, 28);
        h.Check("3/2/20,5/1/55|1");
        c.Check("3/2/20,5/1/55|1");
        c.Call("Inspect", true);
        c.Call("Pickup", 5, false);
        c.Send(h, 29);
        h.Send(c, 29);
        c.Send(h, 29);
        c.Call("Inspect", false);
        c.Send(h, 32);
        c.Send(h, 33);
        h.Send(c, 33);
        h.Call("Pickup", 5, false);
        h.Send(c, 34);
        c.Send(h, 34);
        c.Check("3/2/20|1");
        h.Check("3/2/20|2");
        h.Call("Scene", "Hut");
        h.Send(c, 35);
        c.Call("Pickup", 3, true);
        c.Send(h, 36);
        h.Send(c, 36);
        c.Send(h, 36);
        h.Send(c, 36);
        c.Check("|2");
        h.Call("Scene", "Lake");
        h.Call("Spawn", 3, 2, 20, false);
        h.Send(c, 37);
        h.Check("|2");
        h.Send(c, 41);
        h.Call("Spawn", 7, 3, 70, true);
        h.Send(c, 42);
        c.Send(h, 42);
        c.Check("7/3/70|2");
        Console.WriteLine("OK  Abbruch, getrennte Szenen und ältere leere Liste vor einer Ablage");
        h.Call("BackgroundTest");
        h.Call("ContainerTest");
        Console.WriteLine("OK  Client-Ablage, Hintergrund, Container und Lobbywechsel");
        h = new Peer();
        c = new Peer();
        h.Call("Start", true);
        c.Call("Start", false);
        h.Call("Spawn", 0, 5, 0, false);
        c.Send(h, 10);
        h.Send(c, 10);
        h.Send(c, 14);
        h.Call("Pickup", 0, false);
        h.Send(c, 15);
        c.Send(h, 15);
        c.Check("|0");
        c.Call("FailSpawn", true);
        h.Call("Spawn", 6, 1, 25, true);
        h.Send(c, 16);
        c.Send(h, 16);
        c.Check("|0");
        c.Call("FailSpawn", false);
        c.Send(h, 19);
        c.Check("6/1/25|0");
        Console.WriteLine("OK  Ältere Weltliste vor Aufheben und fehlgeschlagene Erzeugung");
    }
}
