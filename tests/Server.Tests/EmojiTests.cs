using TournoiDelom.Game;

namespace TournoiDelom.Tests;

public class EmojiTests
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "Mod"));

    private static string Show(string text) => string.Join("|", Emojis.Split(text).Select(p => p.Emoji == null ? p.Text : "<" + p.Emoji + ">"));

    [Theory]
    [InlineData("hello", "hello")]
    [InlineData("", "")]
    [InlineData(":fire:", "<fire>")]
    [InlineData("gg :fire::heart: wp", "gg |<fire>|<heart>| wp")]
    [InlineData("at 12:30:45 :nothing: ok", "at 12:30:45 :nothing: ok")]
    [InlineData(":nothing:fire:", ":nothing|<fire>")]
    [InlineData("::fire::", ":|<fire>|:")]
    [InlineData("a: b :) :", "a: b :) :")]
    public void Decoupage(string text, string expected) => Assert.Equal(expected, Show(text));

    [Theory]
    [InlineData("gg 🔥!", "gg :fire:!")]
    [InlineData("❤️👍🏽", ":heart::yes:")] // variante en couleur et teinte de peau
    [InlineData("🤷‍♂️ 🤦🏽‍♀️", ":shrug: :facepalm:")]
    [InlineData("🏴‍☠️🇮🇱 ⚔️☢️⛓️", ":pirate::israel: :swords::nuclear::chains:")]
    [InlineData("héhé 🦄 é", "héhé 🦄 é")]
    [InlineData(null, null)]
    public void Emojis_du_clavier(string text, string expected) => Assert.Equal(expected, Emojis.Encode(text));

    [Fact]
    public void Chaque_emoji_a_son_image_et_un_nom_unique()
    {
        Assert.Equal(Emojis.All.Length, Emojis.All.Select(e => e.Name).Distinct().Count());
        foreach (var (name, _) in Emojis.All)
        {
            Assert.True(File.Exists(Path.Combine(Root(), "UI", "Emotes", name + ".png")), name);
            Assert.Equal("<" + name + ">", Show(Emojis.CodeOf(name)));
        }
    }

    [Fact]
    public void La_fenetre_de_stream_connait_toutes_les_emotes()
    {
        var names = Enum.GetNames<TournoiDelom.Protocol.Emote>().Select(n => n.ToLowerInvariant()).ToList();
        string page = File.ReadAllText(Path.Combine(Root(), "UI", "Panel", "index.html"));
        Assert.Contains("const EMOTES = [" + string.Join(", ", names.Select(n => "'" + n + "'")) + "];", page);
        Assert.Contains($"repeat({names.Count}, 1fr)", page);
        Assert.Equal(names.Count, System.Text.RegularExpressions.Regex.Match(page, "const KEYS = '(\\w+)'").Groups[1].Length);
        Assert.All(names, n => Assert.True(File.Exists(Path.Combine(Root(), "UI", "Emotes", n + ".png")), n));
    }

    [Fact]
    public void La_fenetre_de_stream_connait_les_memes()
    {
        string page = File.ReadAllText(Path.Combine(Root(), "UI", "Panel", "index.html"));
        Assert.Contains("const EMOJIS = [" + string.Join(", ", Emojis.All.Select(e => "'" + e.Name + "'")) + "];", page);
    }
}
