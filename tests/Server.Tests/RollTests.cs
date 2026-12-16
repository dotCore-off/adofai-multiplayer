using TournoiDelom.Protocol;

namespace TournoiDelom.Tests;

public class RollTests
{
    [Theory]
    [InlineData("!roll", 0, 100)]
    [InlineData("  !Roll  ", 0, 100)]
    [InlineData("!roll 20", 0, 20)]
    [InlineData("!roll 5 10", 5, 10)]
    [InlineData("!roll 10-5", 5, 10)]
    [InlineData("!roll 1000000", 0, 1000000)]
    public void Bornes(string text, int min, int max)
    {
        Assert.True(Roll.TryParse(text, out int low, out int high, out string error));
        Assert.Null(error);
        Assert.Equal((min, max), (low, high));
    }

    [Theory]
    [InlineData("!roll 0")]
    [InlineData("!roll 5 5")]
    [InlineData("!roll -5")]
    [InlineData("!roll 1 2 3")]
    [InlineData("!roll 1000001")]
    [InlineData("!roll 99999999999999999999")]
    [InlineData("!roll please")]
    public void Commande_mal_ecrite(string text)
    {
        Assert.True(Roll.TryParse(text, out _, out _, out string error));
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("!rolling")]
    [InlineData("type !roll")]
    [InlineData("roll")]
    [InlineData("")]
    [InlineData(null)]
    public void Simple_message(string text) => Assert.False(Roll.TryParse(text, out _, out _, out _));
}
