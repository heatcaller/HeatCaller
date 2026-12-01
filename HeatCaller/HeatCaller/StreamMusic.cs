namespace HeatCaller;

/// <summary>
/// Which music goes on the stream (28 Nov 2026, stream setup plan S9.4 and
/// S10.1, decision 8: "Leave music not marked Safe to stream off the
/// stream? Yes").
///
/// WHY: a club's own music files are almost always somebody else's
/// recordings, and recorded music on a live stream sets off YouTube's
/// Content ID - the stream is muted or stopped, and strikes can take the
/// channel's live streaming away. HeatCaller's own beds (Neon Drive, the
/// Broadcast, Pit Lane and Classic songs) are ours to stream. So a track
/// is safe only when it is one of ours or somebody ticked Safe to stream
/// for it; the room still hears everything.
///
/// Pure rules, away from any window, so the Stream page and the stream mix
/// agree and the tests can say so.
/// </summary>
internal static class StreamMusic
{
    /// <summary>
    /// Whether this track goes into the stream mix: the club's own tick when
    /// there is one, else safe only for HeatCaller's own tracks (IsOurs). A null track
    /// - music playing that nobody can name - is not safe.
    /// </summary>
    public static bool IsSafe(MusicTrack? track) =>
        track is not null && (track.SafeToStream ?? IsOurs(track));

    /// <summary>
    /// The songs HeatCaller ships, by the file name each one ships under
    /// (Assets\Music beside the app; the music library copies them into the
    /// club's music folder under the same names).
    /// </summary>
    internal static readonly IReadOnlySet<string> ShippedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Broadcast Song 1.mp3", "Broadcast Song 2.mp3", "Broadcast Song 3.mp3", "Broadcast Song 4.mp3",
        "Classic Song 1.mp3", "Classic Song 3.mp3", "Classic Song 4.mp3",
        "Pit Lane Song 1.mp3", "Pit Lane Song 2.mp3", "Pit Lane Song 3.mp3", "Pit Lane Song 4.mp3",
        "Podium Song 1.mp3", "Podium Song 2.mp3", "Podium Song 3.mp3", "Podium Song 4.mp3",
    };

    /// <summary>
    /// Whether this track is one of HeatCaller's own songs: listed as
    /// Included AND its file is one HeatCaller ships.
    /// WHY (29 Nov 2026, bug hunt 25 #50): Included (IsBuiltIn) is given by
    /// the title alone, so a club's own Afterglow.mp3, Burnout.mp3 or Prime
    /// Time.mp3 - somebody else's recording that happens to share a name
    /// with one of ours - was listed Included, showed Safe to stream: Yes
    /// and went out on YouTube, which is the Content ID strike this rule is
    /// here to stop. The shipped files keep their working names (Podium Song
    /// 3.mp3 plays as "Burnout"), so the file name tells ours from theirs.
    /// A song HeatCaller no longer ships is not safe until somebody marks it.
    /// </summary>
    internal static bool IsOurs(MusicTrack track)
    {
        if (!track.IsBuiltIn || string.IsNullOrWhiteSpace(track.FilePath))
        {
            return false;
        }

        try
        {
            return ShippedFiles.Contains(Path.GetFileName(track.FilePath.Trim()));
        }
        catch (ArgumentException)
        {
            // A path that cannot be named is not one of ours.
            return false;
        }
    }

    /// <summary>
    /// The tracks the music player plays from this library: the soundscape's
    /// own when theme music is on and it has some here, else the ones ticked
    /// in My music. One rule for the player (MusicPlayer.PlayableIdsLocked)
    /// and for the Stream page's count of songs left off.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P9): the Stream page counted songs not
    /// safe to stream across the whole library, unticked songs and songs
    /// theme music never plays among them, so "12 songs won't go on the
    /// stream" could be said of a night whose every playing song was safe.
    /// </remarks>
    public static IEnumerable<MusicTrack> TracksThePlayerPlays(IReadOnlyList<MusicTrack> library, bool playThemeMusic, ThemeMusicSource? theme)
    {
        var themeTracks = playThemeMusic && theme is not null ? theme.TracksIn(library) : new List<MusicTrack>();
        return themeTracks.Count > 0 ? themeTracks : library.Where(t => t.Enabled);
    }

    /// <summary>How many of these tracks won't go on the stream. Only the tracks that can play count - pass the enabled ones.</summary>
    public static int LeftOffCount(IEnumerable<MusicTrack?>? tracks) =>
        tracks?.Count(t => t is not null && !IsSafe(t)) ?? 0;

    /// <summary>
    /// The Stream page's line for the songs left off: "4 songs won't go on
    /// the stream (not marked safe to stream)", or null when every song is
    /// safe and there is nothing to say.
    /// </summary>
    public static string? LeftOffWords(int count) =>
        count <= 0
            ? null
            : $"{Plural.Of(count, "song")} won't go on the stream (not marked safe to stream)";

    /// <summary><see cref="LeftOffWords(int)"/> for the tracks the music player would play.</summary>
    public static string? LeftOffWords(IEnumerable<MusicTrack?>? tracks) => LeftOffWords(LeftOffCount(tracks));

    /// <summary>The Music page's Safe to stream column for a track: "Yes" or "No".</summary>
    public static string Column(MusicTrack track) => IsSafe(track) ? "Yes" : "No";

    /// <summary>The Music page's line under the library saying what the Safe to stream column does.</summary>
    public const string Hint =
        "Safe to stream: a song marked Yes goes on the stream's sound for YouTube; one marked No plays in the room only. "
        + "HeatCaller's own songs are Yes. Mark your own Yes only if you have the right to stream it.";

    /// <summary>
    /// What Safe to Stream Yes / No sets the selected tracks to: all of them
    /// No when every one is Yes now, else all of them Yes - so one press
    /// always leaves them agreeing, and a second press undoes the first.
    /// </summary>
    public static bool NextSafeToStream(IEnumerable<MusicTrack> selected) => !selected.All(IsSafe);

    /// <summary>Sets the Safe to stream tick on these tracks, by <see cref="NextSafeToStream"/>. Returns what they were set to.</summary>
    public static bool ToggleSafeToStream(IReadOnlyList<MusicTrack> selected)
    {
        var to = NextSafeToStream(selected);

        foreach (var track in selected)
        {
            track.SafeToStream = to;
        }

        return to;
    }

    /// <summary>The Music page's status line after the press.</summary>
    public static string ToggledWords(int count, bool safe) =>
        count == 1
            ? safe ? "Marked safe to stream - it goes on the stream's sound." : "Marked not safe to stream - it plays in the room only."
            : safe ? $"{count} songs marked safe to stream." : $"{count} songs marked not safe to stream - they play in the room only.";
}

