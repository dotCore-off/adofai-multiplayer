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
        /// <summary>Un symbole connu, et ce qui peut le suivre : variante en couleur, teinte de peau, homme ou femme.</summary>
        private static readonly Regex Symbols = new Regex(
            "(" + string.Join("|", All.Select(e => Regex.Escape(e.Symbol))) + ")(?:\uFE0F|\uD83C[\uDFFB-\uDFFF]|\u200D[\u2640\u2642])*");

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
