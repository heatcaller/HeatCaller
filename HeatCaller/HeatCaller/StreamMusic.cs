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
}
