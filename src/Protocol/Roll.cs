using System.Text.RegularExpressions;

namespace TournoiDelom.Protocol
{
    /// <summary>"!roll" chat command. The server draws the number: everyone sees the same, and no one can choose it.</summary>
    public static class Roll
    {
        public const int DefaultMax = 100, Limit = 1000000;
        /// <summary>Start of a result. Only the server sends messages without an author: a player can't fake one.</summary>
        public const string Prefix = ":dice: ";

        private static readonly Regex Command = new Regex(@"^!roll(?:\s+(.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Range = new Regex(@"^([0-9]{1,7})(?:(?:\s+|\s*-\s*)([0-9]{1,7}))?$");

        /// <summary>False if the message isn't the command. <paramref name="error"/> is set if it is malformed.</summary>
        public static bool TryParse(string text, out int min, out int max, out string error)
        {
            min = 0;
            max = DefaultMax;
            error = null;
            var command = Command.Match((text ?? "").Trim());
            if (!command.Success) return false;
            if (!command.Groups[1].Success) return true;

            var range = Range.Match(command.Groups[1].Value);
            if (range.Success)
            {
                int first = int.Parse(range.Groups[1].Value);
                if (range.Groups[2].Success) (min, max) = (first, int.Parse(range.Groups[2].Value));
                else max = first;
                if (min > max) (min, max) = (max, min);
            }
            if (!range.Success || min == max || max > Limit)
                error = "Use !roll, !roll 20 or !roll 5 10. The highest number allowed is " + Limit + ".";
            return true;
        }

        public static string Result(string name, int value, int min, int max) => Prefix + name + " rolled " + value + " (" + min + " to " + max + ")";
    }
}
