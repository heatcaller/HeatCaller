namespace HeatCaller;

/// <summary>
/// Which HeatCaller this build is, and every name that keeps it apart from
/// the beta on the same PC and the same GitHub account.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher): "this would be a 2.0 change. I don't want it
/// mingling with [main] during the beta." 2.0 is built on the <c>next</c>
/// branch. Before this file, a 2.0 build shared everything with the beta:
/// it would have installed over the beta (same Velopack id), updated itself
/// from the beta's public feed (or, published there, pushed 2.0 onto every
/// beta club), read and rewritten the beta's data folder, results, backups
/// and OBS scene collection, and been refused a start while the beta was
/// open (same single-instance lock).
///
/// Every one of those names is here, and only here, so that the day 2.0
/// replaces the beta is one revert of the commit that made this file
/// (plans/co-announcer-plan.md, section 19). pack.cmd cannot read C#, so it
/// carries its own copy of PackId, PackTitle and the channel;
/// NextEditionTests holds the two together.
///
/// Leave this file as it is on <c>main</c>'s side of a merge: <c>main</c>
/// has no Edition, and its values are the beta's.
/// </remarks>
public static class Edition
{
    /// <summary>True on the <c>next</c> branch: a 2.0 preview build, not the beta.</summary>
    /// <remarks>A property, not a const, so code after an <c>if (Edition.IsNext)</c> doesn't warn as unreachable.</remarks>
    public static bool IsNext => true;

    /// <summary>The name of the folder under %AppData% and %LocalAppData%. The beta's is "HeatCaller".</summary>
    public const string FolderName = "HeatCaller-Next";

    /// <summary>The results folder in Documents. The beta's is "HeatCaller Results".</summary>
    public const string ResultsFolderName = "HeatCaller Next Results";

    /// <summary>The backups folder in Documents and in a cloud folder. The beta's is "HeatCaller Backups".</summary>
    public const string BackupsFolderName = "HeatCaller Next Backups";

    /// <summary>The one-copy-at-a-time lock. The beta's is Local\HeatCaller.</summary>
    public const string SingleInstanceName = @"Local\HeatCaller-Next";

    /// <summary>
    /// Where installed builds look for updates. Blank: a 2.0 preview never
    /// updates itself, and above all never from the beta's public feed,
    /// heatcaller/HeatCaller-releases.
    /// </summary>
    public const string UpdateFeedUrl = "";

    /// <summary>The Velopack channel. The beta's is "beta".</summary>
    public const string UpdateChannel = "next";

    /// <summary>The Velopack package id, as in pack.cmd. The beta's is HeatCallerApp.</summary>
    public const string PackId = "HeatCallerNext";

    /// <summary>The name the installer and Windows show, as in pack.cmd.</summary>
    public const string PackTitle = "HeatCaller 2.0 Preview";

    /// <summary>HeatCaller's own OBS scene collection. The beta's is "HeatCaller".</summary>
    public const string ObsCollection = "HeatCaller Next";

    /// <summary>
    /// The word before the version on the splash screen, About and the logs
    /// ("PREVIEW 2.0.0"). The beta's is "BETA".
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, Asher: "Yes, change it"): the preview's title bar read
    /// "HeatCaller - BETA 2.0.0", the beta's own wording, so a preview window
    /// beside the beta's was easy to take for the beta.
    /// </remarks>
    public const string Stage = "PREVIEW";

    /// <summary>The title bar. The beta's is "HeatCaller - BETA &lt;version&gt;".</summary>
    public const string WindowName = "HeatCaller 2.0 Preview";

    /// <summary>
    /// The 2.0 preview's name for a folder the beta calls "HeatCaller ..." in
    /// Documents or beside the data folder: "HeatCaller Backups" becomes
    /// "HeatCaller Next Backups", "HeatCaller Race Audio" becomes "HeatCaller
    /// Next Race Audio". Any other name is left as it is.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, setting up next): the backups, results, previews and
    /// race-audio folders are each typed into the code where they are used
    /// (BackupService, RaceControlControl, MainForm.Commentary, RaceAudioStore),
    /// so a 2.0 preview backed up into the beta's own backups folder, where
    /// pruning would delete the beta's backups to make room. They all pass
    /// through Rehearsal.DocumentsFolder, which now passes them through this,
    /// so a folder a future main merge adds is covered without a change here.
    /// </remarks>
    public static string DocumentsName(string betaName) =>
        betaName.StartsWith(BetaPrefix, StringComparison.Ordinal) && !betaName.StartsWith(NextPrefix, StringComparison.Ordinal)
            ? NextPrefix + betaName[BetaPrefix.Length..]
            : betaName;

    private const string BetaPrefix = "HeatCaller ";

    private const string NextPrefix = "HeatCaller Next ";
}
