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
    /// there is one, else safe only for HeatCaller's own tracks. A null track
    /// - music playing that nobody can name - is not safe.
    /// </summary>
    public static bool IsSafe(MusicTrack? track) =>
        track is not null && (track.SafeToStream ?? track.IsBuiltIn);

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
