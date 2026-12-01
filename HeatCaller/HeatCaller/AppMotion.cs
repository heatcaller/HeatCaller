using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HeatCaller;

/// <summary>
/// Whether Windows' animations are on ("Animation effects" in Settings > Accessibility >
/// Visual effects), 30 Nov 2026, plans/stream-wait-motion-plan.md rule 9.
///
/// WHY. Nothing in the app read it, so someone who turned animations off
/// because motion makes them unwell still got the Stream page's moving line
/// and dots. Off, nothing travels or breathes; colours, words and numbers
/// still change.
///
/// That switch is SPI_GETCLIENTAREAANIMATION. SystemInformation.UIEffectsEnabled
/// reads a different, older one (SPI_GETUIEFFECTS), so it isn't used.
/// Read once, and again whenever Windows says a preference changed.
/// </summary>
internal static class AppMotion
{
    private const uint SpiGetClientAreaAnimation = 0x1042;
    private static bool? _on;
    private static bool _watching;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);

    /// <summary>
    /// Set by a test that needs animations on or off whatever this PC's
    /// switch says; null reads Windows.
    /// WHY (1 Dec 2026, PR 406): the GitHub runner has Animation effects off,
    /// so since D5 Focus never played its stage there and the Focus test that
    /// times the stage failed on every run, while passing on a PC with it on.
    /// </summary>
    internal static bool? ForTests { get; set; }

    /// <summary>Animations on. True when Windows can't be asked.</summary>
    public static bool On
    {
        get
        {
            if (ForTests is { } pinned)
            {
                return pinned;
            }

            if (_on is { } known)
            {
                return known;
            }

            if (!_watching)
            {
                _watching = true;

                try
                {
                    SystemEvents.UserPreferenceChanged += (_, _) => _on = null;
                }
                catch (Exception ex) when (ex is InvalidOperationException or ExternalException)
                {
                    // No window station (a test host): read it once and keep it.
                }
            }

            _on = Read();
            return _on.Value;
        }
    }

    /// <summary>
    /// Whether Focus and Restore animate (D5, 30 Nov 2026, Asher: "Add D5").
    /// WHY: they went still only for Windows' older UI effects switch
    /// (SPI_GETUIEFFECTS), while the Stream page reads Animation effects, the
    /// one Windows 11 shows - so turning Animation effects off stilled the
    /// Stream page but maybe not Focus, though the docs said it did. Either
    /// switch off now stills both.
    /// </summary>
    public static bool FocusMoves(bool uiEffects, bool animations) => uiEffects && animations;

    private static bool Read()
    {
        try
        {
            return !SystemParametersInfo(SpiGetClientAreaAnimation, 0, out var on, 0) || on;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return true;
        }
    }
}
