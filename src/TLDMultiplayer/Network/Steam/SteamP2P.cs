using System;
using System.Runtime.InteropServices;
using TLDMultiplayer.Core;

namespace TLDMultiplayer.Network.Steam
{
    /// <summary>
    /// Reiner P2P-Transport über ISteamNetworkingMessages (Steam-Relay, keine Portfreigaben):
    /// Bytes an einen Spieler senden, empfangene Bytes weitergeben, Sitzung schließen.
    /// Was in den Bytes steht, regelt Network\Messages; den Verbindungsaufbau regelt Network\PeerConnections.
    /// </summary>
    public static class SteamP2P
    {
        /// <summary>Empfangene Nachricht: Absender und Bytes.</summary>
        public static event Action<ulong, byte[]> MessageReceived;

        private static readonly IntPtr _identity = Marshal.AllocHGlobal(SteamNative.NetworkingIdentitySize);
        private static IntPtr[] _receiveBuffer = new IntPtr[0];

        /// <summary>Bytes senden. reliable = zuverlässig und in Reihenfolge, sonst schnell (darf verloren gehen).</summary>
        public static unsafe bool Send(ulong steamId, byte[] data, bool reliable)
        {
            if (data == null || data.Length == 0) return false;
            if (data.Length > Config.MaxMessageBytes)
            {
                Log.Warning($"P2P: Nachricht mit {data.Length} Bytes ist größer als MaxMessageBytes ({Config.MaxMessageBytes}), nicht gesendet");
                return false;
            }

            SetIdentity(steamId);
            int flags = reliable ? SteamNative.SendReliableAutoRestart : SteamNative.SendUnreliableAutoRestart;
            int result;
            fixed (byte* ptr = data)
            {
                result = SteamNative.SteamAPI_ISteamNetworkingMessages_SendMessageToUser(
                    Messages(), _identity, (IntPtr)ptr, (uint)data.Length, flags, Config.P2PChannel);
            }
            if (result != SteamNative.ResultOk)
            {
                Log.Debug($"P2P: Senden an {steamId} meldet Steam-Ergebnis {result}");
                return false;
            }
            return true;
        }

        /// <summary>Jeden Frame aufrufen: wartende Nachrichten abholen und weitergeben.</summary>
        public static void ReceiveAll()
        {
            int max = Math.Max(1, Config.MaxMessagesPerFrame);
            if (_receiveBuffer.Length != max) _receiveBuffer = new IntPtr[max];

            int count = SteamNative.SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel(Messages(), Config.P2PChannel, _receiveBuffer, max);
            for (int i = 0; i < count; i++)
            {
                IntPtr msg = _receiveBuffer[i];
                ulong sender;
                byte[] bytes;
                try
                {
                    IntPtr data = Marshal.ReadIntPtr(msg, 0);
                    int size = Marshal.ReadInt32(msg, IntPtr.Size);
                    sender = SteamNative.SteamAPI_SteamNetworkingIdentity_GetSteamID64(msg + SteamNative.MessagePeerIdentityOffset);
                    if (size < 1 || data == IntPtr.Zero) continue;
                    if (size > Config.MaxMessageBytes)
                    {
                        Log.Warning($"P2P: Nachricht von {sender} mit {size} Bytes zu groß, verworfen");
                        continue;
                    }
                    bytes = new byte[size];
                    Marshal.Copy(data, bytes, 0, size);
                }
                finally
                {
                    SteamNative.SteamAPI_SteamNetworkingMessage_t_Release(msg);
                }
                MessageReceived?.Invoke(sender, bytes);
            }
        }

        /// <summary>Sitzung mit einem Spieler schließen.</summary>
        public static void CloseSession(ulong steamId)
        {
            SetIdentity(steamId);
            SteamNative.SteamAPI_ISteamNetworkingMessages_CloseSessionWithUser(Messages(), _identity);
        }

        private static void SetIdentity(ulong steamId)
        {
            for (int i = 0; i < SteamNative.NetworkingIdentitySize; i++) Marshal.WriteByte(_identity, i, 0);
            SteamNative.SteamAPI_SteamNetworkingIdentity_SetSteamID64(_identity, steamId);
        }

        private static IntPtr Messages() => SteamNative.SteamAPI_SteamNetworkingMessages_SteamAPI_v002();
    }
}
