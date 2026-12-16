using TournoiDelom.Protocol;
using TournoiDelom.Server;

namespace TournoiDelom.Tests;

/// <summary>Hub piloté par une horloge manuelle et des clients factices.</summary>
public sealed class Fixture
{
    public readonly Hub Hub = new();
    public long Now = 1000;

    public Client Connect(string name, bool hello = true)
    {
        var c = new Client(this);
        c.Id = Hub.Connect(c, Now);
        if (hello) c.Do(new Hello { Protocol = ProtocolInfo.Version, Name = name });
        return c;
    }

    public void Advance(int ms)
    {
        for (long end = Now + ms; Now < end;)
        {
            Now += 100;
            Hub.Tick(Now);
        }
    }

    public static readonly MapInfo Map = new() { Kind = MapKind.Custom, Id = "123", Title = "Song", Hash = new string('a', 64), WorkshopId = 123 };
}

public sealed class Client(Fixture fixture) : IPeer
{
    public int Id;
    public bool Closed;
    public readonly List<Message> Received = new();

    // Passe par l'encodage réel : fige l'état au moment de l'envoi, comme sur le réseau.
    public void Send(Message message)
    {
        var decoded = Wire.Decode(Wire.Encode(message)[4..]);
        if (decoded is not Ping) Received.Add(decoded);
    }

    public void Close() => Closed = true;

    public Client Do(Message message)
    {
        fixture.Hub.Receive(Id, message, fixture.Now);
        return this;
    }

    public T Last<T>() where T : Message => Received.OfType<T>().LastOrDefault();
    public RoomInfo Room => Last<RoomState>().Room;
    public MemberInfo Me => Room.Members.Single(m => m.Id == Id);
    public Client GetReady() => Do(new ReportMap { MapKey = Room.Map.Key, Status = MapStatus.Ready }).Do(new SetReady { Ready = true });
}

public class HubTests
{
    private readonly Fixture _f = new();

