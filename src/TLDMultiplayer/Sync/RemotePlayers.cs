using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using UnityEngine;
using GameManager = Il2Cpp.GameManager;
using Object = UnityEngine.Object;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 2.2: Mitspieler als Platzhalter-Figur (Kapsel ohne Kollision) mit Namen darstellen.
    /// Position und Blickrichtung kommen geglättet aus PlayerSync (2.3); Szenenwechsel gründlich in 2.4.
    /// </summary>
    public static class RemotePlayers
    {
        // Maße der Platzhalter-Figur (Unity-Kapsel ist 2 m hoch und 1 m breit)
        private const float FigureHeight = 1.8f;
        private const float FigureWidth = 0.5f;
        // Namensschild etwas über dem Kopf
        private const float NameTagOffset = 0.3f;
        private const float NameTagWidth = 220f;
        private const float NameTagHeight = 22f;

        private sealed class View
        {
            public GameObject Figure;
            public bool Visible;
        }

        private static readonly Dictionary<ulong, View> _views = new Dictionary<ulong, View>();
        private static bool _registered;
        private static bool _errorLogged;
        private static GUIStyle _nameStyle;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            PeerConnections.Removed += Remove;
        }

        /// <summary>Jeden Frame: Figuren erzeugen, verschieben, ein- oder ausblenden.</summary>
        public static void Update()
        {
            try
            {
                string localScene = GetLocalScene();
                foreach (ulong id in PeerConnections.GetConnected())
                {
                    PlayerSync.RemoteState state = PlayerSync.GetRemote(id);
                    bool show = state != null && localScene != null && state.Scene == localScene;

                    if (!_views.TryGetValue(id, out View view))
                    {
                        if (!show) continue;
                        view = new View();
                        _views[id] = view;
                    }

                    if (show)
                    {
                        // Nach einem Szenenwechsel hat Unity die Figur zerstört: neu erzeugen
                        if (view.Figure == null) view.Figure = CreateFigure(id);
                        // Geglättet und leicht verzögert anzeigen (Roadmap 2.3)
                        state.Sample(Time.unscaledTime - Config.InterpolationDelay, out Vector3 position, out float yaw);
                        // Kapsel-Mitte liegt auf halber Höhe über den Füßen
                        view.Figure.transform.position = position + Vector3.up * (FigureHeight / 2f);
                        view.Figure.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    }

                    if (view.Visible != show)
                    {
                        view.Visible = show;
                        if (view.Figure != null) view.Figure.SetActive(show);
                        Log.Debug($"RemotePlayers: Figur von {id} {(show ? "eingeblendet" : "ausgeblendet")}");
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    Log.Error("RemotePlayers: Fehler beim Aktualisieren der Figuren", ex);
                }
            }
        }

        /// <summary>Aus OnGUI aufrufen: Namen und Entfernung über den sichtbaren Figuren.</summary>
        public static void DrawNameTags()
        {
            if (!Config.ShowNameTags || _views.Count == 0) return;
            try
            {
                Camera camera = GameManager.GetMainCamera();
                Transform player = GameManager.GetPlayerTransform();
                if (camera == null || player == null) return;

                if (_nameStyle == null)
                {
                    _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                }

                foreach (var pair in _views)
                {
                    View view = pair.Value;
                    if (!view.Visible || view.Figure == null) continue;

                    Vector3 head = view.Figure.transform.position + Vector3.up * (FigureHeight / 2f + NameTagOffset);
                    Vector3 screen = camera.WorldToScreenPoint(head);
                    if (screen.z <= 0f) continue; // hinter der Kamera

                    float distance = Vector3.Distance(player.position, head);
                    string text = $"{NetworkSession.GetName(pair.Key)} ({distance:F0} m)";
                    // IMGUI zählt y von oben, Bildschirmkoordinaten von unten
                    var rect = new Rect(screen.x - NameTagWidth / 2f, Screen.height - screen.y - NameTagHeight / 2f, NameTagWidth, NameTagHeight);
                    GUI.Label(rect, text, _nameStyle);
                }
            }
            catch (Exception ex)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    Log.Error("RemotePlayers: Fehler beim Zeichnen der Namen", ex);
                }
            }
        }

        /// <summary>Figur eines Spielers entfernen (Trennung).</summary>
        public static void Remove(ulong steamId)
        {
            if (!_views.TryGetValue(steamId, out View view)) return;
            _views.Remove(steamId);
            if (view.Figure != null) Object.Destroy(view.Figure);
            Log.Debug($"RemotePlayers: Figur von {steamId} entfernt");
        }

        private static GameObject CreateFigure(ulong steamId)
        {
            GameObject figure = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            figure.name = $"TLDMP_RemotePlayer_{steamId}";
            figure.transform.localScale = new Vector3(FigureWidth, FigureHeight / 2f, FigureWidth);

            // Keine Kollision: man läuft durch die Figur hindurch, sie stört das Spiel nicht
            Collider collider = figure.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);

            Renderer renderer = figure.GetComponent<Renderer>();
            if (renderer != null)
            {
                Log.Info($"RemotePlayers: Figur für {steamId} erzeugt (Shader: {renderer.sharedMaterial?.shader?.name ?? "keiner"})");
            }
            return figure;
        }

        private static string GetLocalScene()
        {
            if (GameManager.IsMainMenuActive() || GameManager.IsEmptySceneActive()) return null;
            if (GameManager.GetPlayerTransform() == null) return null;
            return GameManager.m_ActiveScene;
        }
    }
}
