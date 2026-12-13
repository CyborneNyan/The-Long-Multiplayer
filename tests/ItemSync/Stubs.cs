using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TLDMultiplayer.Sync;

// Ersatz für die Spielobjekte und den Steam-Transport. Kein Spiel und kein Steam-Konto erforderlich.
namespace TLDMultiplayer.Core
{
    public static class Config
    {
        public const float WorldItemsDelaySeconds = 3, SceneSettleSeconds = 1, ContainerCheckSeconds = 1,
            ItemMatchRadius = .5f, ItemPlacementWatchSeconds = 15, ItemRetrySeconds = 2,
            ConnectionTimeoutSeconds = 10, BackgroundTimeoutSeconds = 180, ConnectTimeoutSeconds = 20,
            HeartbeatSeconds = 1, HelloResendSeconds = 1;
        public const int WorldItemsPerMessage = 150, MaxMessageBytes = 150;
    }

    public static class Log
    {
        public static void Info(string s) { }
        public static void Debug(string s) { }
        public static void Error(string s, Exception e) => throw new Exception(s, e);
        public static void Warning(string s) => Console.WriteLine(s);
    }
}

namespace TLDMultiplayer.Network
{
    public static class NetworkSession
    {
        public static ulong LocalSteamId => PeerConnections.IsHost ? 1UL : 2UL;
        public static ulong LobbyId => 123;
        public static string GetName(ulong id) => "peer";
        public static Action Ended;
    }
}

namespace TLDMultiplayer.Network.Steam
{
    public static class SteamP2P
    {
        public static readonly List<byte[]> Sent = new();
        public static bool Fail;
        public static Action<ulong, byte[]> MessageReceived;
        public static void CloseSession(ulong id) { }
        public static void ReceiveAll() { }
        public static bool Send(ulong id, byte[] data, bool reliable)
        {
            if (data.Length > Core.Config.MaxMessageBytes) throw new Exception("Paket zu groß");
            if (!Fail) Sent.Add(data);
            return !Fail;
        }
    }
}

namespace TLDMultiplayer.Sync
{
    public static class PlayerSync
    {
        public static string LocalScene = "Lake";
        public static float LocalSceneChangedAt = 0;
        public class RemoteState { public string Scene = "Lake"; }
        public static RemoteState GetRemote(ulong id) => new();
    }

    public static class WorldIds
    {
        public static bool Applying;
        public static string GetGuid(GameObject go) => go.guid;
        public static GameObject FindByGuid(string id) => null;
        public static bool LocalReady(float now) => PlayerSync.LocalScene != null && now >= 1;
    }
}

namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public float sqrMagnitude => x * x + y * y + z * z;
        public static float Distance(Vector3 a, Vector3 b) => Math.Abs(a.x - b.x);
    }

    public struct Quaternion(float x, float y, float z, float w)
    {
        public float x = x, y = y, z = z, w = w;
        public static float Angle(Quaternion a, Quaternion b) => Math.Abs(a.x - b.x);
        public static float Dot(Quaternion a, Quaternion b) => a.x*b.x + a.y*b.y + a.z*b.z + a.w*b.w;
    }

    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetPositionAndRotation(Vector3 p, Quaternion q) { position = p; rotation = q; }
    }

    public class GameObject
    {
        public bool activeInHierarchy = true;
        public string guid;
        public T GetComponent<T>() where T : class => null;
    }
    public static class Time { public static float unscaledTime = 10; }
    public static class Application { public static bool isFocused = true; }
    public enum FindObjectsSortMode { None }
    public static class Object
    {
        public static readonly List<Il2Cpp.GearItem> World = new();
        public static T[] FindObjectsByType<T>(FindObjectsSortMode m) => World.Cast<T>().ToArray();
    }
}

namespace Il2Cpp
{
    public class GearItem
    {
        public string name = "Can";
        public float CurrentHP = 80;
        public bool m_InPlayerInventory, m_InsideContainer;
        public GameObject gameObject = new();
        public Transform transform = new();
        public Stack m_StackableItem = new();
        public int GetInstanceID() => GetHashCode();
    }

    public class Stack { public int m_Units = 1; }
    public static class GearManager
    {
        public static void DestroyGearObject(GearItem item) => UnityEngine.Object.World.Remove(item);
    }
    public static class GameManager
    {
        public static readonly PlayerManager Manager = new();
        public static PlayerManager GetPlayerManagerComponent() => Manager;
    }

    public class Inventory
    {
        public static int Count;
        public void AddGear(GearItem item, bool notify)
        {
            if (!ItemSync.BeforeAdd(this, item, notify, out var id)) return;
            item.m_InPlayerInventory = true;
            Count++;
            ItemSync.AfterAdd(id);
        }
    }

    public class PlayerManager
    {
        public bool m_InspectModeActive;
        public bool FailSpawn;
        public bool ProcessPickupItemInteraction(GearItem gear, bool equip, bool immediate, bool silent)
        {
            if (!ItemSync.BeforeInteraction(this, gear, equip, immediate, silent)) return false;
            if (!m_InspectModeActive) new Inventory().AddGear(gear, true);
            return true;
        }

        public GearItem InstantiateItemAtLocation(string name, int units, Vector3 pos, bool b)
        {
            if (FailSpawn) return null;
            var g = new GearItem { name = name };
            g.m_StackableItem.m_Units = units;
            UnityEngine.Object.World.Add(g);
            return g;
        }
    }

    public static class ObjectGuid { public static string GetGuidFromGameObject(GameObject o) => o.guid; }
    public class Container
    {
        public string name = "Box";
        public GameObject gameObject = new() { guid = "box" };
        public int GetInstanceID() => 1;
        public bool m_Inspected, m_NotPopulated, m_RolledSpawnChance;
        public List<int> m_Items = new(), m_GearToInstantiate = new();
        public void DestroyAllGear() => m_Items.Clear();
        public bool IsEmpty() => m_Items.Count == 0;
        public void MarkAsInspected() => m_Inspected = true;
        public bool IsInspected() => m_Inspected;
    }
    public static class ContainerManager
    {
        public static List<Container> m_Containers = new() { new() };
        public static Container FindContainerByGuid(string id) => m_Containers[0];
    }
}
