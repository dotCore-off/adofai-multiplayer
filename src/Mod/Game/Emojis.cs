using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Chat emojis. They travel as text (":fire:") because the font of the game can't display them: each screen replaces them with the picture of the
    /// same name (UI/Emotes).
    /// </summary>
    public static class Emojis
    {
        /// <summary>In the order of the picker.</summary>
        public static readonly (string Name, string Symbol)[] All =
        {
            ("smile", "😄"), ("grin", "😁"), ("laugh", "😂"), ("rofl", "🤣"), ("sweat", "😅"), ("wink", "😉"),
            ("tongue", "😜"), ("love", "😍"), ("kiss", "😘"), ("hug", "🤗"), ("cool", "😎"), ("nerd", "🤓"),
            ("party", "🥳"), ("angel", "😇"), ("smirk", "😏"), ("think", "🤔"), ("shush", "🤫"), ("eyeroll", "🙄"),
            ("yawn", "🥱"), ("sleep", "😴"), ("sad", "😢"), ("plead", "🥺"), ("cry", "😭"), ("scared", "😱"),
            ("cold", "🥶"), ("hot", "🥵"), ("sick", "🤢"), ("vomit", "🤮"), ("dizzy", "😵"), ("mindblown", "🤯"), ("angry", "😡"),
            ("devil", "😈"), ("salute", "🫡"), ("facepalm", "🤦"), ("shrug", "🤷"), ("clown", "🤡"), ("skull", "💀"),
            ("ghost", "👻"), ("alien", "👽"), ("robot", "🤖"), ("poop", "💩"), ("monkey", "🙈"), ("eyes", "👀"),
            ("yes", "👍"), ("no", "👎"), ("ok", "👌"), ("victory", "✌"), ("luck", "🤞"), ("clap", "👏"),
            ("wave", "👋"), ("fist", "👊"), ("deal", "🤝"), ("pray", "🙏"), ("strong", "💪"), ("heart", "❤"),
            ("broken", "💔"), ("fire", "🔥"), ("ice", "🧊"), ("boom", "💥"), ("lightning", "⚡"), ("rocket", "🚀"),
            ("star", "⭐"), ("hundred", "💯"), ("target", "🎯"), ("crown", "👑"), ("trophy", "🏆"), ("medal", "🥇"),
            ("music", "🎵"), ("dice", "🎲"), ("popcorn", "🍿"), ("pizza", "🍕"), ("tomato", "🍅"), ("salt", "🧂"),
            ("trash", "🗑"), ("chicken", "🐔"), ("turtle", "🐢"), ("snail", "🐌"), ("tomb", "🪦"), ("pirate", "🏴\u200D☠"),
            ("moai", "🗿"), ("chains", "⛓"), ("lick", "👅"), ("pregnant", "🫃"), ("israel", "🇮🇱"), ("wilted", "🥀"),
            ("swords", "⚔"), ("nuclear", "☢")
        };

        private static readonly Regex Code = new Regex(":([a-z]+):");
        private static readonly Dictionary<string, string> Names = All.ToDictionary(e => e.Symbol, e => e.Name);
        /// <summary>A known symbol and what may follow it: color variant, skin tone, gender.</summary>
        private static readonly Regex Symbols = new Regex(
            "(" + string.Join("|", All.Select(e => Regex.Escape(e.Symbol))) + ")(?:\uFE0F|\uD83C[\uDFFB-\uDFFF]|\u200D[\u2640\u2642])*");

        public static bool Exists(string name) => Array.Exists(All, e => e.Name == name);

        public static string CodeOf(string name) => ":" + name + ":";

        /// <summary>Replaces the emojis typed with the Windows keyboard by their code. The others stay as they are.</summary>
        public static string Encode(string text) => text == null ? null : Symbols.Replace(text, m => CodeOf(Names[m.Groups[1].Value]));

        /// <summary>Parts of the message, in order: text, or the name of an emoji.</summary>
        public static List<(string Text, string Emoji)> Split(string text)
        {
            var parts = new List<(string, string)>();
            int from = 0, at = 0;
            while (at < text.Length)
            {
                var match = Code.Match(text, at);
                if (!match.Success) break;
                string name = match.Groups[1].Value;
                if (!Exists(name))
                {
                    at = match.Index + match.Length - 1; // the last ":" may open a real code
                    continue;
                }
                if (match.Index > from) parts.Add((text.Substring(from, match.Index - from), null));
                parts.Add((null, name));
                from = at = match.Index + match.Length;
            }
            if (from < text.Length) parts.Add((text.Substring(from), null));
            return parts;
        }
    }
}
