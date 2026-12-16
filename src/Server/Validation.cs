using System.Text;
using TournoiDelom.Protocol;

namespace TournoiDelom.Server;

/// <summary>Nettoyage de tout ce qui vient des clients avant stockage ou rediffusion.</summary>
public static class Validation
{
    /// <summary>
    /// Retire les caractères de contrôle et, sauf demande contraire, les chevrons (balises « rich text » d'Unity), puis tronque.
    /// </summary>
    public static string Text(string value, int maxLength, bool keepBrackets = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var sb = new StringBuilder();
        foreach (var rune in value.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (!keepBrackets && rune.Value is '<' or '>') continue;
            var category = Rune.GetUnicodeCategory(rune);
            if (category is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator) continue;
            if (sb.Length + rune.Utf16SequenceLength > maxLength) break;
            sb.Append(rune.ToString());
        }
        return sb.ToString().Trim();
    }

    public static MapInfo Clean(MapInfo map)
    {
        if (map == null || !Enum.IsDefined(map.Kind)) return null;
        string id = Text(map.Id, 128);
        string hash = (map.Hash ?? "").ToLowerInvariant();
        if (id.Length == 0) return null;
        // L'identifiant est un nom de dossier côté client : aucun chemin autorisé.
        if (id.IndexOfAny(['/', '\\', ':']) >= 0 || id.Contains("..")) return null;
        if (map.Kind == MapKind.Custom && (hash.Length != 64 || !hash.All(char.IsAsciiHexDigit))) return null;
        return new MapInfo
        {
            Kind = map.Kind,
            Id = id,
            Title = Text(map.Title, 100) is { Length: > 0 } title ? title : id,
            Artist = Text(map.Artist, 100),
            Author = Text(map.Author, 100),
            WorkshopId = map.Kind == MapKind.Custom ? map.WorkshopId : 0,
            Hash = map.Kind == MapKind.Custom ? hash : null
        };
    }

    public static RoomSettings Clean(RoomSettings s)
    {
        s ??= new RoomSettings();
        var d = new RoomSettings();
        return new RoomSettings
        {
            WinCondition = Enum.IsDefined(s.WinCondition) ? s.WinCondition : d.WinCondition,
            NoFail = s.NoFail,
            Speed = float.IsFinite(s.Speed)
                ? MathF.Round(Math.Clamp(s.Speed, ProtocolInfo.MinSpeed, ProtocolInfo.MaxSpeed), 2)
                : d.Speed,
            Difficulty = Enum.IsDefined(s.Difficulty) ? s.Difficulty : d.Difficulty,
            Limit = Enum.IsDefined(s.Limit) ? s.Limit : d.Limit,
            Holds = Enum.IsDefined(s.Holds) ? s.Holds : d.Holds,
            Teams = s.Teams,
            BestOf = Math.Clamp(s.BestOf, 1, ProtocolInfo.MaxBestOf) | 1
        };
    }

    public static Score Clean(Score s)
    {
        var counts = new int[JudgementRules.Count];
        if (s.Counts != null)
            for (int i = 0; i < Math.Min(counts.Length, s.Counts.Length); i++) counts[i] = Math.Max(0, s.Counts[i]);
        int combo = Math.Max(0, s.Combo);
        return new Score
        {
            Progress = Ratio(s.Progress, 1f),
            Accuracy = Ratio(s.Accuracy, 100f), // +0,01 % par Perfect : peut dépasser 100 % sur les longues maps
            XAccuracy = Ratio(s.XAccuracy, 1f),
            Combo = combo,
            MaxCombo = Math.Max(combo, s.MaxCombo),
            Counts = counts
        };
    }

    private static float Ratio(float v, float max) => float.IsFinite(v) ? Math.Clamp(v, 0f, max) : 0f;
}
