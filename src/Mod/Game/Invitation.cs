using System;
using System.Text.RegularExpressions;

namespace TournoiDelom.Game
{
    /// <summary>Invitation link: server and room code in a single text, to send to a friend by any means.</summary>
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

        /// <summary>Finds a link anywhere in the text, as it is often copied with the rest of the message. Null if there is none.</summary>
        public static Invitation Find(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxTextLength) return null;
            var match = Link.Match(text);
            return match.Success ? new Invitation(match.Groups[1].Value, match.Groups[2].Value) : null;
        }
    }
}
