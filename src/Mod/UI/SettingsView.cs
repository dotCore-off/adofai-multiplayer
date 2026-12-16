using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Réglages du mod : un bouton en haut du menu, et l'écran qu'il ouvre.</summary>
    internal sealed class SettingsView
    {
        private const float LabelWidth = 330f;

        private string _hint;

        public bool IsOpen { get; private set; }
        /// <summary>La prochaine touche enfoncée devient celle du menu : personne d'autre ne doit y réagir.</summary>
        public bool IsCapturing { get; private set; }

        public void Close() => IsOpen = IsCapturing = false;

        /// <summary>À appeler tant que <see cref="IsCapturing"/>.</summary>
        public void Capture()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                IsCapturing = false;
                return;
            }
            var key = Hotkey.Pressed();
            if (key == null) return;
            if (key.keyCode == DebugView.Key) _hint = key.keyCode + " opens the UI preview. Choose another key.";
            else if (!key.IsSafe) _hint = "Choose a function key, or add Ctrl or Alt.";
            else
            {
                Main.Settings.OpenKey = key;
                Main.SaveSettings();
                IsCapturing = false;
            }
        }

        public void DrawButton(Rect r)
        {
            Theme.Tip(r, "Settings");
            if (Theme.IconButton(r, Theme.Symbol.Gear, Theme.Line)) IsOpen = true;
        }

        public void Draw(Rect area)
        {
            var settings = Main.Settings;
            var card = new Rect(area.center.x - 330, area.center.y - 215, 660, 430);
            Theme.Glass(card);
            float x = card.x + 50, w = card.width - 100, y = card.y + 36;
            Theme.Label(new Rect(x, y, w, 50), "Settings", 40, Theme.Text, true);
            Theme.Label(new Rect(x, y, w, 50), "Version " + Main.Version + (Net.GameServer.IsDevelopment ? " (local development)" : ""), 20, Theme.Muted, false, TextAnchor.MiddleRight);
            y += 84;

            Rect Row(string label, string tip)
            {
                Theme.HelpLabel(new Rect(x, y, LabelWidth - 10, 48), label, tip);
                var control = new Rect(x + LabelWidth, y, w - LabelWidth, 48);
                y += 62;
                return control;
            }

            if (Theme.Button(Row("Key that opens the menu", Help.MenuKey), IsCapturing ? "Press a key…" : settings.OpenKey.ToString(), IsCapturing ? Theme.Ice : Theme.Line, true, 20))
            {
                IsCapturing = !IsCapturing;
                _hint = null;
            }
            bool emotes = Theme.Segments(Row("Emotes while I play", Help.EmotesWhilePlaying), Theme.OffOn, settings.EmotesWhilePlaying ? 1 : 0) == 1;
            bool debug = Theme.Segments(Row("UI preview", Help.UiPreview), Theme.OffOn, settings.DebugTools ? 1 : 0) == 1;
            if (emotes != settings.EmotesWhilePlaying || debug != settings.DebugTools)
            {
                settings.EmotesWhilePlaying = emotes;
                settings.DebugTools = debug;
                Main.SaveSettings();
            }

            if (IsCapturing) Theme.Label(new Rect(x, y - 4, w, 30), _hint ?? "Escape to cancel", 19, _hint != null ? Theme.Warn : Theme.Muted);
            if (Theme.Button(new Rect(x, card.yMax - 84, w, 56), "Close", Theme.Line, true, 22)) Close();
        }
    }
}