    private (Client Host, Client Guest) Pair(RoomSettings settings = null)
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { Name = "Test", MaxPlayers = 4, Settings = settings });
        var guest = _f.Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id });
        return (host, guest);
    }

    private int StartLoading(Client host, params Client[] players)
    {
        host.Do(new SetMap { Map = Fixture.Map });
        foreach (var p in players) p.GetReady();
        _f.Advance(Room.StartCountdownMs + 200);
        return players[0].Last<MatchLoad>().MatchId;
    }

    private int StartMatch(Client host, params Client[] players)
    {
        int id = StartLoading(host, players);
        foreach (var p in players) p.Do(new LevelLoaded { MatchId = id });
        return id;
    }

    private static Score S(float acc = 1, float xacc = 1, int combo = 0, float progress = 1) =>
        new() { Accuracy = acc, XAccuracy = xacc, MaxCombo = combo, Progress = progress };

    private static PlayEnded Finished(int id, Score score) => new() { MatchId = id, Status = PlayStatus.Finished, Score = score };

    [Theory]
    [InlineData("A")]
    [InlineData("   ")]
    [InlineData("<>")]
    public void Pseudo_invalide_refuse(string name)
    {
        var c = _f.Connect(name);
        Assert.True(c.Last<ServerError>().Fatal);
        Assert.True(c.Closed);
    }

    [Fact]
    public void Pseudo_sans_balises_et_tronque()
    {
        Assert.Equal("bEve/b", _f.Connect("<b>Eve</b>").Last<Welcome>().Name);
        Assert.Equal(ProtocolInfo.NameMaxLength, _f.Connect(new string('x', 50)).Last<Welcome>().Name.Length);
    }

    [Fact]
    public void Mauvais_protocole_refuse()
    {
        var c = _f.Connect(null, hello: false).Do(new Hello { Protocol = 999, Name = "Alice" });
        Assert.True(c.Last<ServerError>().Fatal);
    }

    [Fact]
    public void Message_avant_identification_refuse()
    {
        var c = _f.Connect(null, hello: false).Do(new ListRooms());
        Assert.True(c.Closed);
        Assert.Null(c.Last<RoomList>());
    }

    [Fact]
    public void Room_publique_listee_et_rejoignable()
    {
        var (host, guest) = Pair();
        guest.Do(new ListRooms());
        var summary = Assert.Single(guest.Last<RoomList>().Rooms);
        Assert.False(summary.IsPrivate);
        Assert.Equal("Alice", summary.HostName);
        Assert.Equal(2, host.Room.Members.Count);
        Assert.True(host.Me.IsHost);
        Assert.False(guest.Me.IsHost);
    }

    [Fact]
    public void Room_privee_exige_le_mot_de_passe()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { IsPrivate = true, Password = "secret", MaxPlayers = 4 });
        var guest = _f.Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id, Password = "faux" });
        Assert.Contains("Wrong password", guest.Last<ServerError>().Text);
        Assert.Null(guest.Last<RoomState>());

        // Anti force brute : même le bon mot de passe attend la fin du délai.
        guest.Do(new JoinRoom { RoomId = host.Room.Id, Password = "secret" });
        Assert.Null(guest.Last<RoomState>());
        _f.Advance(2000);
        guest.Do(new JoinRoom { RoomId = host.Room.Id, Password = "secret" });
        Assert.Equal(2, guest.Room.Members.Count);
    }

    [Fact]
    public void Room_privee_sans_mot_de_passe_refusee()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { IsPrivate = true, Password = "" });
        Assert.NotNull(host.Last<ServerError>());
        Assert.Equal(0, _f.Hub.RoomCount);
    }

    [Fact]
    public void Room_pleine_refusee()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { MaxPlayers = 2 });
        _f.Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id });
        var third = _f.Connect("Carl").Do(new JoinRoom { RoomId = host.Room.Id });
        Assert.Contains("full", third.Last<ServerError>().Text);
    }

    [Fact]
    public void Homonymes_distingues()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { MaxPlayers = 4 });
        var other = _f.Connect("alice").Do(new JoinRoom { RoomId = host.Room.Id });
        Assert.Equal("alice (2)", other.Me.Name);
    }

    [Fact]
    public void Seul_l_host_change_map_et_parametres()
    {
        var (host, guest) = Pair();
        guest.Do(new SetMap { Map = Fixture.Map });
        guest.Do(new SetSettings { Settings = new RoomSettings { Speed = 2 } });
        guest.Do(new SetSpectator { Spectator = true });
        Assert.Equal(3, guest.Received.OfType<ServerError>().Count());
        Assert.Null(host.Room.Map);

        host.Do(new SetMap { Map = Fixture.Map });
        host.Do(new SetSettings { Settings = new RoomSettings { Speed = 9, NoFail = false } });
        Assert.Equal("Song", guest.Room.Map.Title);
        Assert.Equal(ProtocolInfo.MaxSpeed, guest.Room.Settings.Speed);
        Assert.False(guest.Room.Settings.NoFail);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("C:evil")]
    [InlineData("a\\b")]
    [InlineData("")]
    public void Identifiant_de_map_dangereux_refuse(string id)
    {
        var (host, _) = Pair();
        host.Do(new SetMap { Map = new MapInfo { Kind = MapKind.Custom, Id = id, Hash = new string('a', 64) } });
        Assert.Null(host.Room.Map);
    }

    [Fact]
    public void Impossible_d_etre_pret_sans_la_map()
    {
        var (host, guest) = Pair();
        guest.Do(new SetReady { Ready = true });
        Assert.False(guest.Me.IsReady);
        host.Do(new SetMap { Map = Fixture.Map });
        guest.Do(new ReportMap { MapKey = guest.Room.Map.Key, Status = MapStatus.Downloading, Progress = .5f });
        guest.Do(new SetReady { Ready = true });
        Assert.False(guest.Me.IsReady);
        guest.GetReady();
        Assert.True(guest.Me.IsReady);
    }

    [Fact]
    public void Lancement_seulement_quand_tous_sont_prets()
    {
        var (host, guest) = Pair();
        host.Do(new SetMap { Map = Fixture.Map });
        guest.GetReady();
        _f.Advance(5000);
        Assert.Null(guest.Last<MatchLoad>());

        host.GetReady();
        Assert.NotNull(guest.Room.StartsInMs);
        _f.Advance(1000);
        guest.Do(new SetReady { Ready = false });
        Assert.Null(host.Room.StartsInMs);
        _f.Advance(5000);
        Assert.Null(guest.Last<MatchLoad>());

        guest.Do(new SetReady { Ready = true });
        _f.Advance(Room.StartCountdownMs + 200);
        Assert.Equal(2, guest.Last<MatchLoad>().Players.Count);
    }

    [Fact]
    public void Changer_de_map_annule_les_prets()
    {
        var (host, guest) = Pair();
        host.Do(new SetMap { Map = Fixture.Map });
        host.GetReady();
        guest.GetReady();
        host.Do(new SetMap { Map = new MapInfo { Kind = MapKind.Official, Id = "1-X", Title = "1-X" } });
        Assert.All(host.Room.Members, m => Assert.False(m.IsReady));
        Assert.Equal(MapStatus.Unknown, guest.Me.MapStatus);
        Assert.Null(host.Room.StartsInMs);
    }

    [Fact]
    public void Depart_commun_une_fois_tous_charges()
    {
        var (host, guest) = Pair();
        int id = StartLoading(host, host, guest);
        host.Do(new LevelLoaded { MatchId = id });
        Assert.Null(host.Last<MatchGo>());
        guest.Do(new LevelLoaded { MatchId = id });
        Assert.NotNull(host.Last<MatchGo>());
        Assert.NotNull(guest.Last<MatchGo>());
    }

    [Fact]
    public void Depart_avance_pour_les_joueurs_a_forte_latence()
    {
        var (host, guest) = Pair();
        guest.Do(new Pong { Stamp = _f.Now - 200 });
        StartMatch(host, host, guest);
        Assert.Equal(Room.GoDelayMs, host.Last<MatchGo>().DelayMs);
        Assert.Equal(Room.GoDelayMs - 100, guest.Last<MatchGo>().DelayMs);
    }

    [Fact]
    public void Joueur_bloque_au_chargement_declare_forfait()
    {
        var (host, guest) = Pair();
        int id = StartLoading(host, host, guest);
        host.Do(new LevelLoaded { MatchId = id });
        for (int i = 0; i <= Room.LoadTimeoutMs; i += 10_000) // les deux restent connectés
        {
            host.Do(new Pong { Stamp = _f.Now });
            guest.Do(new Pong { Stamp = _f.Now });
            _f.Advance(10_000);
        }
        Assert.NotNull(host.Last<MatchGo>());
        host.Do(Finished(id, S()));
        Assert.Equal(PlayStatus.Forfeit, host.Last<MatchResults>().Ranking.Single(r => r.PlayerId == guest.Id).Status);
    }

    [Fact]
    public void Partie_annulee_si_personne_ne_charge()
    {
        var (host, guest) = Pair();
        int id = StartLoading(host, host, guest);
        host.Do(new PlayEnded { MatchId = id, Status = PlayStatus.Forfeit });
        guest.Do(new PlayEnded { MatchId = id, Status = PlayStatus.Finished, Score = S() }); // triche : fini avant le départ
        Assert.NotNull(host.Last<MatchCancelled>());
        Assert.Null(host.Last<MatchResults>());
        Assert.Equal(RoomPhase.Lobby, host.Room.Phase);
    }

    [Fact]
    public void Host_spectateur_recoit_les_scores_sans_jouer()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        int id = StartMatch(host, guest);
        Assert.DoesNotContain(host.Id, host.Last<MatchLoad>().Players);

        var score = S(acc: .97f, xacc: .95f, combo: 12, progress: .4f);
        score.Combo = 7;
        guest.Received.Clear();
        guest.Do(new ScoreUpdate
        {
            MatchId = id,
            Score = score,
            Hits = [new HitInfo { J = Judgement.XPerfect, Ms = 3.5f }, new HitInfo { J = Judgement.VeryLate, Ms = 48 }]
        });
        _f.Advance(100);

        var seen = Assert.Single(host.Last<Scoreboard>().Scores);
        Assert.Equal("Bob", seen.Name);
        Assert.Equal(7, seen.Score.Combo);
        Assert.Equal(.95f, seen.Score.XAccuracy);
        Assert.Equal([3.5f, 48f], seen.NewHits.Select(h => h.Ms));
        Assert.Null(guest.Last<Scoreboard>()); // un joueur en train de jouer n'en reçoit pas

        _f.Advance(100);
        Assert.Null(host.Last<Scoreboard>().Scores[0].NewHits); // chaque frappe n'est envoyée qu'une fois

        guest.Do(Finished(id, score));
        Assert.True(Assert.Single(host.Last<MatchResults>().Ranking).IsWinner);
    }

    [Fact]
    public void Resultats_quand_tous_ont_fini_puis_retour_au_lobby()
    {
        var (host, guest) = Pair(new RoomSettings { WinCondition = WinCondition.XAccuracy });
        int id = StartMatch(host, host, guest);
        host.Do(Finished(id, S(xacc: .9f, combo: 100)));
        Assert.Null(host.Last<MatchResults>());
        guest.Do(Finished(id, S(xacc: .95f, combo: 5)));

        var ranking = host.Last<MatchResults>().Ranking;
        Assert.Equal(["Bob", "Alice"], ranking.Select(r => r.Name));
        Assert.True(ranking[0].IsWinner);
        Assert.False(ranking[1].IsWinner);
        Assert.Equal(RoomPhase.Lobby, host.Room.Phase);
        Assert.False(host.Me.IsReady);

        Assert.Equal(id + 1, StartMatch(host, host, guest)); // une deuxième partie repart proprement
    }

    [Fact]
    public void Deconnexion_en_jeu_vaut_forfait_et_transmet_l_host()
    {
        var (host, guest) = Pair();
        int id = StartMatch(host, host, guest);
        _f.Hub.Disconnect(host.Id, _f.Now);
        Assert.True(guest.Me.IsHost);
        guest.Do(Finished(id, S(xacc: .1f)));
        var r = guest.Last<MatchResults>().Ranking;
        Assert.Equal("Bob", r[0].Name);
        Assert.True(r[0].IsWinner);
        Assert.Equal(PlayStatus.Forfeit, r[1].Status);
    }

    [Fact]
    public void Host_peut_arreter_la_partie()
    {
        var (host, guest) = Pair();
        int id = StartMatch(host, host, guest);
        host.Do(Finished(id, S()));
        guest.Do(new StopMatch());
        Assert.Null(host.Last<MatchResults>());
        host.Do(new StopMatch());
        Assert.Equal("Alice", host.Last<MatchResults>().Ranking.Single(r => r.IsWinner).Name);
    }

    [Fact]
    public void Chat_diffuse_a_toute_la_room_et_seulement_a_elle()
    {
        var (host, guest) = Pair();
        var outsider = _f.Connect("Eve");
        guest.Do(new SendChat { Text = "  gl hf <3\n " });
        foreach (var c in new[] { host, guest })
        {
            var m = c.Last<ChatMessage>();
            Assert.Equal((guest.Id, "Bob", "gl hf <3"), (m.PlayerId, m.Name, m.Text));
        }
        Assert.Null(outsider.Last<ChatMessage>());
        outsider.Do(new SendChat { Text = "hello?" });
        Assert.NotNull(outsider.Last<ServerError>());
    }

    [Fact]
    public void Chat_vide_ignore_tronque_et_limite_en_debit()
    {
        var (host, guest) = Pair();
        int Count() => host.Received.OfType<ChatMessage>().Count(m => m.PlayerId == guest.Id);
        guest.Do(new SendChat { Text = " \t " }).Do(new SendChat());
        Assert.Equal(0, Count());
        for (int i = 0; i < 20; i++) guest.Do(new SendChat { Text = new string('a', 5000) });
        Assert.Equal(5, Count());
        Assert.Equal(ProtocolInfo.ChatMaxLength, host.Last<ChatMessage>().Text.Length);
        Assert.Contains("too fast", guest.Last<ServerError>().Text);
        _f.Advance(1100);
        guest.Do(new SendChat { Text = "ok" });
        Assert.Equal(6, Count());
    }

    [Fact]
    public void Emote_d_un_spectateur_diffusee_a_la_room()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        var view = _f.Connect("View");
        view.Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true });
        view.Do(new SendEmote { PlayerId = guest.Id, Emote = Emote.Tomato });
        foreach (var c in new[] { host, guest, view })
            Assert.Equal((guest.Id, Emote.Tomato), (c.Last<EmoteMessage>().PlayerId, c.Last<EmoteMessage>().Emote));
        host.Do(new SendEmote { PlayerId = guest.Id, Emote = Emote.Clown });
        Assert.Equal(Emote.Clown, guest.Last<EmoteMessage>().Emote);
    }

    [Fact]
    public void Emote_refusee_aux_joueurs_ignoree_si_invalide_et_limitee_en_debit()
    {
        var (host, guest) = Pair();
        int Count() => host.Received.OfType<EmoteMessage>().Count();
        guest.Do(new SendEmote { PlayerId = host.Id, Emote = Emote.Salt });
        Assert.Contains("spectators", guest.Last<ServerError>().Text);
        host.Do(new SetSpectator { Spectator = true });
        host.Do(new SendEmote { PlayerId = host.Id }).Do(new SendEmote { PlayerId = 999 }).Do(new SendEmote { PlayerId = guest.Id, Emote = (Emote)99 });
        Assert.Equal(0, Count());
        for (int i = 0; i < 20; i++) host.Do(new SendEmote { PlayerId = guest.Id });
        Assert.Equal(6, Count());
        _f.Advance(600);
        host.Do(new SendEmote { PlayerId = guest.Id });
        Assert.Equal(7, Count());
    }

    [Fact]
    public void Arrivees_departs_et_changement_d_host_annonces()
    {
        var (host, guest) = Pair();
        Assert.Equal("Bob joined the room.", host.Last<ChatMessage>().Text);
        host.Do(new LeaveRoom());
        Assert.Equal(["Alice left the room.", "Bob is now the host."], guest.Received.OfType<ChatMessage>().Select(m => m.Text));
        Assert.All(guest.Received.OfType<ChatMessage>(), m => Assert.Equal(0, m.PlayerId));
    }

    [Fact]
    public void Frappes_transmises_au_spectateur_avec_leur_tuile()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        int id = StartMatch(host, guest);
        guest.Do(new ScoreUpdate
        {
            MatchId = id, Score = S(),
            Hits = [new HitInfo { J = Judgement.TooEarly, Ms = -80, F = 7 }, new HitInfo { J = Judgement.XPerfect, Ms = 1, F = 7, L = true },
                new HitInfo { J = Judgement.XPerfect, F = -1 }]
        });
        _f.Advance(100);
        var hits = host.Received.OfType<Scoreboard>().SelectMany(b => b.Scores).Where(p => p.NewHits != null).SelectMany(p => p.NewHits);
        Assert.Equal([(7, false), (7, true)], hits.Select(h => (h.F, h.L)));
    }

    [Fact]
    public void Exclusion()
    {
        var (host, guest) = Pair();
        host.Do(new KickPlayer { PlayerId = guest.Id });
        Assert.NotNull(guest.Last<LeftRoom>().Reason);
        Assert.Single(host.Room.Members);
        guest.Do(new JoinRoom { RoomId = host.Room.Id });
        Assert.Single(host.Room.Members);
    }

    [Fact]
    public void Roll_tire_par_le_serveur()
    {
        var (host, guest) = Pair();
        var values = new HashSet<int>();
        for (int i = 0; i < 40; i++)
        {
            _f.Now += 1000;
            guest.Do(new SendChat { Text = i == 0 ? "!ROLL 5 - 7" : "!roll 5 7" });
            var message = host.Last<ChatMessage>();
            Assert.Equal(0, message.PlayerId); // une annonce du serveur : personne ne peut l'imiter
            Assert.Equal(message.Text, guest.Last<ChatMessage>().Text);
            var match = System.Text.RegularExpressions.Regex.Match(message.Text, @"^:dice: Bob rolled (\d+) \(5 to 7\)$");
            Assert.True(match.Success, message.Text);
            values.Add(int.Parse(match.Groups[1].Value));
        }
        Assert.Equal(new[] { 5, 6, 7 }, values.Order());
    }

    [Fact]
    public void Roll_mal_ecrit_n_est_signale_qu_a_son_auteur()
    {
        var (host, guest) = Pair();
        int messages = host.Received.OfType<ChatMessage>().Count(), errors = host.Received.OfType<ServerError>().Count();
        guest.Do(new SendChat { Text = "!roll abc" });
        Assert.Contains("!roll 20", guest.Last<ServerError>().Text);
        Assert.Equal(messages, host.Received.OfType<ChatMessage>().Count());
        Assert.Equal(errors, host.Received.OfType<ServerError>().Count());
    }

    [Fact]
    public void Nouvel_host()
    {
        var (host, guest) = Pair();
        Assert.True(host.Last<Welcome>().CanSetHost);
        guest.Do(new SetHost { PlayerId = guest.Id });
        Assert.NotNull(guest.Last<ServerError>());
        Assert.True(host.Me.IsHost);

        host.Do(new SetHost { PlayerId = guest.Id });
        Assert.False(host.Me.IsHost);
        Assert.True(guest.Me.IsHost);
        Assert.Equal("Bob is now the host.", host.Last<ChatMessage>().Text);

        // Les droits ont suivi.
        host.Do(new KickPlayer { PlayerId = guest.Id });
        Assert.Equal("Only the host can do that.", host.Last<ServerError>().Text);
        guest.Do(new SetMap { Map = Fixture.Map });
        Assert.Equal("Song", host.Room.Map.Title);
    }

    [Fact]
    public void Nouvel_host_refuse()
    {
        var (host, guest) = Pair();
        var view = _f.Connect("View").Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true });
        foreach (int id in new[] { view.Id, host.Id, 999 })
        {
            int errors = host.Received.OfType<ServerError>().Count();
            host.Do(new SetHost { PlayerId = id });
            Assert.Equal(errors + 1, host.Received.OfType<ServerError>().Count());
            Assert.True(host.Me.IsHost);
        }
    }

    [Fact]
    public void Ancien_host_spectateur_peut_revenir_jouer()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true }).Do(new SetHost { PlayerId = guest.Id });
        Assert.True(host.Me.IsSpectator);
        host.Do(new SetSpectator { Spectator = false });
        Assert.False(host.Me.IsSpectator);
        host.Do(new SetSpectator { Spectator = true });
        Assert.False(host.Me.IsSpectator); // réservé à l'host

        var view = _f.Connect("View").Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true });
        view.Do(new SetSpectator { Spectator = false });
        Assert.True(view.Me.IsSpectator);
    }

    [Fact]
    public void Nouvel_host_pendant_une_partie()
    {
        var (host, guest) = Pair();
        StartMatch(host, host, guest);
        host.Do(new SetHost { PlayerId = guest.Id });
        Assert.True(guest.Me.IsHost);
        guest.Do(new StopMatch());
        Assert.True(host.Last<MatchResults>().Stopped);
    }

    [Fact]
    public void Room_vide_supprimee()
    {
        var (host, guest) = Pair();
        host.Do(new LeaveRoom());
        Assert.Equal(1, _f.Hub.RoomCount);
        guest.Do(new LeaveRoom());
        Assert.Equal(0, _f.Hub.RoomCount);
    }

    [Fact]
    public void Clients_muets_deconnectes()
    {
        var anonymous = _f.Connect(null, hello: false);
        var (host, _) = Pair();
        _f.Advance(11_000);
        Assert.True(anonymous.Closed);
        Assert.False(host.Closed);
        _f.Advance(11_000);
        Assert.True(host.Closed);
        Assert.Equal((0, 0), (_f.Hub.SessionCount, _f.Hub.RoomCount));
    }

    [Fact]
    public void Scores_aberrants_nettoyes()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        int id = StartMatch(host, guest);
        guest.Do(Finished(id, new Score { Accuracy = float.NaN, XAccuracy = 50, Progress = -3, Combo = -1, Counts = [1] }));
        var s = host.Last<MatchResults>().Ranking[0].Score;
        Assert.Equal((0f, 1f, 0f, 0), (s.Accuracy, s.XAccuracy, s.Progress, s.Combo));
        Assert.Equal(JudgementRules.Count, s.Counts.Length);
    }
}

