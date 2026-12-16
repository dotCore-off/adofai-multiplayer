using System.Diagnostics;
using System.Net;
using System.Text;
using TournoiDelom.Net;
using TournoiDelom.Protocol;

namespace TournoiDelom.Tests;

public sealed class PanelTests : IDisposable
{
    private static readonly HttpClient Http = new();
    private readonly PanelServer _panel = new("secret", 0, name => name == "index.html" ? "<p>é</p>"u8.ToArray() : null);

    public void Dispose() => _panel.Dispose();

    private Task<string> Get(string path) => Http.GetStringAsync(_panel.Url + path);

    [Fact]
    public async Task Page_etat_et_actions()
    {
        Assert.Equal("<p>é</p>", await Get(""));
        Assert.Equal(HttpStatusCode.NotFound, (await Http.GetAsync(_panel.Url + "other.png")).StatusCode);

        Assert.False(_panel.IsWatched);
        _panel.Publish("""{"a":1}""");
        Assert.Equal("""{"v":2,"s":{"a":1}}""", await Get("state?v=0"));
        Assert.True(_panel.IsWatched);
        _panel.Forget();
        Assert.False(_panel.IsWatched);

        Assert.Equal(HttpStatusCode.NoContent, (await Http.PostAsync(_panel.Url + "action", new StringContent("""{"do":"é"}"""))).StatusCode);
        Assert.True(_panel.TryReceive(out string action));
        Assert.Equal("""{"do":"é"}""", action);
        Assert.False(_panel.TryReceive(out _));
    }

    [Fact]
    public async Task L_etat_est_retenu_jusqu_au_changement()
    {
        _panel.Publish("1");
        var waiting = Get("state?v=2");
        await Task.Delay(200);
        Assert.False(waiting.IsCompleted);
        _panel.Publish("1"); // identique : rien à envoyer
        var clock = Stopwatch.StartNew();
        _panel.Publish("2");
        Assert.Equal("""{"v":3,"s":2}""", await waiting);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 750); // tout de suite, et non au bout de la seconde d'attente
        Assert.Equal("""{"v":3,"s":2}""", await Get("state?v=3")); // sans changement, répond au bout d'une seconde
    }

    [Fact]
    public async Task Cle_et_hote_obligatoires()
    {
        string root = "http://127.0.0.1:" + _panel.Port + "/";
        foreach (string url in new[] { root, root + "state", root + "wrong/state", root + "secretstate", "http://localhost:" + _panel.Port + "/secret/state" })
            Assert.Equal(HttpStatusCode.NotFound, (await Http.GetAsync(url)).StatusCode);
        await Http.PostAsync(root + "wrong/action", new StringContent("{}"));
        Assert.False(_panel.TryReceive(out _));
        Assert.False(_panel.IsWatched);
    }

    [Fact]
    public async Task Demande_trop_grosse_refusee()
    {
        var response = await Http.PostAsync(_panel.Url + "action", new StringContent(new string('x', 5000)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(_panel.TryReceive(out _));
    }

    [Fact]
    public async Task Port_deja_pris_un_autre_est_choisi()
    {
        using var second = new PanelServer(PanelServer.NewKey(), _panel.Port, _ => Encoding.ASCII.GetBytes("ok"));
        Assert.NotEqual(_panel.Port, second.Port);
        Assert.Equal("ok", await Http.GetStringAsync(second.Url));
        Assert.NotEqual(PanelServer.NewKey(), PanelServer.NewKey());
    }
}

public class DemoTests
{
    private readonly List<Message> _received = new();

    private DemoServer Demo() => new(m => _received.Add(Wire.Decode(Wire.Encode(m)[4..])));
    private T Last<T>() where T : Message => _received.OfType<T>().Last();

    [Fact]
    public void Chaque_situation_est_coherente_et_ne_lance_aucune_partie()
    {
        foreach (var scene in Enum.GetValues<DemoScene>())
            for (int players = DemoServer.MinPlayers; players <= DemoServer.MaxPlayers; players++)
            {
                _received.Clear();
                var demo = Demo();
                demo.Show(scene, players);
                for (int i = 0; i < 50; i++) demo.Update(i);
                var room = Last<RoomState>().Room;
                Assert.Equal(players, room.Members.Count(m => !m.IsSpectator));
                Assert.Equal(room.Members.Count, room.Members.Select(m => m.Id).Distinct().Count());
                Assert.Equal(DemoServer.PlayerId, room.Members.Single(m => m.IsHost).Id);
                Assert.DoesNotContain(_received, m => m is MatchLoad or MatchGo);
                var results = _received.OfType<MatchResults>().SingleOrDefault();
                if (results == null) continue;
                Assert.Equal(room.Map.Key, results.Map.Key);
                Assert.Equal(players, results.Ranking.Count);
                Assert.Equal(results.IsFinal, Math.Max(results.RedPoints, results.BluePoints) == results.Settings.PointsToWin);
                Assert.Contains(results.Ranking, r => r.IsWinner);
            }
    }

    [Fact]
    public void Resultats_du_joueur_local()
    {
        var demo = Demo();
        bool Wins(DemoScene scene)
        {
            demo.Show(scene, 5);
            return Last<MatchResults>().Ranking.Single(r => r.PlayerId == DemoServer.PlayerId).IsWinner;
        }
        Assert.True(Wins(DemoScene.YouWin));
        Assert.False(Wins(DemoScene.YouLose));
        Assert.True(Wins(DemoScene.TeamWinsMatch));
        Assert.False(Wins(DemoScene.TeamLosesMatch));
    }

    [Fact]
    public void Depart_de_la_demo()
    {
        var demo = Demo();
        double now = 1;
        void Run(double seconds) { for (double end = now + seconds; now < end;) demo.Update(now += 0.1); }
        demo.Show(DemoScene.ViewWaiting, 4);
        RoomInfo Room() => Last<RoomState>().Room;
        Assert.True(Room().ManualStart);
        Assert.False(Room().CanStart);
        demo.Receive(new StartMatch());
        Assert.Null(Room().StartsInMs);
        demo.Receive(new StartMatch { Force = true });
        Assert.NotNull(Room().StartsInMs);
        demo.Receive(new StartMatch { Cancel = true });
        Assert.Null(Room().StartsInMs);
        Run(10); // les faux joueurs finissent par être prêts
        Assert.True(Room().CanStart);
        demo.Receive(new StartMatch());
        Assert.NotNull(Room().StartsInMs);
        Run(4);
        Assert.Null(Room().StartsInMs);
        Assert.DoesNotContain(_received, m => m is MatchLoad);
    }

    [Fact]
    public void Repond_aux_actions()
    {
        var demo = Demo();
        demo.Show(DemoScene.ViewWaiting, 4);
        Assert.True(demo.Receive(new SendEmote { PlayerId = 3, Emote = Emote.Salt }));
        Assert.Equal((3, Emote.Salt), (Last<EmoteMessage>().PlayerId, Last<EmoteMessage>().Emote));
        demo.Receive(new SpinRoulette { Titles = ["a", "b"] });
        Assert.InRange(Last<Roulette>().Winner, 0, 1);
        Assert.Null(Last<RoomState>().Room.Map);
        demo.Receive(new SetMap { Map = Fixture.Map });
        Assert.Equal("Song", Last<RoomState>().Room.Map.Title);
        demo.Receive(new SetTeamInfo { Team = Team.Blue, Points = 99 });
        Assert.Equal(("Team Blue", 3), (Last<RoomState>().Room.Blue.Name, Last<RoomState>().Room.Blue.Points));
        Assert.False(demo.Receive(new LeaveRoom()));
    }
}
