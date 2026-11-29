using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>One colour a car's paint can be picked in: the word the announcer says, and how a screen draws it.</summary>
/// <param name="Name">As it is stored and said - "light blue".</param>
/// <param name="Hex">How a screen draws it - "#5AB4F0".</param>
public sealed record LiveryColour(string Name, string Hex);

/// <summary>
/// A car's livery - how it is painted - as the announcer says it and the
/// screens show it (28 Nov 2026, asked for by Asher: "add a new field for a
/// car in the system, livery. driver introductions should reference this
/// and other race calls").
///
/// TWO PARTS. The words somebody typed ("matte black with green flames"),
/// and up to three colours picked from a fixed list. The colours are a list
/// rather than a colour picker so that every one of them has a word the
/// voice can say and a fixed colour a screen can draw, and so two cars both
/// "red" are the same red on the Big Screen.
///
/// A DESCRIPTION, NEVER A NAME. What is handed to the voice is always
/// something to say after "in" - "in red and gold", "in matte black with
/// green flames" - never a second name for the car. The recap facts keep
/// a car to one name on purpose (see RaceCar in CommentaryRaceFacts), and a
/// livery read as a name would be the second.
///
/// NO BRANDS ON THE PA (decision 3). Paint is often a brand's - "Monster
/// Energy", "Gulf", "Martini" - and the club has sponsors who pay to be
/// said. When the typed words name a brand that is not one of the club's
/// sponsors or the driver's own, the voice is given the colours instead, or
/// nothing about the paint. Screens still show what was typed.
///
/// Pure: every rule here is a table test.
/// </summary>
internal static class CarLivery
{
    /// <summary>The longest livery a car can have, in characters - the same as a bodyshell on the phone.</summary>
    internal const int MaxText = 60;

    /// <summary>The most colours a car can be picked in. Three says "red, white and blue"; four is a list.</summary>
    internal const int MaxColours = 3;

    /// <summary>
    /// The colours a livery is picked from, in the order the picker shows
    /// them. Deliberately the colours people call paint by at the track,
    /// not a designer's palette: "teal" and "maroon" are not words the room
    /// uses for a car.
    /// </summary>
    internal static readonly IReadOnlyList<LiveryColour> Palette = new[]
    {
        new LiveryColour("red", "#D7263D"),
        new LiveryColour("orange", "#F46B1E"),
        new LiveryColour("yellow", "#F7D02C"),
        new LiveryColour("green", "#2BA84A"),
        new LiveryColour("light blue", "#5AB4F0"),
        new LiveryColour("blue", "#1F4FD1"),
        new LiveryColour("purple", "#7B3FBF"),
        new LiveryColour("pink", "#F06BB4"),
        new LiveryColour("black", "#1A1A1A"),
        new LiveryColour("white", "#F5F5F5"),
        new LiveryColour("silver", "#B8BEC6"),
        new LiveryColour("gold", "#D4A72C"),
    };

    /// <summary>A palette colour by name, ignoring case and spaces at the ends; null for anything not on the list.</summary>
    internal static LiveryColour? Colour(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : Palette.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A car's colours as they should be kept: only names on the palette,
    /// each once, in the order given, at most <see cref="MaxColours"/>. What
    /// a hand-edited file or a phone sends is put through this, so nothing
    /// further along meets a colour with no word or no hex.
    /// </summary>
    internal static List<string> CleanColours(IEnumerable<string?>? names) =>
        (names ?? Enumerable.Empty<string?>())
            .Select(Colour)
            .Where(c => c is not null)
            .Select(c => c!.Name)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxColours)
            .ToList();

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// The typed words as they should be kept: one line, no control
    /// characters or brackets (the voice reads this; a bracket could pass for
    /// an audio tag), spaces collapsed, at most <see cref="MaxText"/>.
    /// </summary>
    internal static string CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var kept = new string(text
            .Select(ch => char.IsControl(ch) ? ' ' : ch)
            .Where(ch => ch is not ('[' or ']' or '{' or '}' or '<' or '>'))
            .ToArray());

        var cleaned = Whitespace.Replace(kept, " ").Trim();

