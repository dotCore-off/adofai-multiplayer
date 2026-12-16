using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Emojis du chat. Ils voyagent sous forme de texte (« :fire: »), car la police du jeu ne sait pas les afficher :
    /// chaque écran les remplace par une image du même nom (dossier UI/Emotes).
    /// </summary>
    public static class Emojis
    {
        /// <summary>Dans l'ordre du sélecteur.</summary>
        public static readonly (string Name, string Symbol)[] All =
        {
            ("smile", "😄"), ("laugh", "😂"), ("sweat", "😅"), ("wink", "😉"), ("love", "😍"), ("cool", "😎"),
            ("party", "🥳"), ("think", "🤔"), ("yawn", "🥱"), ("sleep", "😴"), ("cry", "😭"), ("scared", "😱"),
            ("angry", "😡"), ("clown", "🤡"), ("skull", "💀"), ("eyes", "👀"), ("yes", "👍"), ("no", "👎"),
            ("clap", "👏"), ("wave", "👋"), ("fist", "👊"), ("pray", "🙏"), ("strong", "💪"), ("heart", "❤"),
            ("broken", "💔"), ("fire", "🔥"), ("ice", "🧊"), ("star", "⭐"), ("trophy", "🏆"), ("hundred", "💯"),
            ("music", "🎵"), ("tomato", "🍅"), ("salt", "🧂"), ("trash", "🗑"), ("chicken", "🐔"), ("turtle", "🐢")
        };

        private static readonly Regex Code = new Regex(":([a-z]+):");
        private static readonly Dictionary<string, string> Names = All.ToDictionary(e => e.Symbol, e => e.Name);
        /// <summary>Un symbole connu, et ce qui peut le suivre : variante en couleur, teinte de peau.</summary>
        private static readonly Regex Symbols = new Regex(
            "(" + string.Join("|", All.Select(e => Regex.Escape(e.Symbol))) + ")(?:\uFE0F|\uD83C[\uDFFB-\uDFFF])*");

        public static bool Exists(string name) => Array.Exists(All, e => e.Name == name);

        public static string CodeOf(string name) => ":" + name + ":";

        /// <summary>Remplace les emojis tapés avec le clavier de Windows par leur code. Les autres restent tels quels.</summary>
        public static string Encode(string text) => text == null ? null : Symbols.Replace(text, m => CodeOf(Names[m.Groups[1].Value]));

        /// <summary>Morceaux du message, dans l'ordre : du texte, ou le nom d'un emoji.</summary>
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
                    at = match.Index + match.Length - 1; // le « : » final peut ouvrir un vrai code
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
