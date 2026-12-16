using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TournoiDelom.Protocol;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Titre pour rire donné à chaque joueur en fin de map. Calculé seulement à partir des résultats : tout le monde voit les
    /// mêmes. Un titre n'est donné qu'une fois par map, à celui qui le mérite le plus.
    /// </summary>
    public sealed class FunTitle
    {
        private const int MinHits = 20;

        public string Text { get; }
        /// <summary>La preuve chiffrée, vide pour un titre gratuit.</summary>
        public string Reason { get; }

        private FunTitle(string text, string reason)
        {
            Text = text;
            Reason = reason;
        }

        private static readonly string[] Spare =
        {
            "Here for the vibes", "Certified circle enjoyer", "Professional tile toucher", "Emotional support planet",
            "Blames the keyboard", "It was lag", "Secret weapon", "Main character energy", "Still warming up",
            "Final boss in training", "Planet whisperer", "Statistically present", "Plays with their elbows",
            "Background music expert", "Quietly dangerous", "Just happy to be here"
        };

        private sealed class Candidate
        {
            public RankedScore Player;
            public double Merit;
            public string Rule, Text, Reason;
        }

        private static MatchResults _last;
        private static Dictionary<int, FunTitle> _titles;

        /// <summary>Titre d'un joueur, null s'il n'a pas joué. Appelé à chaque image : le calcul n'est fait qu'une fois par résultat.</summary>
        public static FunTitle Of(MatchResults results, int playerId)
        {
            if (!ReferenceEquals(results, _last))
            {
                _titles = Give(results);
                _last = results;
            }
            return _titles.TryGetValue(playerId, out var title) ? title : null;
        }

        public static Dictionary<int, FunTitle> Give(MatchResults results)
        {
            var candidates = new List<Candidate>();
            var players = results.Ranking;
            foreach (var p in players) Judge(p, results, candidates);
            JudgeRanking(results, candidates);

            var titles = new Dictionary<int, FunTitle>();
            var used = new HashSet<string>();
            foreach (var c in candidates.OrderByDescending(c => c.Merit).ThenBy(c => c.Player.PlayerId))
            {
                if (titles.ContainsKey(c.Player.PlayerId) || !used.Add(c.Rule)) continue;
                titles[c.Player.PlayerId] = new FunTitle(c.Text, c.Reason);
            }
            // Les autres reçoivent un titre gratuit, différent d'une map à l'autre.
            int next = results.MatchId * 5;
            foreach (var p in players)
                if (!titles.ContainsKey(p.PlayerId)) titles[p.PlayerId] = new FunTitle(Spare[next++ % Spare.Length], "");
            return titles;
        }

        // ---- Mérite individuel ----

        private static void Judge(RankedScore p, MatchResults results, List<Candidate> candidates)
        {
            var score = p.Score ?? new Score();
            // Une formule sur plusieurs, pour ne pas toujours lire la même.
            string Any(params string[] texts) => texts[results.MatchId % texts.Length];
            void Add(string rule, double merit, string text, string reason) =>
                candidates.Add(new Candidate { Player = p, Rule = rule, Merit = merit, Text = text, Reason = reason });
            int Count(params Judgement[] judgements) => judgements.Sum(j => score.Counts != null && (int)j < score.Counts.Length ? score.Counts[(int)j] : 0);

            string at = Math.Floor(score.Progress * 100).ToString(CultureInfo.InvariantCulture) + "%";
            // Une partie arrêtée par l'host déclare forfait ceux qui jouaient encore : ils n'ont pas fui.
            if (p.Status == PlayStatus.Forfeit && !results.Stopped)
                Add("left", 95, Any("Ragequit", "Had a train to catch", "Gone to buy milk"), "left at " + at);
            if (p.Status == PlayStatus.Failed)
            {
                if (score.Progress >= 0.9f) Add("close", 92 + score.Progress, Any("So close it hurts", "Choked at the finish line"), "out at " + at);
                else if (score.Progress <= 0.1f) Add("early-out", 91 - score.Progress, Any("Speedrun to the grave", "Blink and you miss it"), "out at " + at);
                else Add("out", 60 - score.Progress, Any("Crash test planet", "Gravity's favorite"), "out at " + at);
            }

            int x = Count(Judgement.XPerfect), perfects = x + Count(Judgement.PerfectMinus, Judgement.PerfectPlus);
            int misses = Count(Judgement.Miss), overloads = Count(Judgement.Overload);
            int early = Count(Judgement.PerfectMinus, Judgement.EarlyPerfect, Judgement.VeryEarly, Judgement.TooEarly);
            int late = Count(Judgement.PerfectPlus, Judgement.LatePerfect, Judgement.VeryLate, Judgement.TooLate);
            int hits = x + early + late, total = hits + misses + overloads;

            if (misses >= 5) Add("misses", 74 + Math.Min(10, misses / 10.0), Any("Miss collector", "Allergic to tiles", "Aims for the void"), misses + " misses");
            if (overloads >= 3) Add("overloads", 76 + Math.Min(10, overloads / 5.0), Any("Button masher", "Keyboard abuser"), overloads + " overloads");
            if (hits < MinHits) return;

            if (x == total) Add("robot", 99, Any("Not human", "Definitely a robot"), "100% X-Perfect");
            else if (perfects == total) Add("flawless", 88, "Flawless", "only Perfects");
            else if (x >= total * 0.6) Add("metronome", 68 + 15.0 * x / total, Any("Human metronome", "Swiss watch"), Percent((double)x / total) + " X-Perfect");

            int off = early + late;
            if (off >= MinHits / 2)
            {
                double share = (double)early / off;
                if (share >= 0.7) Add("early", 50 + 25 * share, Any("Always early", "Can't wait", "Lives in the future"), Percent(share) + " of off-beat hits are early");
                if (share <= 0.3) Add("late", 50 + 25 * (1 - share), Any("Fashionably late", "Running on dial-up", "Late to the party"), Percent(1 - share) + " of off-beat hits are late");
            }
            if (score.MaxCombo >= 50 && score.MaxCombo >= total * 0.5)
                Add("combo", 62 + 10.0 * score.MaxCombo / total, Any("Unbreakable", "Combo goblin"), "combo of " + score.MaxCombo);
            if (p.Status == PlayStatus.Finished && score.XAccuracy < 0.7f)
                Add("art", 64 - score.XAccuracy * 10, Any("Modern art", "Freestyle rhythm"), Percent(score.XAccuracy) + " X-Accuracy");
        }

        // ---- Mérite par rapport aux autres ----

        private static void JudgeRanking(MatchResults results, List<Candidate> candidates)
        {
            var finished = results.Ranking.Where(p => p.Status == PlayStatus.Finished && p.Score != null).ToList();
            if (finished.Count < 2) return;
            void Add(RankedScore p, string rule, double merit, string text, string reason) =>
                candidates.Add(new Candidate { Player = p, Rule = rule, Merit = merit, Text = text, Reason = reason });

            bool combo = results.Settings.WinCondition == WinCondition.MaxCombo;
            double Value(RankedScore p) => combo ? p.Score.MaxCombo : results.Settings.WinCondition == WinCondition.Accuracy ? p.Score.Accuracy : p.Score.XAccuracy;
            double first = Value(finished[0]), gap = Math.Round(first - Value(finished[1]), 6); // même précision que le classement
            // Arrondi vers le haut : un écart réel ne s'affiche jamais « 0.00% ».
            string by = combo ? gap.ToString("0", CultureInfo.InvariantCulture) + " combo" : (Math.Ceiling(gap * 10000 - 1e-6) / 100).ToString("0.00", CultureInfo.InvariantCulture) + "%";
            if (gap > 0 && (combo ? gap <= 3 : gap <= 0.001))
            {
                Add(finished[0], "photo", 86, "Photo finish", "ahead by " + by);
                Add(finished[1], "robbed", 85, "Robbed", by + " from the top");
            }
            else if (combo ? gap >= first / 2 && gap >= 20 : gap >= 0.05) Add(finished[0], "mercy", 84, "No mercy", "ahead by " + by);

            if (finished.Count < 3) return;
            Add(finished[finished.Count - 1], "last", 56, "Moral victory", "last, but with style");
            if (finished.Count % 2 == 1) Add(finished[finished.Count / 2], "average", 48, "Perfectly average", "right in the middle");
        }

        private static string Percent(double ratio) => Math.Round(ratio * 100).ToString(CultureInfo.InvariantCulture) + "%";
    }
}
