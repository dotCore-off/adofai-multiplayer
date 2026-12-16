using System.Text;
using TournoiDelom.Installer;

namespace TournoiDelom.Tests;

/// <summary>The installer, on fake game folders.</summary>
public sealed class InstallerTests : IDisposable
{
    private const string Exe = ModInstaller.GameName + ".exe";
    private static readonly string Managed = Path.Combine(ModInstaller.GameName + "_Data", "Managed");

    private readonly string _root = Directory.CreateTempSubdirectory("tournoidelom-").FullName;
    private readonly string _game;

    public InstallerTests()
    {
        _game = FakeGame(Path.Combine(_root, "game"));
    }

    public void Dispose() => Directory.Delete(_root, true);

    private static string FakeGame(string folder)
    {
        Write(folder, Exe, "exe");
        Write(folder, Path.Combine(Managed, "Assembly-CSharp.dll"), "U Unity UnityMod code of the game");
        return folder;
    }

    private static void Write(string folder, string file, string text)
    {
        string path = Path.Combine(folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string file) => File.ReadAllText(Path.Combine(_game, file));

    /// <summary>Everything in the game folder, empty folders included.</summary>
    private string[] Snapshot() => Directory.GetFileSystemEntries(_game, "*", SearchOption.AllDirectories).Order()
        .Select(p => Path.GetRelativePath(_game, p) + (File.Exists(p) ? "=" + File.ReadAllText(p) : "/")).ToArray();

    private ModInstaller Installer(string version = "1.7.0") => new(_game, new Dictionary<string, string>
    {
        ["mod/TournoiDelom.dll"] = "mod " + version, ["mod/Info.json"] = "{ \"ManagerVersion\": \"0.27.0\", \"Version\": \"" + version + "\" }",
        ["mod/License.txt"] = "license", ["loader/0Harmony.dll"] = "harmony", ["winhttp.dll"] = "doorstop"
    }.ToDictionary(f => f.Key, f => Encoding.UTF8.GetBytes(f.Value)));

    private void AddUnityModManager()
    {
        Write(_game, "winhttp.dll", "doorstop of umm");
        Write(_game, "doorstop_config.ini", "[General]\r\nenabled = true\r\ntarget_assembly = " + Managed + "\\UnityModManager\\UnityModManager.dll");
        Write(_game, Path.Combine(Managed, "UnityModManager", "UnityModManager.dll"), "umm");
    }

    [Fact]
    public void Installs_without_a_mod_manager()
    {
        var installer = Installer();
        Assert.Null(installer.InstalledVersion);
        Assert.False(installer.IsIntact);
        installer.Install();

        Assert.Equal(ModLoader.Ours, installer.Loader);
        Assert.Equal(new Version(1, 7, 0), installer.InstalledVersion);
        Assert.True(installer.IsIntact);
        Assert.Equal("mod 1.7.0", Read(@"Mods\TournoiDelom\TournoiDelom.dll"));
        Assert.Equal("harmony", Read(@"Mods\TournoiDelom\Loader\0Harmony.dll"));
        Assert.Equal("doorstop", Read("winhttp.dll"));
        Assert.Contains("target_assembly = Mods\\TournoiDelom\\TournoiDelom.dll\r\n", Read("doorstop_config.ini"));
        Assert.DoesNotContain(Snapshot(), f => f.Contains(".new"));
    }

    [Fact]
    public void Update_keeps_the_files_of_the_player()
    {
        Installer("1.6.0").Install();
        Write(_game, @"Mods\TournoiDelom\Settings.xml", "my settings");
        Write(_game, @"Mods\TournoiDelom\Mappool.json", "my pool");
        Write(_game, @"Mods\TournoiDelom\TournoiDelom.dll.41457.cache", "old copy");
        var installer = Installer();
        Assert.True(installer.InstalledVersion < installer.Version);
        installer.Install();

        Assert.Equal(installer.Version, installer.InstalledVersion);
        Assert.Equal("my settings", Read(@"Mods\TournoiDelom\Settings.xml"));
        Assert.Equal("my pool", Read(@"Mods\TournoiDelom\Mappool.json"));
        Assert.DoesNotContain(Snapshot(), f => f.Contains(".cache"));
    }

    [Fact]
    public void Complete_uninstall_leaves_no_trace()
    {
        var before = Snapshot();
        var installer = Installer();
        installer.Install();
        Write(_game, @"Mods\TournoiDelom\Settings.xml", "my settings");
        Write(_game, @"Mods\TournoiDelom\error.log", "oops");
        installer.Uninstall(keepPlayerFiles: false);
        Assert.Equal(before, Snapshot());
        installer.Uninstall(keepPlayerFiles: false); // nothing to do, and nothing breaks
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Uninstall_can_keep_the_settings()
    {
        var installer = Installer();
        installer.Install();
        Write(_game, @"Mods\TournoiDelom\Settings.xml", "my settings");
        installer.Uninstall(keepPlayerFiles: true);
        Assert.Null(installer.InstalledVersion);
        Assert.Equal(ModLoader.None, installer.Loader);
        Assert.Equal(new[] { "Settings.xml" }, Directory.GetFileSystemEntries(Path.Combine(_game, "Mods", "TournoiDelom")).Select(Path.GetFileName));
        installer.Install();
        Assert.Equal("my settings", Read(@"Mods\TournoiDelom\Settings.xml"));
    }

    [Fact]
    public void Uses_Unity_Mod_Manager_when_it_is_there()
    {
        AddUnityModManager();
        Write(_game, @"Mods\OtherMod\Info.json", "other");
        var before = Snapshot();
        var installer = Installer();
        installer.Install();
        Assert.Equal(ModLoader.UnityModManager, installer.Loader);
        Assert.True(installer.IsIntact);
        Assert.Equal("doorstop of umm", Read("winhttp.dll"));
        Assert.False(Directory.Exists(Path.Combine(_game, @"Mods\TournoiDelom\Loader")));
        installer.Uninstall(keepPlayerFiles: false);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Recognizes_the_other_mode_of_Unity_Mod_Manager()
    {
        Write(_game, Path.Combine(Managed, "UnityModManager", "UnityModManager.dll"), "umm");
        Assert.Equal(ModLoader.None, Installer().Loader); // the files are still there, but nothing calls them
        Write(_game, Path.Combine(Managed, "Assembly-CSharp.dll"), "code UnityModManagerNet");
        Assert.Equal(ModLoader.UnityModManager, Installer().Loader);
    }

    [Fact]
    public void Follows_when_Unity_Mod_Manager_arrives_or_leaves()
    {
        var installer = Installer();
        installer.Install();
        AddUnityModManager(); // it replaces our winhttp.dll
        Assert.Equal(ModLoader.UnityModManager, installer.Loader);
        installer.Install();
        Assert.False(Directory.Exists(Path.Combine(_game, @"Mods\TournoiDelom\Loader")));

        File.Delete(Path.Combine(_game, "winhttp.dll"));
        File.Delete(Path.Combine(_game, "doorstop_config.ini"));
        Directory.Delete(Path.Combine(_game, Managed, "UnityModManager"), true);
        Assert.False(installer.IsIntact);
        installer.Install();
        Assert.Equal(ModLoader.Ours, installer.Loader);
        Assert.True(installer.IsIntact);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("target_assembly=BepInEx\\core\\BepInEx.Preloader.dll")]
    public void Never_replaces_another_loader(string config)
    {
        Write(_game, "winhttp.dll", "something else");
        if (config != null) Write(_game, "doorstop_config.ini", config);
        var before = Snapshot();
        Assert.Throws<InstallException>(() => Installer().Install());
        Installer().Uninstall(keepPlayerFiles: false);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void A_failed_update_leaves_the_old_version()
    {
        Installer("1.6.0").Install();
        var before = Snapshot();
        Directory.CreateDirectory(Path.Combine(_game, "winhttp.dll.new")); // prevents the last file from being written
        Assert.ThrowsAny<Exception>(() => Installer().Install());
        Directory.Delete(Path.Combine(_game, "winhttp.dll.new"));
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData("\"libraryfolders\" { \"1\" { \"path\" \"PATH\" \"label\" \"\" \"apps\" { \"977950\" \"2600000000\" } } }")]
    [InlineData("\"LibraryFolders\" { \"TimeNextStatsReport\" \"123\" \"1\" \"PATH\" }")]
    public void Finds_the_game_in_a_Steam_library(string list)
    {
        string steam = Path.Combine(_root, "Steam"), library = Path.Combine(_root, "My games");
        Write(steam, @"steamapps\libraryfolders.vdf", list.Replace("PATH", library.Replace("\\", "\\\\")));
        Assert.Null(SteamLibrary.FindGame(new[] { null!, steam }));
        string game = FakeGame(Path.Combine(library, "steamapps", "common", "ADOFAI"));
        Write(library, @"steamapps\appmanifest_977950.acf", "\"AppState\" { \"appid\" \"977950\" \"installdir\" \"ADOFAI\" }");
        Assert.Equal(game, SteamLibrary.FindGame(new[] { null!, steam }));
    }

    [Theory]
    [InlineData("{\"url\": \"x\", \"tag_name\": \"v1.10.2\", \"name\": \"v9.9.9\"}", "1.10.2")]
    [InlineData("{\"tag_name\":\"nightly\"}", null)]
    [InlineData("{\"message\": \"Not Found\"}", null)]
    [InlineData(null, null)]
    public void Reads_the_latest_release(string json, string version) => Assert.Equal(version, Release.Parse(json)?.ToString());

    [Fact]
    public void A_downloaded_update_knows_its_game_and_is_applied_once()
    {
        string folder = Path.Combine(_root, "update");
        Release.Save(folder, new Version(1, 8, 0), new byte[] { 1 }, "old");
        string path = Release.Save(folder, new Version(1, 9, 0), new byte[] { 2 }, _game);
        Assert.Equal(new[] { path }, Directory.GetFiles(folder, "*.exe"));
        Assert.Equal(_game, Release.TakeRequest(folder));
        Assert.Null(Release.TakeRequest(folder));
    }
}
