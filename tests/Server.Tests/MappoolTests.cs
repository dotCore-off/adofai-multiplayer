using TournoiDelom.Game;
using TournoiDelom.Protocol;

namespace TournoiDelom.Tests;

public class MappoolTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "mappool-" + Guid.NewGuid() + ".json");
    private readonly List<Exception> _errors = new();

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".invalid");
    }

    private Mappool Load() => Mappool.Load(_path, _errors.Add);

    private static MapInfo Workshop(ulong id, string hash = "h") =>
        new() { Kind = MapKind.Custom, Id = id.ToString(), Title = "Map " + id, WorkshopId = id, Hash = hash };

    private static MapInfo Local(string id, string hash = "h") => new() { Kind = MapKind.Custom, Id = id, Title = id, Hash = hash };

    [Fact]
    public void MapPutInTheRoomIsPickedByAlternatingTeams()
    {
        var pool = Load();
        pool.Add(Workshop(1), "NM");
        pool.Add(Workshop(2), "NM");
        Assert.True(pool.Follow(Workshop(1, "real hash"), teams: true));
        Assert.True(pool.Follow(Workshop(2), teams: true));
        Assert.All(pool.Maps, m => Assert.Equal(PoolState.Picked, m.State));
        Assert.Equal(new[] { Team.Red, Team.Blue }, pool.Maps.Select(m => m.Team));
        Assert.Equal("real hash", pool.Maps[0].Map.Hash);
    }

    [Fact]
    public void WorkshopDifficultyIsSaved()
    {
        var pool = Load();
        pool.Add(Workshop(1), "NM", "https://example.com/a.png", new MapRating(4, 6));
        pool.Add(Workshop(2), "NM");
        pool.Save();
        var again = Load();
        Assert.Equal("4–6", again.Maps[0].Rating.Text);
        Assert.False(again.Maps[1].Rating.IsKnown);
        Assert.DoesNotContain("\"Rating\"", File.ReadAllText(_path));
    }

    [Fact]
    public void SpeedIsSavedAndKeptInBounds()
    {
        var pool = Load();
        pool.Add(Workshop(1), "DT");
        pool.Add(Workshop(2), "NM");
        pool.Add(Workshop(3), "NM");
        pool.SetSpeed(pool.Maps[0], 1.5f);
        pool.SetSpeed(pool.Maps[2], 9);
        pool.Save();
        Assert.Equal([1.5f, 1, 2], Load().Maps.Select(m => m.Speed));
        // Un pool enregistré avant la 1.12 n'a pas de vitesse.
        File.WriteAllText(_path, File.ReadAllText(_path).Replace("\"Speed\": 1.5,", "").Replace("\"Speed\": 2.0,", "\"Speed\": -3,"));
        Assert.Equal([1f, 1, 1], Load().Maps.Select(m => m.Speed));
        Assert.True(pool.Follow(Workshop(1, "other version"), teams: true));
        Assert.Equal(1.5f, pool.Maps[0].Speed);
    }

    [Fact]
    public void EachPickIsAnnouncedOnce()
    {
        var pool = Load();
        var picked = new List<(PoolMap, Team)>();
        pool.Picked += m => picked.Add((m, m.Team)); // l'équipe est déjà connue
        pool.Add(Workshop(1), "NM");
        pool.Add(Workshop(2), "NM");
        pool.Follow(Workshop(1), teams: true);
        pool.Follow(Workshop(1), teams: true);
        pool.Mark(pool.Maps[0], PoolState.Picked, Team.Blue); // correction de l'équipe
        pool.Mark(pool.Maps[1], PoolState.Banned, Team.Red);
        pool.Mark(pool.Maps[1], PoolState.Picked, Team.Blue);
        pool.Mark(pool.Maps[1], PoolState.Available, Team.None);
        Assert.Equal(new[] { (pool.Maps[0], Team.Red), (pool.Maps[1], Team.Blue) }, picked);
    }

    [Fact]
    public void SameMapIsNotPickedAgainAfterAReset()
    {
        var pool = Load();
        pool.Add(Workshop(1), "NM");
        pool.Follow(Workshop(1), teams: true);
        pool.Reset();
        Assert.False(pool.Follow(Workshop(1), teams: true));
        Assert.Equal(PoolState.Available, pool.Maps[0].State);
        pool.Follow(null, teams: true);
        Assert.True(pool.Follow(Workshop(1), teams: true));
    }

    [Fact]
    public void PlayingAPickedMapAgainKeepsItsTeam()
    {
        var pool = Load();
        pool.Add(Workshop(1), "NM");
        pool.Mark(pool.Maps[0], PoolState.Picked, Team.Blue);
        Assert.Equal(Team.Red, pool.NextPick);
        Assert.False(pool.Follow(Workshop(1), teams: true));
        Assert.Equal(Team.Blue, pool.Maps[0].Team);
        Assert.Equal(Team.Red, pool.NextPick);
    }

    [Fact]
    public void TiebreakerAndRoomsWithoutTeamsHaveNoPickingTeam()
    {
        var pool = Load();
        pool.Add(Workshop(1), "TB");
        pool.Add(Workshop(2), "NM");
        pool.Follow(Workshop(1), teams: true);
        pool.Follow(Workshop(2), teams: false);
        Assert.All(pool.Maps, m => Assert.Equal((PoolState.Picked, Team.None), (m.State, m.Team)));
        Assert.Equal(Team.Red, pool.NextPick);
    }

    [Fact]
    public void UnknownMapChangesNothing()
    {
        var pool = Load();
        pool.Add(Local("a"), "NM");
        Assert.False(pool.Follow(Local("b"), teams: true));
        // Un dossier local peut porter le même nom qu'une map du Workshop.
        pool.Add(Workshop(7), "NM");
        Assert.False(pool.Follow(Local("7"), teams: true));
        Assert.All(pool.Maps, m => Assert.Equal(PoolState.Available, m.State));
    }

    [Fact]
    public void RowsGroupCategoriesAndLabelsCountInsideThem()
    {
        var pool = Load();
        for (ulong i = 1; i <= 5; i++) pool.Add(Workshop(i), "NM");
        pool.Add(Workshop(6), "TB");
        pool.Add(Workshop(7), "nm".ToUpperInvariant());
        Assert.False(pool.Add(Workshop(7), "HD"));
        Assert.Equal(new[] { 3, 3, 1 }, pool.Rows(3).Select(r => r.Count));
        Assert.Equal(new[] { "NM1", "NM2", "NM3", "NM4", "NM5", "NM6", "TB" }, pool.Maps.Select(pool.LabelOf));
    }

    [Fact]
    public void PoolSurvivesARestart()
    {
        var pool = Load();
        pool.Add(Workshop(1), "NM", "https://example.com/a.png");
        pool.Add(Local("b"), "HD");
        pool.Mark(pool.Maps[1], PoolState.Banned, Team.Blue);
        pool.Save();

        var again = Load();
        Assert.Empty(_errors);
        Assert.Equal(2, again.Maps.Count);
        Assert.Equal("https://example.com/a.png", again.Maps[0].PreviewUrl);
        Assert.Equal((PoolState.Banned, Team.Blue, "HD"), (again.Maps[1].State, again.Maps[1].Team, again.Maps[1].Category));
    }

    [Fact]
    public void UnreadableFileIsKeptAside()
    {
        File.WriteAllText(_path, "{ \"Maps\": [ oops");
        Assert.Empty(Load().Maps);
        Assert.Single(_errors);
        Assert.Equal("{ \"Maps\": [ oops", File.ReadAllText(_path + ".invalid"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{ \"Maps\": null }")]
    [InlineData("{ \"Maps\": [ null, {}, { \"Map\": { \"Id\": \"a\" }, \"Category\": null } ] }")]
    public void IncompleteFileIsAccepted(string json)
    {
        File.WriteAllText(_path, json);
        var pool = Load();
        Assert.Empty(_errors);
        Assert.True(pool.Maps.Count <= 1);
        Assert.Equal(pool.Maps.Count, pool.Rows(3).Count);
    }
}
