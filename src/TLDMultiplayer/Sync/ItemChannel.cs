using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;

namespace TLDMultiplayer.Sync
{
    // Pro Verbindung eine Reihenfolge für Weltlisten UND einzelne Aktionen.
    // Eine fehlende Bestätigung darf weder eine Aktion verdoppeln noch die nächste vorziehen.
    internal static class ItemChannel
    {
        private const int Window = 8;

        private sealed class Packet
        {
            public long Number;
            public byte[] Bytes;
            public float RetryAt = float.NegativeInfinity;
        }

        private sealed class Link
        {
            public readonly Queue<Packet> Outgoing = new();
            public readonly Dictionary<long, MessageReader> Incoming = new();
            public long Sent;
            public long Received;
        }

        private static readonly Dictionary<ulong, Link> Links = new();

        public static void Init()
        {
            PeerConnections.Connected += id => Links[id] = new Link();
            PeerConnections.Removed += id => Links.Remove(id);
            NetworkSession.Ended += Links.Clear;
            MessageRouter.Register(MessageId.ItemAck, OnAck);
            foreach (var id in new[] { MessageId.WorldItems, MessageId.ItemScene, MessageId.ItemPickedUp,
                MessageId.ItemDropped, MessageId.ItemRequest, MessageId.ItemDecision, MessageId.ItemFinish })
                MessageRouter.Register(id, Receive);
        }

        public static MessageWriter Header(MessageId type, long number, string scene, long visit) =>
            new MessageWriter(type).WriteULong(NetworkSession.LobbyId).WriteLong(number).WriteString(scene).WriteLong(visit);

        public static void Send(ulong peer, MessageId type, string scene, long visit, Action<MessageWriter> write)
        {
            if (!Links.TryGetValue(peer, out Link link)) return;
            var writer = Header(type, link.Sent + 1, scene, visit);
            write?.Invoke(writer);
            var data = writer.ToArray();
            if (data.Length > Config.MaxMessageBytes)
                throw new InvalidOperationException($"ItemSync: {type} überschreitet MaxMessageBytes");
            link.Outgoing.Enqueue(new Packet { Number = ++link.Sent, Bytes = data });
        }

        private static void OnAck(ulong peer, MessageReader reader)
        {
            if (!Links.TryGetValue(peer, out Link link) || reader.ReadULong() != NetworkSession.LobbyId) return;
            long number = reader.ReadLong();
            if (number > link.Sent) return;
            while (link.Outgoing.TryPeek(out Packet p) && p.Number <= number)
            {
                link.Outgoing.Dequeue();
                if (p.Bytes[0] == (byte)MessageId.WorldItems)
                    Log.Debug($"WorldItemSync: Paket #{p.Number} bestätigt");
            }
        }

        private static void Receive(ulong peer, MessageReader reader)
        {
            if (!Links.TryGetValue(peer, out Link link) || reader.ReadULong() != NetworkSession.LobbyId) return;
            long number = reader.ReadLong();
            if (number <= link.Received) Ack(peer, link.Received);
            else if (number <= link.Received + Window) link.Incoming.TryAdd(number, reader);
        }

        private static void Ack(ulong peer, long number) =>
            SteamP2P.Send(peer, new MessageWriter(MessageId.ItemAck).WriteULong(NetworkSession.LobbyId)
                .WriteLong(number).ToArray(), reliable: true);

        public static void Update(float now)
        {
            foreach (var pair in Links)
            {
                ulong peer = pair.Key;
                Link link = pair.Value;
                long before = link.Received;
                while (link.Incoming.Remove(link.Received + 1, out MessageReader reader))
                {
                    try
                    {
                        string scene = reader.ReadString();
                        long visit = reader.ReadLong();
                        ItemSync.Receive(peer, scene, visit, reader);
                        link.Received++;
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"ItemSync: {reader.Id} #{link.Received + 1} nicht bestätigt, erneuter Versuch folgt", ex);
                        break;
                    }
                }
                if (before != link.Received) Ack(peer, link.Received);

                int count = 0;
                foreach (Packet packet in link.Outgoing)
                {
                    if (++count > Window) break;
                    if (now < packet.RetryAt) continue;
                    packet.RetryAt = now + Math.Max(0.25f, Config.ItemRetrySeconds);
                    if (!SteamP2P.Send(peer, packet.Bytes, reliable: true))
                    {
                        Log.Warning($"ItemSync: Senden von #{packet.Number} fehlgeschlagen, wiederhole");
                        break;
                    }
                }
            }
        }
    }
}
