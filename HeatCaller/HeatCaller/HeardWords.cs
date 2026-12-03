using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>A car in the race as the human's words are checked against it.</summary>
/// <param name="Transponder">The car.</param>
/// <param name="Name">The name the room hears for its driver.</param>
/// <param name="Place">Where it is now, 1 for the lead.</param>
/// <param name="Laps">Laps it has completed: a slip waits for this to go up.</param>
internal sealed record HeardCar(string Transponder, string Name, int Place, int Laps = 0);

/// <summary>What happens to a place the human gave, checked again now.</summary>
internal enum SlipState
{
    /// <summary>The car hasn't crossed the line since: the human may have called a pass the loop hasn't seen yet.</summary>
    Wait,

    /// <summary>It has crossed the line and the place is still wrong: a card.</summary>
    Show,

    /// <summary>The place is right now, the car has gone, or it waited too long.</summary>
    Drop,
}

/// <summary>
/// What the human's own words mean to the co-announcer (plan phase 2b): the
/// names they said, a card they just covered, a place they got wrong, and
/// the winner named. The words come from speech to text on this PC; the
/// rules are here so they can be tested without a mic.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): without knowing what the human said, the card
/// hands them a name they named a second ago, and the winner counts as named
/// only on a timer. A slip is only ever shown on the card and said in the
/// ear, never to the room: the co-announcer never corrects the human on air.
/// </remarks>
internal static class HeardWords
{
    /// <summary>How long a slip stays on the card.</summary>
    public static readonly TimeSpan SlipShelf = TimeSpan.FromSeconds(15);

    private static readonly string[] OrdinalWords =
    {
        "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
        "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth", "twentieth",
    };

    private static readonly HashSet<string> LeadWords = new(StringComparer.OrdinalIgnoreCase) { "leads", "leading", "lead", "leader" };

    // Words between a name and a place that keep it a claim about where the car is now.
    private static readonly HashSet<string> PlaceLinks = new(StringComparer.OrdinalIgnoreCase)
    {
        "is", "in", "into", "to", "now", "up", "down", "sits", "running", "runs", "moves", "goes", "takes", "has", "the", "back",
    };

    /// <summary>The drivers named in the words, by transponder.</summary>
    public static IReadOnlyList<string> Named(string words, IEnumerable<HeardCar> field) =>
        string.IsNullOrWhiteSpace(words)
            ? Array.Empty<string>()
            : field.Where(c => BoothLive.Says(words, c.Name)).Select(c => c.Transponder).ToList();

    /// <summary>
    /// Whether the human just said what the card says. A driver nobody had
    /// named is covered by saying the name; anything else needs the name and
    /// one of the card's own facts (a place, a number or a word of four letters or more).
    /// </summary>
    public static bool Covers(string words, Nudge nudge)
    {
        if (string.IsNullOrWhiteSpace(words) || !BoothLive.Says(words, nudge.Name))
        {
            return false;
        }

        if (nudge.Kind == NudgeKind.NeverNamed)
        {
            return true;
        }

        var said = Tokens(words).Select(Normal).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Tokens(nudge.Short)
            .Where(t => PlaceOf(t) is not null || t.Any(char.IsDigit) || t.Length >= 4)
            .Select(Normal)
            .Any(said.Contains);
    }

    /// <summary>
    /// The places the human gave that the order doesn't back: a driver's name
    /// then, within four words, a place ("Tom into third", "Mia leads"). A
    /// place with another driver's name before it is that driver's.
    /// </summary>
    public static IReadOnlyList<(HeardCar Car, int SaidPlace)> Slips(string words, IReadOnlyList<HeardCar> field)
    {
        var slips = new List<(HeardCar, int)>();
        if (string.IsNullOrWhiteSpace(words) || field.Count == 0)
        {
            return slips;
        }

        var tokens = Tokens(words).ToList();
        for (int i = 0; i < tokens.Count; i++)
        {
            var car = CarNamedAt(tokens, i, field, out int nameLength);
            if (car is null)
            {
                continue;
            }

            for (int j = i + nameLength; j < tokens.Count && j < i + nameLength + 4; j++)
            {
                if (CarNamedAt(tokens, j, field, out _) is not null)
                {
                    break;
                }

                int? said = LeadWords.Contains(tokens[j]) ? 1 : PlaceOf(tokens[j]);
                if (said is { } place)
                {
                    if (place != car.Place && place <= field.Count)
                    {
                        slips.Add((car, place));
                    }

                    break;
                }

                if (!PlaceLinks.Contains(tokens[j]))
                {
                    break;
                }
            }
        }

        return slips;
    }

