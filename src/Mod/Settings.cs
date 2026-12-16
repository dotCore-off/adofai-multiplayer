using System;
using System.IO;
using System.Xml.Serialization;
using UnityEngine;

namespace TournoiDelom
{
    /// <summary>Réglages du joueur, dans Settings.xml à côté du mod. Même format que celui d'Unity Mod Manager, qui l'écrivait avant la 1.7.</summary>
    public sealed class Settings
    {
        public string PlayerName = "";
        /// <summary>Utilisé seulement en développement local (voir GameServer).</summary>
        public string Server = "127.0.0.1:" + Protocol.ProtocolInfo.DefaultPort;
        /// <summary>Clé de l'adresse de la fenêtre de stream, créée à la première utilisation.</summary>
        public string PanelKey = "";
        /// <summary>Aperçu de l'interface avec de fausses données, ouvert avec F9.</summary>
        public bool DebugTools = false;
        /// <summary>Écrans par équipe sur la vue tournoi, 0 = autant que de joueurs dans la plus grande équipe.</summary>
        public int TournamentScreens = 0;
        /// <summary>Retard de la vue tournoi sur les joueurs, en secondes.</summary>
        public int TournamentDelay = 5;
        /// <summary>Emotes reçues pendant que l'on joue, dans un coin de l'écran. Sinon, seulement une fois la map finie.</summary>
        public bool EmotesWhilePlaying = false;
        /// <summary>Extrait de la map choisie, dans la salle d'attente.</summary>
        public bool MapMusic = true;
        public Hotkey OpenKey = new Hotkey { keyCode = KeyCode.F8 };

        public static Settings Load(string path, Action<Exception> onError)
        {
            try
            {
                if (File.Exists(path))
                    using (var stream = File.OpenRead(path))
                    {
                        var settings = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);
                        if (settings.OpenKey == null || settings.OpenKey.keyCode == KeyCode.None) settings.OpenKey = new Hotkey { keyCode = KeyCode.F8 };
                        return settings;
                    }
            }
            catch (Exception e) { onError(e); }
            return new Settings();
        }

        public void Save(string path, Action<Exception> onError)
        {
            try
            {
                using (var writer = new StreamWriter(path)) new XmlSerializer(typeof(Settings)).Serialize(writer, this);
            }
            catch (Exception e) { onError(e); }
        }
    }

    /// <summary>Touche avec ses modificateurs. Les noms des champs sont ceux de Settings.xml.</summary>
    public sealed class Hotkey
    {
        private const byte Control = 1, Shift = 2, Alt = 4;

        public KeyCode keyCode;
        public byte modifiers;

        private static byte Held =>
            (byte)((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ? Control : 0)
                | (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? Shift : 0)
                | (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ? Alt : 0));

        public bool Down() => Input.GetKeyDown(keyCode) && (Held & modifiers) == modifiers;

        /// <summary>La combinaison enfoncée à l'instant, ou null. Les modificateurs seuls ne comptent pas.</summary>
        public static Hotkey Pressed()
        {
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
                if (key > KeyCode.None && key < KeyCode.Mouse0 && !IsModifier(key) && Input.GetKeyDown(key)) return new Hotkey { keyCode = key, modifiers = Held };
            return null;
        }

        private static bool IsModifier(KeyCode key) => key >= KeyCode.Numlock && key <= KeyCode.AltGr;

        /// <summary>Une touche qui sert à jouer ou à écrire ouvrirait le menu en pleine partie ou en plein message.</summary>
        public bool IsSafe => (keyCode >= KeyCode.F1 && keyCode <= KeyCode.F15) || (keyCode >= KeyCode.Insert && keyCode <= KeyCode.PageDown)
            || ((modifiers & (Control | Alt)) != 0 && keyCode != KeyCode.Escape);

        public override string ToString() =>
            ((modifiers & Control) != 0 ? "Ctrl+" : "") + ((modifiers & Shift) != 0 ? "Shift+" : "") + ((modifiers & Alt) != 0 ? "Alt+" : "") + keyCode;
    }
}
