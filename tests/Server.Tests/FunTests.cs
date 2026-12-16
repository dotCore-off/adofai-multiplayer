using TournoiDelom.Game;
using TournoiDelom.Protocol;

namespace TournoiDelom.Tests;

public class FunTitleTests
{
    private int _nextId = 1;

    private RankedScore Player(PlayStatus status = PlayStatus.Finished, float progress = 1, float xacc = .9f, int combo = 0, params (Judgement J, int Count)[] hits)
    {
        var score = new Score { Progress = progress, Accuracy = xacc, XAccuracy = xacc, MaxCombo = combo };
        foreach (var (j, count) in hits) score.Counts[(int)j] = count;
        return new RankedScore { PlayerId = _nextId++, Name = "P", Status = status, Score = score };
    }

    private static MatchResults Results(params RankedScore[] ranking) => new() { Settings = new RoomSettings(), Ranking = ranking.ToList() };

    private static string[] Titles(MatchResults results)
    {
        var titles = FunTitle.Give(results);
        return results.Ranking.Select(r => titles[r.PlayerId].Text).ToArray();
    }

    [Fact]
    public void Titres_selon_les_frappes()
    {
        Assert.Equal(["Not human"], Titles(Results(Player(hits: (Judgement.XPerfect, 100)))));
        Assert.Equal(["Flawless"], Titles(Results(Player(hits: [(Judgement.XPerfect, 30), (Judgement.PerfectPlus, 35), (Judgement.PerfectMinus, 35)]))));
        Assert.Equal(["Always early"], Titles(Results(Player(hits: [(Judgement.XPerfect, 20), (Judgement.VeryEarly, 40), (Judgement.VeryLate, 5)]))));
        Assert.Equal(["Fashionably late"], Titles(Results(Player(hits: [(Judgement.XPerfect, 20), (Judgement.VeryEarly, 5), (Judgement.VeryLate, 40)]))));
        Assert.Equal(["Miss collector"], Titles(Results(Player(hits: [(Judgement.XPerfect, 20), (Judgement.VeryEarly, 10), (Judgement.VeryLate, 10), (Judgement.Miss, 12)]))));
        Assert.Equal(["Human metronome"], Titles(Results(Player(hits: [(Judgement.XPerfect, 90), (Judgement.EarlyPerfect, 5), (Judgement.LatePerfect, 5)]))));
    }

    [Fact]
    public void Titres_selon_la_fin_de_partie()
    {
        Assert.Equal(["So close it hurts"], Titles(Results(Player(PlayStatus.Failed, .98f))));
        Assert.Equal("out at 98%", FunTitle.Give(Results(Player(PlayStatus.Failed, .985f))).Values.Single().Reason);
        Assert.Equal(["Speedrun to the grave"], Titles(Results(Player(PlayStatus.Failed, .03f))));
        Assert.Equal(["Ragequit"], Titles(Results(Player(PlayStatus.Forfeit, .5f))));

        // L'host a arrêté la partie : personne n'a fui.
        var stopped = Results(Player(PlayStatus.Forfeit, .5f));
        stopped.Stopped = true;
        Assert.DoesNotContain("Ragequit", Titles(stopped));
    }

    [Fact]
    public void Ecart_minime_entre_les_deux_premiers()
    {
        var results = Results(Player(xacc: .9004f), Player(xacc: .9f));
        Assert.Equal(["Photo finish", "Robbed"], Titles(results));
        Assert.Equal("ahead by 0.04%", FunTitle.Give(results)[results.Ranking[0].PlayerId].Reason);
        Assert.Equal("No mercy", Titles(Results(Player(xacc: .95f), Player(xacc: .8f)))[0]);
    }

    [Fact]
    public void Un_titre_chacun_tous_differents()
    {
        for (int match = 1; match <= 50; match++)
        {
            var results = Results(Enumerable.Range(0, ProtocolInfo.MaxPlayers).Select(_ => Player(PlayStatus.Failed, .5f)).ToArray());
            results.MatchId = match;
            var titles = Titles(results);
            Assert.Equal(ProtocolInfo.MaxPlayers, titles.Distinct().Count());
            Assert.DoesNotContain(titles, string.IsNullOrEmpty);
            Assert.Equal(titles, Titles(results)); // tout le monde voit les mêmes
        }
    }

