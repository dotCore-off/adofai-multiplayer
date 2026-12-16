using TournoiDelom.Protocol;

namespace TournoiDelom.Server;

public static class Ranking
{
    /// <summary>
    /// Classe les joueurs selon le critère de la room. Les forfaits sont toujours derniers.
    /// Pour les critères de précision, terminer la map passe avant tout (sinon mourir à la première
    /// frappe donnerait 100 %) ; les joueurs éliminés sont départagés par leur progression.
    /// Une égalité parfaite donne le même rang, donc éventuellement plusieurs gagnants.
    /// </summary>
    public static List<RankedScore> Rank(IEnumerable<PlayerScore> players, WinCondition condition)
    {
        var ordered = players
            .Select(p => (Player: p, Key: SortKey(p, condition)))
            .OrderByDescending(x => x.Key, KeyComparer.Instance)
            .ToList();

        var result = new List<RankedScore>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            bool tied = i > 0 && KeyComparer.Instance.Compare(ordered[i].Key, ordered[i - 1].Key) == 0;
            int rank = tied ? result[i - 1].Rank : i + 1;
            var p = ordered[i].Player;
            result.Add(new RankedScore
            {
                Rank = rank,
                IsWinner = rank == 1 && p.Status != PlayStatus.Forfeit,
                PlayerId = p.PlayerId,
                Name = p.Name,
                Team = p.Team,
                Status = p.Status,
                Score = p.Score
            });
        }
        return result;
    }

    private static double[] SortKey(PlayerScore p, WinCondition condition)
    {
        var s = p.Score;
        double acc = Math.Round(s.Accuracy, 6), xacc = Math.Round(s.XAccuracy, 6), progress = Math.Round(s.Progress, 6);

        if (p.Status == PlayStatus.Forfeit) return [0, progress, 0, 0, 0];
        if (condition == WinCondition.MaxCombo) return [2, 0, s.MaxCombo, xacc, acc];

        bool finished = p.Status == PlayStatus.Finished;
        double tier = finished ? 2 : 1, reached = finished ? 0 : progress;
        return condition == WinCondition.Accuracy
            ? [tier, reached, acc, xacc, s.MaxCombo]
            : [tier, reached, xacc, acc, s.MaxCombo];
    }

    private sealed class KeyComparer : IComparer<double[]>
    {
        public static readonly KeyComparer Instance = new();

        public int Compare(double[] a, double[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                int c = a[i].CompareTo(b[i]);
                if (c != 0) return c;
            }
            return 0;
        }
    }
}
