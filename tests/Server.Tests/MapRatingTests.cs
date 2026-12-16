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

    [Fact]
    public void Sans_etiquettes() => Assert.False(MapRating.FromTags(null).IsKnown);

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "")]
    [InlineData(7, "7")]
    [InlineData(25, "10")]
    public void Note_exacte(int difficulty, string expected) => Assert.Equal(expected, MapRating.Exact(difficulty).Text);
}
