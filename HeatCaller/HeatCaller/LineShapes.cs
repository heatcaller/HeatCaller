namespace HeatCaller;

/// <summary>
/// Which shapes of line the co-announcer has used tonight, by race, so no
/// shape comes round again within three races (plans/co-announcer-plan.md,
/// section 4). Kept beside SaidTonight, which keeps themes rather than shapes.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): "first win of the
/// season, from sixth" is a great line once. By the eighth heat the same
/// shape every race is a catchphrase the regulars say along with the
/// speaker. SaidTonight stops a theme coming back; nothing stopped the same
/// wording coming back with a different driver in it.
/// </remarks>
internal sealed class LineShapes
{
    /// <summary>A shape used in one race rests for this many races after it.</summary>
    public const int RestRaces = 3;

    private readonly Dictionary<string, int> _lastRace = new(StringComparer.Ordinal);

    /// <summary>True when the shape may be used in race <paramref name="race"/> (the night's race count, from 1).</summary>
    public bool MayUse(string shape, int race) =>
        !_lastRace.TryGetValue(shape, out var last) || race - last > RestRaces || race < last;

    /// <summary>Records that the shape was used in race <paramref name="race"/>.</summary>
    public void Used(string shape, int race) => _lastRace[shape] = race;

    /// <summary>The first of the shapes that may be used in this race, or null when every one is resting.</summary>
    public string? FirstFree(IEnumerable<string> shapes, int race) =>
        shapes.FirstOrDefault(shape => MayUse(shape, race));

    /// <summary>What has been used, for keeping across a restart.</summary>
    public IReadOnlyDictionary<string, int> Snapshot() => new Dictionary<string, int>(_lastRace, StringComparer.Ordinal);

    /// <summary>Puts back what a snapshot kept. A new night starts with an empty ledger.</summary>
    public void Restore(IReadOnlyDictionary<string, int>? saved)
    {
        _lastRace.Clear();

        if (saved is null)
        {
            return;
        }

        foreach (var (shape, race) in saved)
        {
            _lastRace[shape] = race;
        }
    }
}
