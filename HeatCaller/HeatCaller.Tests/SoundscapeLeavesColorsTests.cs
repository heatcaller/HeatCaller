using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// WHY (5 Dec 2026, Asher, from a beta club): applying a soundscape on
/// Sounds → Soundscapes also put the app in that soundscape's look (Classic
/// in Synthwave, Pit Lane in hazard yellow) and asked to restart, so a club
/// that only wanted the sounds lost the colors it had picked on Themes.
/// Sound and colors are separate settings now: a soundscape never touches
/// the app's look, and the look is chosen on Themes alone.
/// </summary>
public sealed class SoundscapeLeavesColorsTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public void Applying_each_built_in_soundscape_keeps_the_club_s_look()
    {
        var settings = AppSettings.Load();
        settings.AppLook = Looks.MidnightKey;
        settings.ThemeMode = 1;
        settings.Save();

        var voice = VoiceSettingsStore.Load();
        var sound = SoundEffectsStore.Load();
        var ambience = AmbienceStore.Load();
        var music = MusicStore.Load();

        foreach (var theme in Theme.CreateBuiltInDefaults())
        {
            ThemeStore.Apply(theme, voice, sound, ambience, music);

            var after = AppSettings.Load();
            Assert.Equal(Looks.MidnightKey, after.AppLook);
            Assert.Equal(1, after.ThemeMode);
        }
    }

    [Fact]
    public void A_soundscape_carries_no_look_of_its_own()
    {
        Assert.Null(typeof(Theme).GetProperty("LookKey"));
        Assert.Null(typeof(Theme).GetMethod("LookFor"));
    }

    [Fact]
    public void A_soundscape_saved_with_a_look_by_an_older_version_still_loads()
    {
        // Versions from 16 Oct to 5 Dec 2026 wrote the look into each
        // soundscape. The file must still load, and its look is ignored.
        var builtIn = Theme.CreateBuiltInDefaults().Single(t => t.Name == "Pit Lane");
        builtIn.IsBuiltIn = false;
        builtIn.Id = Guid.NewGuid().ToString("N");
        builtIn.Name = "Our Pit Lane";

        var node = JsonSerializer.SerializeToNode(new List<Theme> { builtIn })!;
        node[0]!["LookKey"] = "pitlane";
        File.WriteAllText(_data.PathOf("themes.json"), node.ToJsonString());

        var store = ThemeStore.Load();

        Assert.Contains(store.All, t => t.Name == "Our Pit Lane");
    }

    [Fact]
    public void Nothing_on_the_Soundscapes_page_changes_the_app_s_look()
    {
        var page = Source("ThemesControl.cs");

        Assert.DoesNotContain("AppLook", page);
        Assert.DoesNotContain("Looks.", page);
        Assert.DoesNotContain("SoundscapeApplied", page);
        Assert.DoesNotContain("PutOnSoundscapeLook", Source("MainForm.Pages.cs"));
        Assert.False(File.Exists(Path.Combine(AppFolder(), "MainForm.SoundscapeLook.cs")));
    }

    /// <summary>The app's source folder, for checks on how the pieces are wired in.</summary>
    private static string AppFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.True(dir is not null, "Couldn't find the repo root");
        return Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller");
    }

    private static string Source(string file) => File.ReadAllText(Path.Combine(AppFolder(), file));
}
