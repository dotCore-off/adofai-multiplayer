using System;
using System.Text.RegularExpressions;

namespace TournoiDelom.Game
{
    /// <summary>Lien d'invitation : serveur et code de room en un seul texte, à envoyer à un ami par n'importe quel moyen.</summary>
    public sealed class Invitation
    {
        private const int MaxTextLength = 2000;
        private static readonly Regex Link = new Regex(@"tournoidelom://([^\s/]{1,128})/([A-Z0-9]{5})(?![A-Z0-9])", RegexOptions.IgnoreCase);

        public string Address { get; }
        public string Code { get; }

        public Invitation(string address, string code)
        {
            Address = address.Trim();
            Code = code.Trim().ToUpperInvariant();
        }

        public override string ToString() => "tournoidelom://" + Address + "/" + Code;

        /// <summary>Cherche un lien n'importe où dans le texte : il est souvent copié avec le reste du message. Null s'il n'y en a pas.</summary>
        public static Invitation Find(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxTextLength) return null;
            var match = Link.Match(text);
            return match.Success ? new Invitation(match.Groups[1].Value, match.Groups[2].Value) : null;
        }
    }
}
