using System.Text.Json;

namespace HeatCaller;

/// <summary>A press from the iPad Announcer (plans/announcer-tablet-plan.md, section 4).</summary>
/// <param name="Press">sayit, notnow, quiet, takeit, room, correction, arrange, text, contrast, look, ask, holdstart, hold or holdend.</param>
/// <param name="Want">What the press wants: on or off, the move, the setting, or the question's words.</param>
/// <param name="Card">The card's key (banner.key), the talking point's words, or the card being arranged.</param>
/// <param name="Id">The page's own id for this press, so a second send is harmless.</param>
internal sealed record AnnouncerPress(string Press, string? Want, string? Card, string Id);

/// <summary>What became of a press, in words for the iPad.</summary>
internal sealed record AnnouncerPressAnswer(bool Ok, string Message);

/// <summary>
/// The rules for the iPad's presses that don't need the window: reading a
/// press, what on and off mean, and when a held Hold to ask is let go. Pure.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad as a new local screen"): a press says what it
/// wants, never "toggle". PressQuiet flips Quiet and Talk Again, so a bare
/// "quiet" sent again after a dropped answer would undo the first one and let
/// HeatCaller talk to the room again - the worst thing this page could do.
/// </remarks>
internal static class AnnouncerPressRules
{
    /// <summary>Every press the page can send. Anything else is refused.</summary>
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        "sayit", "notnow", "bringback", "quiet", "takeit", "room", "correction", "arrange",
        "text", "contrast", "look", "ask", "holdstart", "hold", "holdend",
    };

    /// <summary>How long a held Hold to ask lasts with no beat from the iPad before the PC lets go by itself.</summary>
    public static readonly TimeSpan HoldBeatLimit = TimeSpan.FromSeconds(1);

    /// <summary>The longest press body read, and the longest question.</summary>
    public const int MaxBody = 4096;
    public const int MaxQuestion = 300;

    /// <summary>What the PC says when the card the iPad saw has gone.</summary>
    public const string CardChanged = "That card had changed. Nothing was said.";

    /// <summary>What the PC says for a press it doesn't know.</summary>
    public const string Unknown = "Unknown press";

    /// <summary>Ask's typing sheet mid-race.</summary>
    public const string AskBetweenRaces = "Ask by typing between races. Mid-race, use Hold to ask.";

    /// <summary>Bring back's caption, and what the PC says when it is too late (6 Dec 2026, Asher, U3).</summary>
    public const string BringBackCaption = "Bring back";
    public const string BringBackGone = "Too late to bring that back.";

    /// <summary>A press from its JSON body, or null for one that isn't a whole press the page could have sent.</summary>
    public static AnnouncerPress? Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBody)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? Read(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

            var press = Read("press")?.Trim().ToLowerInvariant();
            var id = Read("id")?.Trim();

            if (press is null || !Known.Contains(press) || string.IsNullOrEmpty(id) || id.Length > 64)
            {
                return null;
            }

            return new AnnouncerPress(press, Read("want"), Read("card"), id);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"on" is true, "off" is false, anything else null: a press with no clear want does nothing.</summary>
    public static bool? OnOff(string? want) => want?.Trim().ToLowerInvariant() switch
    {
        "on" => true,
        "off" => false,
        _ => null,
    };

    /// <summary>Whether a press needs a want of on or off.</summary>
    public static bool IsSwitch(string press) => press is "quiet" or "takeit" or "room";

    /// <summary>Whether Quiet or You Take It has to be pressed to get what the iPad wants: never when it is already so.</summary>
    public static bool NeedsPress(bool now, bool want) => now != want;

    /// <summary>
    /// Whether a Hold to ask held from the iPad is to be let go: the last
    /// beat (or the start) is a second or more old. A dropped Wi-Fi link or
    /// an iPad that locked mid-hold can then never leave the PC listening.
    /// </summary>
    public static bool HoldLetGo(DateTime lastBeatUtc, DateTime nowUtc) => nowUtc - lastBeatUtc >= HoldBeatLimit;

    /// <summary>The answer as JSON for the page.</summary>
    public static string Json(AnnouncerPressAnswer answer) => JsonSerializer.Serialize(new { ok = answer.Ok, message = answer.Message });
}

/// <summary>
/// The last presses' ids and their answers, so a press sent twice - a retry
/// after an answer the Wi-Fi dropped - is answered with the first answer and
/// never run again. A repeat that comes while the first is still running
/// waits for it. Thread-safe: requests come on the thread pool.
/// </summary>
internal sealed class AnnouncerPressIds
{
    /// <summary>How many ids are kept, and for how long.</summary>
    public const int Keep = 50;
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly LinkedList<(string Id, DateTime AtUtc, TaskCompletionSource<AnnouncerPressAnswer> Answer)> _ids = new();

    /// <summary>
    /// True when this id is new: the caller runs the press and calls
    /// <see cref="Finish"/>. False when it was seen: <paramref name="first"/>
    /// is the first press's answer, finished or still to come.
    /// </summary>
    public bool TryBegin(string id, DateTime nowUtc, out Task<AnnouncerPressAnswer> first)
    {
        lock (_gate)
        {
            while (_ids.First is { } oldest && (nowUtc - oldest.Value.AtUtc > KeepFor || _ids.Count > Keep))
            {
                _ids.RemoveFirst();
            }

            foreach (var seen in _ids)
            {
                if (string.Equals(seen.Id, id, StringComparison.Ordinal))
                {
                    first = seen.Answer.Task;
                    return false;
                }
            }

            var answer = new TaskCompletionSource<AnnouncerPressAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ids.AddLast((id, nowUtc, answer));

            while (_ids.Count > Keep)
            {
                _ids.RemoveFirst();
            }

            first = answer.Task;
            return true;
        }
    }

    /// <summary>The press with this id has its answer.</summary>
    public void Finish(string id, AnnouncerPressAnswer answer)
    {
        lock (_gate)
        {
            foreach (var seen in _ids)
            {
                if (string.Equals(seen.Id, id, StringComparison.Ordinal))
                {
                    seen.Answer.TrySetResult(answer);
                    return;
                }
            }
        }
    }

    /// <summary>Forgets every id (a fresh start of the server).</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _ids.Clear();
        }
    }
}