/// <summary>
/// Which of the club's other sound files go on the stream (28 Nov 2026,
/// stream setup plan S9.4 and decision 8, asked for as a follow-up: "the
/// club's own sound kept off the stream too").
///
/// WHY: the music library was not the only way a club's recordings reached
/// the stream. Show music (ShowTreatment), imaging pieces (BroadcastImaging),
/// effect files (SoundPacks, the start and finish sounds) and crowd layers
/// can all be files the club chose, and a finish sound that is thirty
/// seconds of a hit song is as much a Content ID strike as a playlist. The
/// rule has the same shape as StreamMusic.IsSafe: HeatCaller's own files -
/// everything shipped under Assets beside the app, the Classic pack and the
/// bundled imaging among them - are safe; a file the club added is not,
/// unless the club marked it Safe to stream (AppSettings.StreamSafeFiles).
/// The room hears every one of them as before; the announcer's spoken lines
/// are not files of this kind and always go on.
/// </summary>
internal static class StreamFiles
{
    /// <summary>Where HeatCaller's own sounds are shipped: Assets beside the app.</summary>
    internal static string BundledRoot => Path.Combine(AppContext.BaseDirectory, "Assets");

    /// <summary>The files the club marked Safe to stream - set by MainForm to read its settings. Null: none.</summary>
    internal static Func<IReadOnlyCollection<string>?>? MarkedSafe { get; set; }

    /// <summary>
    /// Whether this file may go on the stream: one HeatCaller shipped, or
    /// one the club marked. No file - or one that cannot be named - is not.
    /// </summary>
    internal static bool IsSafe(string? path) => IsSafe(path, BundledRoot, Marked());

    /// <summary>The rule itself, for the tests.</summary>
    internal static bool IsSafe(string? path, string bundledRoot, IEnumerable<string>? marked)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string full;

