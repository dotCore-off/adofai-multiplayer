using TournoiDelom.Protocol;
using TournoiDelom.Server;

namespace TournoiDelom.Tests;

/// <summary>Départ lancé par l'host, normal ou forcé.</summary>
public class StartTests
{
    private readonly Fixture _f = new();

    private Client Connect(string name)
    {
        var c = _f.Connect(name, hello: false);
        return c.Do(new Hello { Protocol = ProtocolInfo.Version, Name = name, StartsManually = true });
    }

    private (Client Host, Client Guest) Pair(bool map = true)
    {
        var host = Connect("Alice").Do(new CreateRoom { Name = "Test", MaxPlayers = 4 });
        var guest = Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id });
        if (map) host.Do(new SetMap { Map = Fixture.Map });
        return (host, guest);
    }

    private static Client HasMap(Client c, MapStatus status = MapStatus.Ready) => c.Do(new ReportMap { MapKey = c.Room.Map.Key, Status = status });
    private void Countdown() => _f.Advance(Room.StartCountdownMs + 200);
    private static string Error(Client c) => c.Last<ServerError>()?.Text;

    [Fact]
    public void Rien_ne_demarre_sans_l_host()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady();
        Assert.True(host.Room.ManualStart);
        Assert.True(host.Room.CanStart);
        _f.Advance(10_000);
        Assert.Null(host.Room.StartsInMs);
        Assert.Null(host.Last<MatchLoad>());

        host.Do(new StartMatch());
        Assert.NotNull(guest.Room.StartsInMs);
        Countdown();
        Assert.Equal([host.Id, guest.Id], host.Last<MatchLoad>().Players);
    }

    [Fact]
    public void L_host_est_pret_des_qu_il_a_la_map()
    {
        var (host, guest) = Pair();
        guest.GetReady();
        Assert.False(host.Me.IsReady);
        Assert.False(host.Room.CanStart);
        host.Do(new StartMatch());
        Assert.Equal("Some players aren't ready yet.", Error(host));
        HasMap(host);
        Assert.True(guest.Room.Members.Single(m => m.IsHost).IsReady);
        Assert.True(host.Room.CanStart);
    }

    [Fact]
    public void Un_host_spectateur_n_est_pas_attendu()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        guest.GetReady();
        Assert.False(host.Me.IsReady);
        host.Do(new StartMatch());
        Countdown();
        Assert.Equal([guest.Id], guest.Last<MatchLoad>().Players);
    }

    [Fact]
    public void Seul_l_host_peut_lancer()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady().Do(new StartMatch { Force = true });
        Assert.Equal("Only the host can do that.", Error(guest));
        Assert.Null(host.Room.StartsInMs);
    }

    [Fact]
    public void Depart_refuse_sans_map_ou_sans_joueur()
    {
        var (host, guest) = Pair(map: false);
        host.Do(new StartMatch { Force = true });
        Assert.Equal("Choose a map first.", Error(host));
        host.Do(new SetMap { Map = Fixture.Map }).Do(new StartMatch { Force = true });
        Assert.Equal("No player has the map yet.", Error(host));
        Assert.False(host.Room.CanForceStart);
        guest.Do(new LeaveRoom());
        host.Do(new SetSpectator { Spectator = true }).Do(new StartMatch());
        Assert.Equal("There is no player in the room.", Error(host));
    }

    [Fact]
    public void Un_joueur_qui_n_est_plus_pret_arrete_le_compte_a_rebours()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady();
        host.Do(new StartMatch());
        guest.Do(new SetReady { Ready = false });
        Assert.Null(host.Room.StartsInMs);
        guest.Do(new SetReady { Ready = true });
        Countdown();
        Assert.Null(host.Last<MatchLoad>()); // l'host doit relancer
    }

    [Fact]
    public void L_host_peut_annuler()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady();
        host.Do(new StartMatch()).Do(new StartMatch { Cancel = true });
        Assert.Null(guest.Room.StartsInMs);
        host.Do(new StartMatch { Force = true }).Do(new StartMatch { Cancel = true });
        Countdown();
        Assert.Null(host.Last<MatchLoad>());
        Assert.Equal(RoomPhase.Lobby, host.Room.Phase);
    }

    [Fact]
    public void Depart_force_avec_ceux_qui_ont_la_map()
    {
        var (host, guest) = Pair();
        host.Do(new SetSpectator { Spectator = true });
        var late = Connect("Carl").Do(new JoinRoom { RoomId = host.Room.Id });
        HasMap(guest);
        HasMap(late, MapStatus.Downloading);
        Assert.False(host.Room.CanStart);
        Assert.True(host.Room.CanForceStart);
        host.Do(new StartMatch { Force = true });
        // Ni un nouveau venu ni un changement d'avis ne l'arrêtent.
        Connect("Dora").Do(new JoinRoom { RoomId = host.Room.Id });
        guest.Do(new SetReady { Ready = true }).Do(new SetReady { Ready = false });
        Assert.NotNull(host.Room.StartsInMs);
        Countdown();
        Assert.Equal([guest.Id], host.Last<MatchLoad>().Players);

        // Ceux qui n'ont pas la map suivent le tableau des scores.
        guest.Do(new LevelLoaded { MatchId = guest.Last<MatchLoad>().MatchId });
        _f.Advance(Room.WatchersTimeoutMs + 200);
        Assert.Single(late.Last<Scoreboard>().Scores);
    }

    [Fact]
    public void Depart_force_sans_attendre_la_vue_tournoi()
    {
        var (host, guest) = Pair();
        HasMap(host);
        var view = Connect("Stream").Do(new JoinRoom { RoomId = host.Room.Id, Tournament = true });
        HasMap(view, MapStatus.Downloading);
        guest.GetReady();
        Assert.False(host.Room.CanStart);
        host.Do(new StartMatch());
        Assert.Equal("The tournament view doesn't have the map yet.", Error(host));
        host.Do(new StartMatch { Force = true });
        Countdown();
        Assert.NotNull(guest.Last<MatchLoad>());
    }

    [Fact]
    public void Forcer_pendant_un_compte_a_rebours_ne_le_relance_pas()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady();
        host.Do(new StartMatch());
        _f.Advance(2000);
        host.Do(new StartMatch { Force = true });
        Assert.InRange(host.Room.StartsInMs.Value, 500, 1100);
        guest.Do(new SetReady { Ready = false });
        Assert.NotNull(host.Room.StartsInMs);
    }

    [Fact]
    public void Changer_la_map_les_regles_ou_l_host_arrete_un_depart_force()
    {
        var (host, guest) = Pair();
        void Force(Client by)
        {
            HasMap(guest);
            by.Do(new StartMatch { Force = true });
            Assert.NotNull(by.Room.StartsInMs);
        }
        Force(host);
        host.Do(new SetSettings { Settings = new RoomSettings { Speed = 1.5f } });
        Assert.Null(host.Room.StartsInMs);
        Force(host);
        host.Do(new SetMap { Map = new MapInfo { Kind = MapKind.Custom, Id = "456", Title = "Other", Hash = new string('b', 64), WorkshopId = 456 } });
        Assert.Null(host.Room.StartsInMs);
        Force(host);
        host.Do(new SetHost { PlayerId = guest.Id });
        Assert.Null(host.Room.StartsInMs);
        Force(guest);
        guest.Do(new LeaveRoom());
        Assert.Null(host.Room.StartsInMs);
    }

    [Fact]
    public void Un_depart_force_s_arrete_si_plus_personne_n_a_la_map()
    {
        var (host, guest) = Pair();
        HasMap(guest);
        host.Do(new StartMatch { Force = true });
        guest.Do(new LeaveRoom());
        Countdown();
        Assert.Null(host.Last<MatchLoad>());
        Assert.Null(host.Room.StartsInMs);
    }

    [Fact]
    public void Un_host_au_mod_plus_ancien_garde_le_depart_automatique()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { Name = "Test", MaxPlayers = 4 });
        var guest = Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id });
        host.Do(new SetMap { Map = Fixture.Map });
        Assert.False(guest.Room.ManualStart);
        host.GetReady();
        guest.GetReady();
        Assert.NotNull(guest.Room.StartsInMs);

        // Le départ suit l'host : le nouveau a le bouton.
        host.Do(new SetHost { PlayerId = guest.Id });
        Assert.True(guest.Room.ManualStart);
        Assert.Null(guest.Room.StartsInMs);
    }

    [Fact]
    public void Pas_de_second_depart_pendant_une_partie()
    {
        var (host, guest) = Pair();
        HasMap(host);
        guest.GetReady();
        host.Do(new StartMatch());
        Countdown();
        host.Do(new StartMatch { Force = true });
        Assert.Equal("A match is in progress.", Error(host));
        Assert.False(host.Room.CanForceStart);
    }
}
