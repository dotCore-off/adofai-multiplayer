using TournoiDelom.Net;
using TournoiDelom.Protocol;

namespace TournoiDelom.Bot;

/// <summary>Faux joueur : se met prêt, puis simule une partie avec des frappes aléatoires.</summary>
public sealed class BotPlayer : IDisposable
{
    private readonly NetClient _net;
    private readonly Random _random;
    private readonly string _roomId, _password;
    private readonly double _skill;
    private readonly int _totalHits, _intervalMs;

    private string _reportedMap;
    private bool _readySent;
    private RoomSettings _settings;
    private Score _score;
    private List<HitInfo> _hits;
    private int _matchId, _hitCount;
    private double _xaccSum;
    private long _startAt = -1, _nextHit, _nextSend;

    public string Name { get; }
    public int Id { get; private set; }
    public bool IsClosed => _net.IsClosed;
    public string CloseReason => _net.CloseReason;
    public event Action<string> Log;

    private static long Now => Environment.TickCount64;

    public BotPlayer(string host, int port, string name, string roomId, string password, int songSeconds, int intervalMs, int seed)
    {
        Name = name;
        _roomId = roomId;
        _password = password;
        _intervalMs = intervalMs;
        _totalHits = Math.Max(1, songSeconds * 1000 / intervalMs);
        _random = new Random(seed);
        _skill = 0.6 + _random.NextDouble() * 0.38;
        _net = new NetClient(host, port, name);
    }

    public void Dispose() => _net.Dispose();

    public void Update()
    {
        while (_net.TryReceive(out var message)) Handle(message);
        if (_startAt >= 0 && Now >= _startAt) Play();
    }

    private void Handle(Message message)
    {
        switch (message)
        {
            case Welcome m:
                Id = m.PlayerId;
                _net.Send(new JoinRoom { RoomId = _roomId, Password = _password });
                break;
            case ServerError m: Log?.Invoke("Error: " + m.Text); break;
            case LeftRoom m: Log?.Invoke("Left the room. " + m.Reason); break;
            case RoomState m:
                var me = m.Room.Members.Find(x => x.Id == Id);
                if (m.Room.Map == null || me == null || m.Room.Phase != RoomPhase.Lobby || me.IsReady)
                {
                    _readySent = false;
                    if (m.Room.Map == null) _reportedMap = null; // la roulette peut redonner la même
                    break;
                }
                // Chaque message provoque un nouvel état de la room : on n'envoie rien deux fois.
                if (me.MapStatus != MapStatus.Ready)
                {
                    if (_reportedMap == m.Room.Map.Key) break;
                    _reportedMap = m.Room.Map.Key;
                    _readySent = false;
                    _net.Send(new ReportMap { MapKey = _reportedMap, Status = MapStatus.Ready, Progress = 1 });
                }
                else if (!_readySent)
                {
                    _readySent = true;
                    _net.Send(new SetReady { Ready = true });
                }
                break;
            case MatchLoad m when m.Players.Contains(Id):
                _matchId = m.MatchId;
                _settings = m.Settings;
                _net.Send(new LevelLoaded { MatchId = _matchId });
                break;
            case MatchGo m when m.MatchId == _matchId:
                _startAt = Now + m.DelayMs;
                _score = new Score { Accuracy = 1, XAccuracy = 1 };
                _hits = new List<HitInfo>();
                _hitCount = 0;
                _xaccSum = 0;
                _nextHit = _nextSend = _startAt;
                break;
            case MatchResults:
            case MatchCancelled:
                _startAt = -1;
                break;
        }
    }

    private void Play()
    {
        while (Now >= _nextHit && _hitCount < _totalHits)
        {
            _nextHit += _intervalMs;
            AddHit();
            if (!_settings.NoFail && _random.NextDouble() < 0.004)
            {
                End(PlayStatus.Failed);
                return;
            }
        }
        if (_hitCount >= _totalHits)
        {
            End(PlayStatus.Finished);
            return;
        }
        if (Now < _nextSend) return;
        _nextSend = Now + 100;
        _net.Send(new ScoreUpdate { MatchId = _matchId, Score = Snapshot(), Hits = _hits });
        _hits = new List<HitInfo>();
    }

    private void End(PlayStatus status)
    {
        _startAt = -1;
        _net.Send(new PlayEnded { MatchId = _matchId, Status = status, Score = Snapshot() });
    }

    /// <summary>Copie : l'envoi se fait sur un autre thread pendant que la partie continue.</summary>
    private Score Snapshot() => new()
    {
        Progress = _score.Progress,
        Accuracy = _score.Accuracy,
        XAccuracy = _score.XAccuracy,
        Combo = _score.Combo,
        MaxCombo = _score.MaxCombo,
        Counts = (int[])_score.Counts.Clone()
    };

    private int Count(params Judgement[] judgements) => judgements.Sum(j => _score.Counts[(int)j]);

    private void AddHit()
    {
        double ms = (_random.NextDouble() + _random.NextDouble() - 1) * 90 * (1.4 - _skill);
        double abs = Math.Abs(ms);
        bool early = ms < 0;
        var (judgement, weight) =
            abs < 12 ? (Judgement.XPerfect, 1.0) :
            abs < 25 ? (early ? Judgement.PerfectMinus : Judgement.PerfectPlus, 1.0) :
            abs < 38 ? (early ? Judgement.EarlyPerfect : Judgement.LatePerfect, 0.75) :
            abs < 55 ? (early ? Judgement.VeryEarly : Judgement.VeryLate, 0.4) : (Judgement.Miss, 0.0);

        _hitCount++;
        _xaccSum += weight;
        _hits.Add(new HitInfo { J = judgement, Ms = (float)Math.Round(ms, 1), F = _hitCount - 1, L = true });
        _score.Counts[(int)judgement]++;
        _score.Combo = JudgementRules.KeepsCombo(judgement) ? _score.Combo + 1 : 0;
        _score.MaxCombo = Math.Max(_score.MaxCombo, _score.Combo);
        _score.Progress = (float)_hitCount / _totalHits;
        _score.XAccuracy = (float)(_xaccSum / _hitCount);
        int perfect = Count(Judgement.XPerfect, Judgement.PerfectMinus, Judgement.PerfectPlus);
        int good = perfect + Count(Judgement.EarlyPerfect, Judgement.LatePerfect);
        _score.Accuracy = (float)good / _hitCount + 0.0001f * perfect;
    }
}
