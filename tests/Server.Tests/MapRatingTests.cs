using TournoiDelom.Game;

namespace TournoiDelom.Tests;

public class MapRatingTests
{
    // Étiquettes de vraies maps du Workshop.
    [Theory]
    [InlineData("easy,creo, -k, dimension,level", "1–3")]
    [InlineData(" normal,square,medium, tetris,level", "4–6")]
    [InlineData("medium,level", "4–6")]
    [InlineData("tough,hard,level", "7–9")]
    [InlineData("very tough,cry, xtrullor,level", "10")]
    [InlineData("seizure warning,level", "")]
    [InlineData("easy,fast,light vfx,medium,level", "")] // contradictoires
    [InlineData("", "")]
    public void Etiquettes_du_Workshop(string tags, string expected) => Assert.Equal(expected, MapRating.FromTags(tags.Split(',')).Text);

    private static string Sorted(MapOrder order, params (string Title, string Artist, MapRating Rating, int Day)[] maps) =>
        string.Join(" ", MapSorting.Sort(maps, order, m => m.Title, m => m.Rating, m => m.Artist, m => new DateTime(2026, 1, m.Day)).Select(m => m.Title));

    [Theory]
    [InlineData(MapOrder.Standard, "c A b d")]
    [InlineData(MapOrder.Title, "A b c d")]
    [InlineData(MapOrder.Artist, "b c d A")] // sans artiste : à la fin
    [InlineData(MapOrder.Easiest, "b A c d")] // sans note : à la fin
    [InlineData(MapOrder.Hardest, "c A b d")]
    [InlineData(MapOrder.Newest, "d b A c")]
    public void Tri(MapOrder order, string expected) => Assert.Equal(expected, Sorted(order,
        ("c", "Yo", MapRating.Exact(9), 1), ("A", "", new MapRating(4, 6), 2), ("b", "xi", MapRating.Exact(2), 3), ("d", "Zed", default, 4)));

    [Fact]
    public void Filtre_de_difficulte()
    {
        Assert.All(Enumerable.Range(0, 11), i => Assert.True(MapSorting.Matches(MapRating.Exact(i), 0)));
        Assert.All(Enumerable.Range(1, 10), i => Assert.Equal(i <= 3 ? 1 : i <= 6 ? 2 : i <= 9 ? 3 : 4, Enumerable.Range(1, 4).Single(level => MapSorting.Matches(MapRating.Exact(i), level))));
        Assert.True(MapSorting.Matches(MapRating.FromTags(["tough"]), 3));
        Assert.False(MapSorting.Matches(default, 1));
        Assert.Equal(5, MapSorting.Levels.Length);
    }

    [Fact]
    public void Sans_etiquettes() => Assert.False(MapRating.FromTags(null).IsKnown);

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "")]
    [InlineData(7, "7")]
    [InlineData(25, "10")]
    public void Note_exacte(int difficulty, string expected) => Assert.Equal(expected, MapRating.Exact(difficulty).Text);
}
