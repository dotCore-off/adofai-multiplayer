using System.Text.RegularExpressions;

namespace TournoiDelom.Protocol
{
    /// <summary>Commande « !roll » du chat. Le serveur tire le nombre : tout le monde voit le même, et personne ne peut le choisir.</summary>
    public static class Roll
    {
        public const int DefaultMax = 100, Limit = 1000000;
        /// <summary>Début d'un résultat. Seul le serveur envoie des messages sans auteur : un joueur ne peut pas en imiter un.</summary>
        public const string Prefix = ":dice: ";

        private static readonly Regex Command = new Regex(@"^!roll(?:\s+(.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Range = new Regex(@"^([0-9]{1,7})(?:(?:\s+|\s*-\s*)([0-9]{1,7}))?$");

        /// <summary>Faux si le message n'est pas la commande. <paramref name="error"/> est rempli si elle est mal écrite.</summary>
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