    /// <summary>The longest a place the human gave waits for its car to cross the line.</summary>
    public static readonly TimeSpan SlipWaitsAtMost = TimeSpan.FromSeconds(45);

    /// <summary>
    /// A place the human gave, checked again: shown only once the car has
    /// crossed the line since and is still not where they said.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, review of phase 2b): the order only changes when a
    /// car crosses the loop, but the human calls a pass the moment they see
    /// it. Checked at once, "Tom into second" said mid-lap was a slip on the
    /// card and in the ear while the announcer was right.
    /// </remarks>
    public static SlipState SlipNow(HeardCar then, int saidPlace, HeardCar? now, TimeSpan waited)
    {
        if (now is null || now.Place == saidPlace || waited > SlipWaitsAtMost)
        {
            return SlipState.Drop;
        }

        return now.Laps > then.Laps ? SlipState.Show : SlipState.Wait;
    }

    /// <summary>The card for a slip: private, never said to the room.</summary>
    public static Nudge SlipNudge(HeardCar car, int saidPlace, int generation, DateTime nowUtc) => new(
        NudgeKind.HumansSlip,
        $"slip:{generation}:{car.Transponder}:{saidPlace}",
        car.Name,
        $"not {AMainLegs.Ordinal(saidPlace)} - {AMainLegs.Ordinal(car.Place)}",
        $"{car.Name} is {AMainLegs.Ordinal(car.Place)}, not {AMainLegs.Ordinal(saidPlace)}.",
        nowUtc,
        SlipShelf);

    /// <summary>Whether the words name the winner: the winner's name, once the race is over.</summary>
    public static bool NamesWinner(string words, HeardCar? winner) =>
        winner is not null && !string.IsNullOrWhiteSpace(words) && BoothLive.Says(words, winner.Name);

    /// <summary>The mark beside the mic while words are heard: it says they stay on this PC, and whether they are kept.</summary>
    /// <summary>The mark while Whisper loads, which takes a few seconds on the first tick of the night.</summary>
    public const string StartingMark = "Getting ready to hear words...";

    public static string ListeningMark(bool keptForTheNight) => keptForTheNight
        ? "Words heard stay on this PC, kept until 6am."
        : "Words heard stay on this PC and aren't kept.";

    /// <summary>Tonight's names for the recogniser, trimmed, each once.</summary>
    public static IReadOnlyList<string> Grammar(IEnumerable<string> names) =>
        names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>What may come after a name in a call: a place, or the lead or the win.</summary>
    public static IReadOnlyList<string> CallWords { get; } =
        OrdinalWords.Skip(1).Concat(new[] { "leads", "leading", "in the lead", "wins", "wins it", "takes it", "takes the win" }).ToList();

    /// <summary>The small words between a name and a place ("into", "up to").</summary>
    public static IReadOnlyList<string> LinkWords { get; } = PlaceLinks.ToList();

    private static HeardCar? CarNamedAt(List<string> tokens, int at, IReadOnlyList<HeardCar> field, out int length)
    {
        foreach (var car in field.OrderByDescending(c => c.Name.Length))
        {
            var nameTokens = Tokens(car.Name).ToList();
            if (nameTokens.Count > 0
                && at + nameTokens.Count <= tokens.Count
                && nameTokens.Select((t, k) => string.Equals(t, tokens[at + k], StringComparison.OrdinalIgnoreCase)).All(x => x))
            {
                length = nameTokens.Count;
                return car;
            }
        }

        length = 0;
        return null;
    }

    /// <summary>A place word or "3rd", as a number; null for anything else.</summary>
    internal static int? PlaceOf(string token)
    {
        var i = Array.FindIndex(OrdinalWords, w => w.Length > 0 && string.Equals(w, token, StringComparison.OrdinalIgnoreCase));
        if (i > 0)
        {
            return i;
        }

        var m = Regex.Match(token, @"^(\d{1,2})(st|nd|rd|th)$", RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    private static string Normal(string token) => PlaceOf(token) is { } p ? p.ToString() : token;

    private static IEnumerable<string> Tokens(string text) =>
        Regex.Matches(text ?? string.Empty, @"[\p{L}\p{N}']+").Select(m => m.Value.Trim('\''));
}
