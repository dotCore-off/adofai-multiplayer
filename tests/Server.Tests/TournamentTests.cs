using TournoiDelom.Protocol;
using TournoiDelom.Server;

namespace TournoiDelom.Tests;

/// <summary>Équipes, points de rencontre et clients tournoi.</summary>
public sealed class TournamentTests
{
    private readonly Fixture _f = new();

    private static PlayEnded End(int match, PlayStatus status, float xacc, int combo = 10, float progress = 1) => new()
    {
        MatchId = match, Status = status,
        Score = new Score { Progress = progress, Accuracy = xacc, XAccuracy = xacc, MaxCombo = combo }
    };

    private (Client Host, Client Guest, Client Stream) Room(RoomSettings settings = null)
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { MaxPlayers = 2, Settings = settings ?? new RoomSettings { Teams = true, BestOf = 3 } });
        var guest = _f.Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id });
        var stream = _f.Connect("Stream").Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true });
        return (host, guest, stream);
    }

    private static void HasMap(Client c, MapStatus status = MapStatus.Ready) =>
        c.Do(new ReportMap { MapKey = c.Room.Map.Key, Status = status, Progress = 1 });

    private int Load(Client host, Client guest, Client stream)
    {
        host.Do(new SetMap { Map = Fixture.Map });
        HasMap(stream);
        foreach (var c in new[] { host, guest })
        {
            HasMap(c);
            c.Do(new SetReady { Ready = true });
        }
        _f.Advance(Server.Room.StartCountdownMs + 200);
        return host.Last<MatchLoad>().MatchId;
    }

    private int Start(Client host, Client guest, Client stream)
    {
        int id = Load(host, guest, stream);
        foreach (var c in new[] { host, guest, stream }) c.Do(new LevelLoaded { MatchId = id });
        return id;
    }

    [Fact]
    public void Client_tournoi_hors_effectif_et_jamais_host()
    {
        var (host, guest, stream) = Room();
        Assert.True(stream.Me.IsTournament);
        Assert.True(stream.Me.IsSpectator);
        Assert.Equal(Team.None, stream.Me.Team);
        host.Do(new ListRooms());
        Assert.Equal(2, host.Last<RoomList>().Rooms[0].Players);

        host.Do(new LeaveRoom());
        Assert.True(guest.Me.IsHost);
        guest.Do(new LeaveRoom());
        Assert.Null(stream.Room.Members.Find(m => m.IsHost));

        var late = _f.Connect("Carl").Do(new JoinRoom { RoomId = stream.Room.Id });
        Assert.True(late.Me.IsHost);
    }

    [Fact]
    public void Client_tournoi_a_besoin_du_mot_de_passe_et_leur_nombre_est_limite()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { IsPrivate = true, Password = "pw" });
        Assert.Contains("password", _f.Connect("X1").Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true }).Last<ServerError>().Text);
        for (int i = 0; i < ProtocolInfo.MaxTournamentClients; i++)
            Assert.Null(_f.Connect("T" + i).Do(new JoinRoom { RoomId = host.Room.Id, Password = "pw", Tournament = true }).Last<ServerError>());
        Assert.NotNull(_f.Connect("T9").Do(new JoinRoom { RoomId = host.Room.Id, Password = "pw", Tournament = true }).Last<ServerError>());
    }

    [Fact]
    public void Le_depart_attend_le_client_tournoi()
    {
        var (host, guest, stream) = Room();
        int id = Load(host, guest, stream);
        host.Do(new LevelLoaded { MatchId = id });
        guest.Do(new LevelLoaded { MatchId = id });
        _f.Advance(5000);
        Assert.Null(guest.Last<MatchGo>());
        stream.Do(new LevelLoaded { MatchId = id });
        Assert.NotNull(guest.Last<MatchGo>());
        Assert.NotNull(stream.Last<MatchGo>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Un_client_tournoi_bloque_ou_parti_n_empeche_pas_le_depart(bool disconnects)
    {
        var (host, guest, stream) = Room();
        int id = Load(host, guest, stream);
        host.Do(new LevelLoaded { MatchId = id });
        guest.Do(new LevelLoaded { MatchId = id });
        if (disconnects) _f.Hub.Disconnect(stream.Id, _f.Now);
        else
        {
            for (int i = 0; i < Server.Room.WatchersTimeoutMs; i += 5000)
            {
                foreach (var c in new[] { host, guest, stream }) c.Do(new Pong { Stamp = _f.Now });
                _f.Advance(5000);
            }
            _f.Advance(200);
        }
        Assert.NotNull(guest.Last<MatchGo>());
    }

    [Fact]
    public void Pas_de_lancement_tant_que_le_client_tournoi_telecharge_la_map()
    {
        var (host, guest, stream) = Room();
        host.Do(new SetMap { Map = Fixture.Map });
        HasMap(stream, MapStatus.Downloading);
        foreach (var c in new[] { host, guest })
        {
            HasMap(c);
            c.Do(new SetReady { Ready = true });
        }
        Assert.Null(host.Room.StartsInMs);
        HasMap(stream);
        Assert.NotNull(host.Room.StartsInMs);
    }

    [Fact]
    public void Equipes_equilibrees_puis_modifiables_par_soi_ou_par_l_host()
    {
        var (host, guest, _) = Room();
        Assert.Equal((Team.Red, Team.Blue), (host.Me.Team, guest.Me.Team));
        guest.Do(new SetTeam { PlayerId = host.Id, Team = Team.Blue });
        Assert.Equal(Team.Red, host.Me.Team);
        Assert.NotNull(guest.Last<ServerError>());
        guest.Do(new SetTeam { PlayerId = guest.Id, Team = Team.Red });
        Assert.Equal(Team.Red, guest.Me.Team);
        host.Do(new SetTeam { PlayerId = guest.Id, Team = Team.Blue });
        Assert.Equal(Team.Blue, guest.Me.Team);
        host.Do(new SetTeam { PlayerId = guest.Id, Team = (Team)9 });
        Assert.Equal(Team.Blue, guest.Me.Team);
    }

    [Fact]
    public void Chaque_map_gagnee_rapporte_un_point_jusqu_a_la_victoire_puis_la_rencontre_recommence()
    {
        var (host, guest, stream) = Room();
        for (int map = 1; map <= 3; map++)
        {
            int id = Start(host, guest, stream);
            host.Do(End(id, PlayStatus.Finished, .9f));
            guest.Do(End(id, PlayStatus.Finished, .95f));
            var results = stream.Last<MatchResults>();
            Assert.Equal(Team.Blue, results.Winner);
            Assert.Equal((.9, .95), (Math.Round(results.RedScore, 4), Math.Round(results.BlueScore, 4)));
            Assert.Equal("Bob", results.Ranking.Single(r => r.IsWinner).Name);
            int points = map == 2 ? 2 : 1; // 3 maps : 2 points suffisent, la troisième ouvre une nouvelle rencontre
            Assert.Equal((0, points), (stream.Room.Red.Points, stream.Room.Blue.Points));
            Assert.Equal((0, points, map == 2), (results.RedPoints, results.BluePoints, results.IsFinal));
        }
    }

    [Fact]
    public void Egalite_ou_equipe_vide_sans_point()
    {
        var (host, guest, stream) = Room();
        int id = Start(host, guest, stream);
        host.Do(End(id, PlayStatus.Finished, .9f));
        guest.Do(End(id, PlayStatus.Finished, .9f));
        Assert.Equal(Team.None, stream.Last<MatchResults>().Winner);
        Assert.DoesNotContain(stream.Last<MatchResults>().Ranking, r => r.IsWinner);

        guest.Do(new SetTeam { PlayerId = guest.Id, Team = Team.Red });
        id = Start(host, guest, stream);
        host.Do(End(id, PlayStatus.Finished, .9f));
        guest.Do(End(id, PlayStatus.Finished, .8f));
        Assert.Equal(Team.None, stream.Last<MatchResults>().Winner);
        Assert.Equal((0, 0), (stream.Room.Red.Points, stream.Room.Blue.Points));
    }

    [Fact]
    public void Partie_arretee_par_l_host_sans_point()
    {
        var (host, guest, stream) = Room();
        int id = Start(host, guest, stream);
        guest.Do(End(id, PlayStatus.Finished, .9f));
        host.Do(new StopMatch());
        var results = stream.Last<MatchResults>();
        Assert.True(results.Stopped);
        Assert.Equal(Team.None, results.Winner);
        Assert.Equal((0, 0), (stream.Room.Red.Points, stream.Room.Blue.Points));
    }

    [Fact]
    public void Sans_equipes_le_classement_reste_individuel()
    {
        var (host, guest, stream) = Room(new RoomSettings());
        int id = Start(host, guest, stream);
        host.Do(End(id, PlayStatus.Finished, .9f));
        guest.Do(End(id, PlayStatus.Finished, .8f));
        var results = stream.Last<MatchResults>();
        Assert.Equal(Team.None, results.Winner);
        Assert.Equal("Alice", results.Ranking.Single(r => r.IsWinner).Name);
        Assert.All(results.Ranking, r => Assert.Equal(Team.None, r.Team));
    }

    [Fact]
    public void Nom_et_points_modifiables_par_l_host_seulement()
    {
        var (host, guest, stream) = Room();
        guest.Do(new SetTeamInfo { Team = Team.Red, Name = "Hack", Points = 2 });
        stream.Do(new SetTeamInfo { Team = Team.Red, Name = "Hack", Points = 2 });
        Assert.Equal(("Team Red", 0), (host.Room.Red.Name, host.Room.Red.Points));
        host.Do(new SetTeamInfo { Team = Team.Red, Name = " <b>France ", Points = 99 });
        Assert.Equal(("bFrance", 2), (stream.Room.Red.Name, stream.Room.Red.Points));
        host.Do(new SetSettings { Settings = new RoomSettings { Teams = true, BestOf = 1 } });
        Assert.Equal(1, stream.Room.Red.Points);
        host.Do(new SetSettings { Settings = new RoomSettings { Teams = true, BestOf = 4 } });
        Assert.Equal(5, stream.Room.Settings.BestOf); // toujours impair
    }

    [Fact]
    public void Score_d_equipe_selon_le_critere()
    {
        static PlayerScore P(Team team, PlayStatus status, float acc, int combo, float progress = 1) => new()
        {
            Team = team, Status = status,
            Score = new Score { Accuracy = acc, XAccuracy = acc, MaxCombo = combo, Progress = progress }
        };
        PlayerScore[] players =
        [
            P(Team.Red, PlayStatus.Finished, .9f, 100), P(Team.Red, PlayStatus.Failed, .8f, 50, .5f),
            P(Team.Blue, PlayStatus.Finished, .9f, 120), P(Team.Blue, PlayStatus.Forfeit, 1f, 500)
        ];
        Assert.Equal(150, TeamRules.Score(players, Team.Red, WinCondition.MaxCombo));
        Assert.Equal(120, TeamRules.Score(players, Team.Blue, WinCondition.MaxCombo));
        Assert.Equal(.65, TeamRules.Score(players, Team.Red, WinCondition.XAccuracy), 4);
        Assert.Equal(.45, TeamRules.Score(players, Team.Blue, WinCondition.Accuracy), 4);
    }
}
