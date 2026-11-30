namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026) #50: a club's own song whose file name matches
/// one of HeatCaller's titles (Afterglow.mp3, Burnout.mp3, Prime Time.mp3)
/// is listed as Included, and Included alone made it Safe to stream: Yes, so
/// somebody else's recording went out on YouTube. One of ours is now told by
/// the file HeatCaller ships, which keeps its working name.
/// </summary>
public sealed class BugHunt25_StreamMusicTests
{
    private static MusicTrack Included(string file, bool? safe = null) => new()
    {
        Title = MusicStore.TitleForFile(file),
        FilePath = file,
        IsBuiltIn = MusicStore.IsBundledTitle(MusicStore.TitleForFile(file)),
        SafeToStream = safe,
    };

    [Theory]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Afterglow.mp3")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Burnout.mp3")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Prime Time.mp3")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Long Way Home.wav")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Under_the_Lights.mp3")]
    public void A_clubs_own_song_named_like_one_of_ours_is_not_safe_to_stream(string file)
    {
        var track = Included(file);

        // The trap: the title alone lists it as Included.
        Assert.True(track.IsBuiltIn, track.Title);

        Assert.False(StreamMusic.IsOurs(track));
        Assert.False(StreamMusic.IsSafe(track));
        Assert.Equal("No", StreamMusic.Column(track));
        Assert.Equal(1, StreamMusic.LeftOffCount(new[] { track }));
    }

    [Fact]
    public void The_club_can_still_mark_such_a_song_safe()
    {
        Assert.True(StreamMusic.IsSafe(Included(@"C:\Music\Burnout.mp3", safe: true)));
    }

    [Theory]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Podium Song 3.mp3")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\Broadcast Song 1.mp3")]
    [InlineData(@"C:\Users\club\AppData\Roaming\HeatCaller\Music\classic song 4.MP3")]
    [InlineData("Music/Pit Lane Song 2.mp3")]
    public void The_songs_heatcaller_ships_are_safe_until_somebody_says_otherwise(string file)
    {
        var track = Included(file);

        Assert.True(track.IsBuiltIn, track.Title);
        Assert.True(StreamMusic.IsOurs(track));
        Assert.True(StreamMusic.IsSafe(track));
        Assert.False(StreamMusic.IsSafe(Included(file, safe: false)));
    }

    [Fact]
    public void A_shipped_file_name_that_is_not_listed_as_included_is_not_ours()
    {
        Assert.False(StreamMusic.IsOurs(new MusicTrack { Title = "Mine", FilePath = @"C:\Music\Podium Song 3.mp3" }));
        Assert.False(StreamMusic.IsOurs(new MusicTrack { Title = "Burnout", IsBuiltIn = true }));

        // A second copy the library renamed is not the shipped file either.
        Assert.False(StreamMusic.IsOurs(new MusicTrack { Title = "Burnout", FilePath = @"C:\Music\Podium Song 3 (2).mp3", IsBuiltIn = true }));
    }

    /// <summary>
    /// The list in StreamMusic.ShippedFiles is the songs in Assets\Music. A
    /// song added to the app without being added there would be left off
    /// every stream, so this says so at once.
    /// </summary>
    [Fact]
    public void Every_song_in_the_apps_music_folder_is_on_the_shipped_list_and_nothing_else_is()
    {
        var folder = Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "Assets", "Music");
        var onDisk = Directory.GetFiles(folder)
            .Where(MusicStore.IsSupportedAudio)
            .Select(f => Path.GetFileName(f)!)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.NotEmpty(onDisk);
        Assert.Equal(onDisk, StreamMusic.ShippedFiles.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList());

        // And each of them is listed as Included when the library finds it.
        Assert.All(onDisk, name => Assert.True(MusicStore.IsBundledTitle(MusicStore.TitleForFile(name)), name));
    }

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }
}
