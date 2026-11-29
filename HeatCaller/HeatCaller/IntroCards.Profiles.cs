namespace HeatCaller;

/// <summary>The driver introductions' cards, made from the grid and the drivers' profiles.</summary>
internal static class IntroCardsFromProfiles
{
    /// <summary>
    /// One driver's card: the names the introductions use, and their photo -
    /// unless their profile keeps it off the Big Screen (a young driver, say),
    /// when the card shows their name with their initials instead.
    /// </summary>
    /// <param name="car">The car they are in tonight, for its livery on the card - null for none, or when the club keeps liveries off the cards.</param>
    internal static IntroCard CardFor(IntroDriver driver, DriverProfile? profile, Car? car = null) =>
        new(
            driver.Transponder,
            driver.SpokenName,
            driver.ScreenName,
            PhotoFor(profile),
            driver.Number,
            driver.Hometown,
            driver.Slot,
            // As typed: a screen shows the brand; only the voice leaves it out.
            car is null ? string.Empty : CarLivery.Screen(car.Livery, car.LiveryColours),
            car is null ? Array.Empty<string>() : CarLivery.CleanColours(car.LiveryColours));

    /// <summary>The photo the Big Screen may show for this driver, or empty.</summary>
    internal static string PhotoFor(DriverProfile? profile) =>
        profile is null || profile.NoPhotoOnBigScreen ? string.Empty : profile.PhotoFileName ?? string.Empty;
}