public class RankingTests
{
    private static PlayerScore P(string name, PlayStatus status, float acc, float xacc, int combo, float progress = 1) => new()
    {
        Name = name,
        Status = status,
        Score = new Score { Accuracy = acc, XAccuracy = xacc, MaxCombo = combo, Progress = progress }
    };

    private static string[] Order(WinCondition c, params PlayerScore[] p) => Ranking.Rank(p, c).Select(r => r.Name).ToArray();

    [Theory]
    [InlineData(WinCondition.MaxCombo, "combo")]
    [InlineData(WinCondition.Accuracy, "acc")]
    [InlineData(WinCondition.XAccuracy, "xacc")]
    public void Chaque_preset_designe_le_bon_gagnant(WinCondition c, string winner) =>
        Assert.Equal(winner, Order(c,
            P("combo", PlayStatus.Finished, .90f, .90f, 300),
            P("acc", PlayStatus.Finished, 1.01f, .92f, 100),
            P("xacc", PlayStatus.Finished, .99f, .98f, 200))[0]);

    [Fact]
    public void Terminer_passe_avant_la_precision() =>
        Assert.Equal(["fini", "loin", "tot"], Order(WinCondition.XAccuracy,
            P("tot", PlayStatus.Failed, 1, 1, 5, .02f),
            P("fini", PlayStatus.Finished, .7f, .6f, 5),
            P("loin", PlayStatus.Failed, .8f, .8f, 5, .9f)));

    [Fact]
    public void Forfait_toujours_dernier_et_jamais_gagnant()
    {
        Assert.Equal(["b", "a"], Order(WinCondition.MaxCombo, P("a", PlayStatus.Forfeit, 1, 1, 999), P("b", PlayStatus.Finished, .1f, .1f, 0)));
        Assert.False(Ranking.Rank([P("a", PlayStatus.Forfeit, 1, 1, 999)], WinCondition.MaxCombo)[0].IsWinner);
    }

    [Fact]
    public void Egalite_parfaite_partage_la_victoire()
    {
        var r = Ranking.Rank(
            [P("a", PlayStatus.Finished, 1, 1, 10), P("b", PlayStatus.Finished, 1, 1, 10), P("c", PlayStatus.Finished, 1, .5f, 10)],
            WinCondition.XAccuracy);
        Assert.Equal([1, 1, 3], r.Select(x => x.Rank));
        Assert.Equal(2, r.Count(x => x.IsWinner));
    }
}
