namespace HeatCaller;

/// <summary>
/// The heard-and-right mark on drivers' names, as the main window hands it
/// out (2 Dec 2026, co-announcer plan section 10): to Driver Hub's Check
/// Names... and profile dialog, and to the Announcer window's reminder.
/// </summary>
public partial class MainForm
{
    /// <summary>
    /// How the desk hears a name: through NameAsTheRoomHearsIt, as Hear It
    /// and Check Names... say it, in the club's announcer voice.
    /// </summary>
    internal NameEar NameEarForDesk() => new(
        name => _announcer.NameAsTheRoomHearsIt(name),
        () => NameChecks.VoiceKey(_voiceStore.Current));

    /// <summary>The drivers checked in for the race day that is open, as their profiles. Empty without a check-in.</summary>
    private IReadOnlyList<DriverProfile?> DriversCheckedInTonight() =>
        _checkInStore.SnapshotCheckedIn().Select(_profiles.Get).ToList();

    /// <summary>
    /// Opens Check Names... on tonight's drivers, from the Announcer window's
    /// reminder: the names read in the club's voice, That's Right keeping the
    /// mark on each profile.
    /// </summary>
    private void CheckTonightsNames(IWin32Window owner) =>
        NameCheckForm.ShowFor(
            owner,
            DriversCheckedInTonight(),
            text => _announcer.SpeakTest(_announcer.NameAsTheRoomHearsIt(text), _voiceStore.Current.Speed),
            _checkInStore,
            NameEarForDesk(),
            (transponder, mark) => NameChecks.KeepOn(_profiles, transponder, mark));
}