        if (cleaned.Length > MaxText)
        {
            var cut = MaxText;

            if (char.IsHighSurrogate(cleaned[cut - 1]))
            {
                cut--;
            }

            cleaned = cleaned[..cut].TrimEnd();
        }

        return cleaned;
    }

    /// <summary>"red", "red and gold", "red, white and blue" - or empty.</summary>
    internal static string ColourWords(IEnumerable<string?>? colours)
    {
        var names = CleanColours(colours);

        return names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }

    /// <summary>
    /// What the voice is given for a car's paint - something to say after
    /// "in": the typed words when there are some and they name no brand the
    /// club hasn't allowed, otherwise the colours, otherwise empty.
    /// </summary>
    /// <param name="text">The typed livery.</param>
    /// <param name="colours">The picked colours.</param>
    /// <param name="allowedNames">Names that may be said though they are brands - the club's sponsors and the driver's own.</param>
    internal static string Spoken(string? text, IEnumerable<string?>? colours, IEnumerable<string?>? allowedNames = null)
    {
        var words = CleanText(text);

        if (words.Length > 0 && BrandIn(words, allowedNames) is null && !IsRude(words))
        {
            return words;
        }

        return ColourWords(colours);
    }

    /// <summary>What a screen shows for a car's paint: the typed words as typed, otherwise the colours ("Red and gold"), otherwise empty.</summary>
    internal static string Screen(string? text, IEnumerable<string?>? colours)
    {
        var words = CleanText(text);

        // A brand is shown as typed; a rude word isn't shown at all - the
        // Big Screen faces the same room the voice does.
        if (words.Length > 0 && !IsRude(words))
        {
            return words;
        }

        var said = ColourWords(colours);

        return said.Length == 0 ? said : char.ToUpperInvariant(said[0]) + said[1..];
    }

    /// <summary>
    /// Whether the words have a rude one in them, as a whole word, any case
    /// (28 Nov 2026, asked for by Asher: "any swear filtering"). The relay's
    /// list for crew names (CREW_RUDE in driverasks.ts), which turns a rude
    /// livery away on the phone; this is the same list for one typed at the
    /// desk, so the voice says the colours and the screens show them instead.
    /// Not every rude word there is - the club is the real check - but the
    /// ones a junior typing on a phone reaches for first. Kept clean even
    /// with the sailor-mouth dial up: a livery is said in every call, not
    /// only on the recap show.
    /// </summary>
    internal static bool IsRude(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && WordSplit.Split(text.ToLowerInvariant()).Any(w => w.Length > 0 && RudeWords.Contains(w));

    private static readonly Regex WordSplit = new(@"[^\p{L}\p{M}]+", RegexOptions.Compiled);

    /// <summary>The relay's CREW_RUDE, word for word - see IsRude.</summary>
    internal static readonly IReadOnlySet<string> RudeWords = new HashSet<string>(StringComparer.Ordinal)
    {
        "poo", "poos", "pooey", "poop", "poops", "poopy", "poopypants", "poopyhead", "fart", "farts", "farty", "farting", "farted",
        "bum", "bums", "bumhole", "butt", "butthole", "turd", "turds", "piss", "pissed", "pissing",
        "shit", "shits", "shite", "shitty", "crap", "crappy", "fuck", "fucks", "fucking", "fucker", "cunt", "twat",
        "wank", "wanker", "bollocks", "bastard", "bitch", "dickhead", "cock", "prick", "arse", "arsehole", "ass", "asshole",
        "tits", "knob", "knobhead", "slag", "boobs",
    };

    /// <summary>
    /// The first brand <paramref name="text"/> names that is not allowed, or
    /// null. Matched as whole words, ignoring case, so "Shellfish blue" is
    /// not "Shell". A brand the club allows - a
    /// sponsor, or the driver's own sponsor - is fine wherever it is named,
    /// including inside a longer sponsor name ("Red Bull" is allowed when
    /// "Red Bull Racing Shop" is a sponsor).
    /// </summary>
    internal static string? BrandIn(string? text, IEnumerable<string?>? allowedNames = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var allowed = (allowedNames ?? Enumerable.Empty<string?>())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!.Trim())
            .ToList();

        foreach (var (brand, pattern) in BrandPatterns.Value)
        {
            if (!pattern.IsMatch(text))
            {
                continue;
            }

            // A sponsor's name is checked ignoring case whichever list the
            // brand is on: "shell" in a sponsor called "SHELL GARAGE" allows it.
            if (allowed.Any(a => Loose(brand).IsMatch(a)))
            {
                continue;
            }

            return brand;
        }

        return null;
    }

    /// <summary>Every brand's pattern, made once - this runs on the voice thread for every line with a livery.</summary>
    private static readonly Lazy<IReadOnlyList<(string Brand, Regex Pattern)>> BrandPatterns = new(() =>
        Brands!.Select(b => (b, Loose(b)))
            .Concat(CapitalisedBrands!.Select(b => (b, Pattern(b, ignoreCase: false))))
            .ToList());

    private static Regex Loose(string word) => Pattern(word, ignoreCase: true);

    private static Regex Pattern(string word, bool ignoreCase) =>
        new($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word).Replace(@"\ ", @"[\s-]*")}(?![\p{{L}}\p{{N}}])",
            (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.CultureInvariant);

    /// <summary>
    /// Brands that are also ordinary words, so only a capital makes them the
    /// brand: "Shell yellow" is the oil company, "red shell" is a bodyshell;
    /// "Fox" is the clothing, "fox orange" a colour. A livery that starts with
    /// one of these words is taken as the brand - the voice then says the
    /// colours, which is never wrong, only plainer.
    /// </summary>
    internal static readonly IReadOnlyList<string> CapitalisedBrands = new[]
    {
        "Monster", "Shell", "Total", "Elf", "West", "Camel", "Fox", "Corona", "Alpine", "Orion", "Associated", "Puma",
    };

    /// <summary>
    /// Brands whose colours a car is often painted in. Not every brand there
    /// is - a list that tried would catch ordinary words - but the ones a
    /// livery is actually named after at an RC track: drinks, oil and fuel,
    /// tobacco and the big racing teams, and the RC makers themselves (a
    /// "Tamiya livery" is still an advert for somebody who isn't paying).
    /// Two-word brands match with or without the space or a hyphen.
    /// </summary>
    internal static readonly IReadOnlyList<string> Brands = new[]
    {
        // Drinks
        "Monster Energy", "Red Bull", "Rockstar", "Coca-Cola", "Coca Cola", "Coke", "Pepsi", "Mountain Dew",
        "Gatorade", "Martini", "Heineken", "Budweiser", "Jägermeister", "Jagermeister", "Guinness",
        // Oil and fuel
        "Gulf", "Castrol", "Mobil 1", "Mobil", "Pennzoil", "Valvoline", "Texaco", "Esso", "Motul",
        "Petronas", "STP", "Sunoco", "BP",
        // Tobacco
        "Marlboro", "Rothmans", "Lucky Strike", "JPS", "John Player", "Mild Seven", "Gauloises",
        // Racing teams, carmakers and their badges
        "Ferrari", "McLaren", "Porsche", "Lamborghini", "Mercedes", "AMG", "BMW", "Audi", "Ford", "Toyota", "Nissan",
        "Honda", "Subaru", "Mazda", "Chevrolet", "Chevy", "Dodge", "Mopar", "Lotus", "Aston Martin",
        "Williams", "Penske", "Hendrick", "Gibbs", "Ganassi", "Andretti",
        // Other brands seen on race cars
        "Nike", "Adidas", "Oakley", "Alpinestars", "Brembo", "Michelin", "Pirelli", "Goodyear",
        "Bridgestone", "Hankook", "Yokohama", "Falken", "NOS", "Hot Wheels", "Lego", "DHL", "UPS", "FedEx",
        "Sparco", "Recaro", "Rolex", "Tag Heuer", "Hugo Boss", "Vodafone", "Pizza Hut", "Domino's", "Dominos",
        // RC makers
        "Tamiya", "Kyosho", "Traxxas", "Team Associated", "Losi", "HPI", "Arrma", "Xray", "Mugen",
        "Yokomo", "Schumacher", "Serpent", "Tekno", "Axial", "Redcat", "Hobbywing", "Reedy", "Pro-Line",
        "Proline", "JConcepts", "Mini-Z",
    };
}
