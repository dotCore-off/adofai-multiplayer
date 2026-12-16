using System;
using System.IO;
using System.Xml.Serialization;
using UnityEngine;

namespace TournoiDelom
{
    /// <summary>Settings of the player, in Settings.xml next to the mod. Same format as Unity Mod Manager, which wrote it before 1.7.</summary>
    public sealed class Settings
    {
        public string PlayerName = "";
        /// <summary>Only used in local development (see GameServer).</summary>
        public string Server = "127.0.0.1:" + Protocol.ProtocolInfo.DefaultPort;
        /// <summary>Key in the address of the stream window, created on first use.</summary>
        public string PanelKey = "";
        /// <summary>UI preview with fake data, opened with F9.</summary>
        public bool DebugTools = false;
        /// <summary>Screens per team in the tournament view, 0 = as many as the largest team.</summary>
        public int TournamentScreens = 0;
        /// <summary>How far the tournament view runs behind the players, in seconds.</summary>
        public int TournamentDelay = 5;
        /// <summary>Shows the received emotes in a corner while playing. Otherwise, only once the map is over.</summary>
        public bool EmotesWhilePlaying = false;
        /// <summary>Preview of the chosen map in the waiting room.</summary>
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

    /// <summary>Key with its modifiers. The field names are those of Settings.xml.</summary>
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

        /// <summary>The combination just pressed, or null. Modifiers alone don't count.</summary>
        public static Hotkey Pressed()
        {
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
                if (key > KeyCode.None && key < KeyCode.Mouse0 && !IsModifier(key) && Input.GetKeyDown(key)) return new Hotkey { keyCode = key, modifiers = Held };
            return null;
        }

        private static bool IsModifier(KeyCode key) => key >= KeyCode.Numlock && key <= KeyCode.AltGr;

        /// <summary>A key used to play or to type would open the menu in the middle of a match or a message.</summary>
        public bool IsSafe => (keyCode >= KeyCode.F1 && keyCode <= KeyCode.F15) || (keyCode >= KeyCode.Insert && keyCode <= KeyCode.PageDown)
            || ((modifiers & (Control | Alt)) != 0 && keyCode != KeyCode.Escape);

        public override string ToString() =>
            ((modifiers & Control) != 0 ? "Ctrl+" : "") + ((modifiers & Shift) != 0 ? "Shift+" : "") + ((modifiers & Alt) != 0 ? "Alt+" : "") + keyCode;
    }
}