        try
        {
            full = Path.GetFullPath(path);
        }
        catch
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(bundledRoot))
        {
            try
            {
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledRoot)) + Path.DirectorySeparatorChar;

                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch
            {
                // A root that cannot be named: only the club's marks count.
            }
        }

        foreach (var mark in marked ?? Array.Empty<string>())
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(mark) && string.Equals(Path.GetFullPath(mark), full, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch
            {
                // A mark that is not a path is not a mark.
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a sound from this file is played off the stream - asked once,
    /// as it starts. False straight away while the stream mix is switched
    /// off, so nothing the room plays pays for the question on a night
    /// without one. A sound already playing when the stream mix is switched
    /// on is not asked again, so it stays on the stream until it ends.
    /// </summary>
    internal static bool LeaveOff(string? path) => StreamMix.SwitchedOn && !IsSafe(path);

    // ---- Marking them (28 Nov 2026, stream setup plan S9.4, look-back) ----
    //
    // WHY: the rule above was in, but only the Music page had a way to mark
    // anything, so a club's own imaging piece, effect file or crowd layer
    // could never go on the stream however sure the club was of its rights.
    // Each page that takes a club file now has Safe to Stream Yes / No, which
    // works the same way as the Music page's (StreamMusic.ToggleSafeToStream).

    /// <summary>Saves the club's marks - set by MainForm to write its settings. Null: nothing is saved.</summary>
    internal static Action<List<string>>? SaveMarked { get; set; }

    /// <summary>A file of the club's, not one HeatCaller shipped: the only kind a mark changes.</summary>
    internal static bool IsTheClubs(string? path, string bundledRoot) =>
        !string.IsNullOrWhiteSpace(path) && !IsSafe(path, bundledRoot, null);

    /// <summary>A page's Stream column: "Yes" or "No". No file at all is HeatCaller's own sound, so "Yes".</summary>
    internal static string Column(string? path, string bundledRoot, IEnumerable<string>? marked) =>
        string.IsNullOrWhiteSpace(path) || IsSafe(path, bundledRoot, marked) ? "Yes" : "No";

    /// <inheritdoc cref="Column(string?, string, IEnumerable{string}?)"/>
    internal static string Column(string? path) => Column(path, BundledRoot, Marked());

    /// <summary>A button that shows the state in its own caption, where a page has no list: "Stream: Yes".</summary>
    internal static string Caption(string? path) => "Stream: " + Column(path);

    /// <summary>The longest <see cref="Caption"/> can be, for a button held at one width.</summary>
    internal const string WidestCaption = "Stream: Yes";

    /// <summary>
    /// The marks after Safe to Stream Yes / No on these files: all of the
    /// club's ones marked when any is not, else all unmarked - so one press
    /// always leaves them agreeing and a second undoes the first, like the
    /// Music page. HeatCaller's own files are left out: they are always safe.
    /// Safe is null when none of the files is the club's, and nothing changed.
    /// </summary>
    internal static (List<string> Marks, bool? Safe) Toggle(IEnumerable<string>? marks, IEnumerable<string?> paths, string bundledRoot)
    {
        var now = (marks ?? Array.Empty<string>()).Where(m => !string.IsNullOrWhiteSpace(m)).ToList();
        var club = paths.Where(p => IsTheClubs(p, bundledRoot)).Select(p => p!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (club.Count == 0)
        {
            return (now, null);
        }

        var to = !club.All(p => IsSafe(p, bundledRoot, now));

        bool Same(string mark, string path)
        {
            try
            {
                return string.Equals(Path.GetFullPath(mark), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        if (to)
        {
            now.AddRange(club.Where(p => !now.Any(m => Same(m, p))).Select(p =>
            {
                try
                {
                    return Path.GetFullPath(p);
                }
                catch
                {
                    return p;
                }
            }));
        }
        else
        {
            now.RemoveAll(m => club.Any(p => Same(m, p)));
        }

        return (now, to);
    }

    /// <summary>
    /// The marks without these files. WHY: the show music's opener, bed and
    /// sting are copied in under the same names each time, so a Yes given to
    /// one song would pass to the next one chosen - the very Content ID case
    /// the mark is there to stop. A file replaced or removed loses its mark.
    /// </summary>
    internal static List<string> Without(IEnumerable<string>? marks, IEnumerable<string?> paths)
    {
        var gone = paths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();

        static string Full(string path)
        {
            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return path;
            }
        }

        return (marks ?? Array.Empty<string>())
            .Where(m => !string.IsNullOrWhiteSpace(m) && !gone.Any(p => string.Equals(Full(m), Full(p), StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>Drops these files' marks and saves, when any of them had one.</summary>
    internal static void Forget(IEnumerable<string?> paths)
    {
        var before = Marked()?.ToList() ?? new List<string>();
        var after = Without(before, paths);

        if (after.Count != before.Count)
        {
            SaveMarked?.Invoke(after);
        }
    }

    /// <summary>The page's status line after the press.</summary>
    internal static string ToggledWords(int count, bool? safe) =>
        safe switch
        {
            null => "HeatCaller's own sounds always go on the stream; only the club's own files need marking.",
            true => count == 1 ? "Marked safe to stream - it goes on the stream's sound." : $"{count} files marked safe to stream.",
            false => count == 1 ? "Marked not safe to stream - it plays in the room only." : $"{count} files marked not safe to stream - they play in the room only.",
        };

    /// <summary>The hint beside a page's Safe to Stream Yes / No.</summary>
    internal const string Hint =
        "Stream: a club file marked Yes goes on the stream's sound for YouTube; one marked No plays in the room only. "
        + "HeatCaller's own sounds are Yes. Mark your own Yes only if you have the right to stream it.";

    /// <summary>
    /// Safe to Stream Yes / No, for a page: toggles these files' marks,
    /// saves them and says what happened.
    /// </summary>
    internal static string ToggleAndSave(IEnumerable<string?> paths)
    {
        var list = paths.ToList();
        var (marks, safe) = Toggle(Marked(), list, BundledRoot);
        var count = list.Where(p => IsTheClubs(p, BundledRoot)).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        if (safe is not null)
        {
            SaveMarked?.Invoke(marks);
        }

        return ToggledWords(count, safe);
    }

    private static IReadOnlyCollection<string>? Marked()
    {
        try
        {
            return MarkedSafe?.Invoke();
        }
        catch
        {
            return null;
        }
    }
}
