namespace HeatCaller;

/// <summary>
/// The OBS scene for each part of the night (14 Nov 2026, stream overlay
/// plan 6.1) - see AppSettings.ObsSwitchScenes. Blank leaves OBS alone.
/// </summary>
internal static class ObsScenes
{
    public static string For(AppSettings settings, RaceState state) => (state switch
    {
        RaceState.Staging or RaceState.Countdown => settings.ObsSceneStaging,
        RaceState.Racing => settings.ObsSceneRacing,
        RaceState.Finished => settings.ObsSceneFinished,
        _ => settings.ObsSceneBetween,
    } ?? string.Empty).Trim();

    /// <summary>
    /// The scene to ask OBS for at this part of the night, or blank to leave
    /// OBS alone: only when the club turned scene switching on, never for
    /// practice or a demo, and not while the Stream page holds OBS on Be
    /// right back. One rule for a change of race state and for the OBS link
    /// coming back (see ObsLink.SceneOnReconnect).
    /// </summary>
    public static string ToSend(AppSettings settings, RaceState state, bool practice, bool demo, bool beRightBack) =>
        settings.ObsSwitchScenes && !practice && !demo && !beRightBack ? For(settings, state) : string.Empty;
}