    [Fact]
    public void Score_absent_accepte()
    {
        var empty = new RankedScore { PlayerId = 1, Score = null, Status = PlayStatus.Finished };
        var noCounts = new RankedScore { PlayerId = 2, Score = new Score { Counts = null }, Status = PlayStatus.Finished };
        Assert.Equal(2, FunTitle.Give(Results(empty, noCounts)).Count);
    }
}

public class InvitationTests
{
    [Theory]
    [InlineData("tournoidelom://play.example.com:27500/ABC23", "play.example.com:27500", "ABC23")]
    [InlineData("Viens jouer ! <tournoidelom://1.2.3.4:80/abc23> vite", "1.2.3.4:80", "ABC23")]
    [InlineData("a\r\ntournoidelom://host/ABC23\r\nb", "host", "ABC23")]
    public void Lien_retrouve_dans_un_message(string text, string address, string code)
    {
        var invitation = Invitation.Find(text);
        Assert.Equal((address, code), (invitation.Address, invitation.Code));
        Assert.Equal((address, code), (Invitation.Find(invitation.ToString()).Address, Invitation.Find(invitation.ToString()).Code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABC23")]
    [InlineData("https://example.com/ABC23")]
    [InlineData("tournoidelom://host:27500/ABC")]
    [InlineData("tournoidelom://host:27500/ABCDEF")]
    [InlineData("tournoidelom:///ABC23")]
    public void Autre_texte_ignore(string text) => Assert.Null(Invitation.Find(text));

    [Fact]
    public void Texte_enorme_ignore() => Assert.Null(Invitation.Find(new string('x', 1_000_000) + "tournoidelom://host/ABC23"));
}

public class RouletteTests
{
    private readonly Fixture _f = new();

    private (Client Host, Client Guest) Pair()
    {
        var host = _f.Connect("Alice").Do(new CreateRoom { Name = "Test", MaxPlayers = 4 });
        return (host, _f.Connect("Bob").Do(new JoinRoom { RoomId = host.Room.Id }));
    }

    private static SpinRoulette Spin(params string[] titles) => new() { Titles = titles.ToList() };

    [Fact]
    public void Meme_tirage_pour_tout_le_monde_et_la_map_attend_la_fin()
    {
        var (host, guest) = Pair();
        host.Do(new SetMap { Map = Fixture.Map });
        guest.GetReady();
        host.Do(Spin("One", "<b>Two", "\n"));
        var seen = guest.Last<Roulette>();
        Assert.Equal(["One", "bTwo", "?"], seen.Titles);
        Assert.InRange(seen.Winner, 0, 2);
        Assert.Equal(seen.Winner, host.Last<Roulette>().Winner);
        Assert.Null(guest.Room.Map);
        Assert.False(guest.Me.IsReady);

        host.Do(Spin("One", "Two"));
        Assert.Contains("already spinning", host.Last<ServerError>().Text);
        Assert.Single(guest.Received.OfType<Roulette>());

        _f.Advance(ProtocolInfo.RouletteMs);
        host.Do(new SetMap { Map = Fixture.Map });
        Assert.Equal("Song", guest.Room.Map.Title);
        host.Do(Spin("One", "Two"));
        Assert.Equal(2, guest.Received.OfType<Roulette>().Count());
    }

    [Fact]
    public void Meme_map_choisie_deux_fois_reste_jouable()
    {
        var (host, guest) = Pair();
        host.Do(new SetMap { Map = Fixture.Map });
        guest.GetReady();
        host.Do(new SetMap { Map = Fixture.Map });
        Assert.False(guest.Me.IsReady);
        guest.Do(new SetReady { Ready = true });
        Assert.True(guest.Me.IsReady);
    }

    [Fact]
    public void Reservee_a_l_host_et_limitee()
    {
        var (host, guest) = Pair();
        guest.Do(Spin("One", "Two"));
        host.Do(Spin("One"));
        host.Do(new SpinRoulette());
        host.Do(Spin(Enumerable.Repeat("x", ProtocolInfo.MaxRouletteMaps + 1).ToArray()));
        Assert.Null(host.Last<Roulette>());
        Assert.NotNull(guest.Last<ServerError>());
    }

    [Fact]
    public void Refusee_pendant_une_partie()
    {
        var (host, guest) = Pair();
        host.Do(new SetMap { Map = Fixture.Map });
        host.GetReady();
        guest.GetReady();
        _f.Advance(TournoiDelom.Server.Room.StartCountdownMs + 200);
        host.Do(Spin("One", "Two"));
        Assert.Null(guest.Last<Roulette>());
        Assert.NotNull(guest.Room.Map);
    }
}
