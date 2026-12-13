using System;
using System.Collections.Generic;
using System.Text;
using TLDMultiplayer.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using ObjectGuid = Il2Cpp.ObjectGuid;
using PdidTable = Il2CppTLD.PDID.PdidTable;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Kennungen für Objekte der Spielwelt (Roadmap 3.3–3.5), damit beide Spieler dasselbe Objekt meinen.
    /// Bevorzugt die GUID des Spiels (ObjectGuid/PDID), sonst der Pfad in der Szene ("path:" + Name#Index/…).
    /// Außerdem der gemeinsame Schalter <see cref="Applying"/>: Während die Mod selbst etwas ändert,
    /// melden die Patches nichts (kein Echo).
    /// </summary>
    public static class WorldIds
    {
        private const string PathPrefix = "path:";

        /// <summary>true, während die Mod eine Änderung des Mitspielers anwendet.</summary>
        public static bool Applying { get; set; }

        /// <summary>Eigener Spieler ist im Spiel und die Szene ist fertig geladen (Meldungen kurz nach dem Laden ignorieren).</summary>
        public static bool LocalReady(float now) =>
            PlayerSync.LocalScene != null && now - PlayerSync.LocalSceneChangedAt >= Config.SceneSettleSeconds;

        /// <summary>GUID des Objekts oder null.</summary>
        public static string GetGuid(GameObject go)
        {
            if (go == null) return null;
            try
            {
                string guid = ObjectGuid.MaybeGetGuidFromGameObject(go);
                return string.IsNullOrEmpty(guid) ? null : guid;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Objekt zur GUID oder null.</summary>
        public static GameObject FindByGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            try
            {
                return PdidTable.GetGameObject(guid);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Kennung: GUID, falls vorhanden, sonst Pfad in der Szene.</summary>
        public static string GetId(GameObject go)
        {
            string guid = GetGuid(go);
            return guid ?? PathPrefix + GetPath(go.transform);
        }

        /// <summary>Objekt zur Kennung (GUID oder Pfad) oder null.</summary>
        public static GameObject FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return id.StartsWith(PathPrefix, StringComparison.Ordinal) ? FindByPath(id.Substring(PathPrefix.Length)) : FindByGuid(id);
        }

        /// <summary>Pfad "Szene|Wurzel#i/Kind#i/…" (Index unter Geschwistern, damit gleiche Namen eindeutig sind).</summary>
        public static string GetPath(Transform t)
        {
            var parts = new List<string>();
            Transform current = t;
            while (current != null)
            {
                parts.Add(current.name + "#" + current.GetSiblingIndex());
                current = current.parent;
            }
            parts.Reverse();
            var sb = new StringBuilder();
            sb.Append(t.gameObject.scene.name).Append('|');
            sb.Append(string.Join("/", parts));
            return sb.ToString();
        }

        private static GameObject FindByPath(string path)
        {
            try
            {
                int bar = path.IndexOf('|');
                if (bar < 0) return null;
                Scene scene = SceneManager.GetSceneByName(path.Substring(0, bar));
                if (!scene.IsValid() || !scene.isLoaded) return null;
                string[] parts = path.Substring(bar + 1).Split('/');

                Transform current = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (Matches(root.transform, parts[0])) { current = root.transform; break; }
                }
                for (int i = 1; i < parts.Length && current != null; i++)
                {
                    Transform next = null;
                    for (int c = 0; c < current.childCount; c++)
                    {
                        Transform child = current.GetChild(c);
                        if (Matches(child, parts[i])) { next = child; break; }
                    }
                    current = next;
                }
                return current != null ? current.gameObject : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool Matches(Transform t, string part) => part == t.name + "#" + t.GetSiblingIndex();
    }
}
