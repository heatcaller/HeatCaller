using System.Globalization;

namespace HeatCaller;

/// <summary>
/// The title HeatCaller gives tonight's YouTube broadcast (28 Nov 2026,
/// stream setup plan S5.3): "Upstate Mini Z race night, Thu 13 Nov".
///
/// WHY a rule of its own: the title is also how a broadcast scheduled
/// earlier tonight (S5.16), or one a timed-out insert may have made
/// (S5.12), is found again - so it must come out the same all night. A
/// race night runs 6am to 6am, so at 1am the title still names the
/// evening the night began, not the new calendar day.
/// </summary>
internal static class BroadcastTitle
{
    /// <summary>YouTube refuses a title longer than this.</summary>
    internal const int Longest = 100;

    internal static string For(string? clubName, DateTime nowLocal)
    {
        var night = TonightAtTheTrack.NightOf(nowLocal);
        var date = night.ToString("ddd d MMM", CultureInfo.InvariantCulture);

        // YouTube refuses < and > in a title.
        var club = (clubName ?? string.Empty).Replace("<", string.Empty).Replace(">", string.Empty)
            .Replace('\r', ' ').Replace('\n', ' ').Trim();

        var tail = $" race night, {date}";

        if (club.Length == 0)
        {
            return $"Race night, {date}";
        }

        if (club.Length + tail.Length > Longest)
        {
            club = club[..(Longest - tail.Length)].TrimEnd();
        }

        return club + tail;
    }
}
