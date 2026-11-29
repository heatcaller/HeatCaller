using System.Diagnostics;
using Microsoft.Win32;

namespace HeatCaller;

/// <summary>
/// START OBS FROM HEATCALLER (29 Nov 2026, Asher: "set up obs worked ... I
/// took waiting a few seconds after launching obs for it to work. can we
/// automatically launch obs?"). Before, with OBS closed the Stream page said
/// "Nothing is answering" and left the director to find OBS, start it, then
/// wait while the OBS link backed off to 30 s between tries. Now, when OBS is
/// meant to be on this laptop and isn't open, the fix button says Start OBS:
/// it finds OBS, starts it from its own folder, and tells the OBS link to try
/// every second until OBS answers. "Start OBS with HeatCaller" does the same
/// when HeatCaller opens.
///
/// The rules (where to look, what to start it with, whether to start it) are
/// pure, so they are tested without a real OBS; the few calls to Windows are
/// kept to <see cref="FindOnThisPc"/>, <see cref="IsRunning"/> and <see cref="Start"/>.
/// </summary>
internal static class ObsLauncher
{
    /// <summary>The OBS program's file name (OBS 28 and later is 64-bit only).</summary>
    public const string ExeName = "obs64.exe";

    /// <summary>Where OBS can be had, for a laptop without it.</summary>
    public const string DownloadUrl = "https://obsproject.com/download";

    /// <summary>
    /// Every place OBS might be, best first: where OBS's installer says it put
    /// it (the registry's "OBS Studio" key), then the usual Program Files
    /// folders, then Steam's copy.
    /// </summary>
    public static IReadOnlyList<string> Candidates(string? installedAt, string? programFiles, string? programFilesX86, string? steam)
    {
        var list = new List<string>();

        void Add(string? folder, params string[] under)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return;
            }

            var path = Path.Combine([folder.Trim().Trim('"'), .. under]);
            if (!list.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(path);
            }
        }

        Add(installedAt, "bin", "64bit", ExeName);
        Add(programFiles, "obs-studio", "bin", "64bit", ExeName);
        Add(programFilesX86, "obs-studio", "bin", "64bit", ExeName);
        Add(steam, "steamapps", "common", "OBS Studio", "bin", "64bit", ExeName);
        return list;
    }

    /// <summary>The first of <paramref name="candidates"/> that is there, or null.</summary>
    public static string? First(IEnumerable<string> candidates, Func<string, bool> exists) =>
        candidates.FirstOrDefault(exists);

    /// <summary>
    /// How OBS is started. WHY: OBS started from any other folder stops at
    /// "Failed to find locale/en-US.ini", so its own folder is the working
    /// folder. --disable-shutdown-check: after OBS closed badly (the laptop
    /// slept, the power went), OBS 30 and later asks whether to start in Safe
    /// Mode, and Safe Mode turns its WebSocket server off - so a started OBS
    /// would sit on that question and HeatCaller would never reach it.
    /// </summary>
    public static ProcessStartInfo StartInfo(string exe) => new()
    {
        FileName = exe,
        WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
        Arguments = "--disable-shutdown-check",
        UseShellExecute = true,
    };

    /// <summary>
    /// Whether HeatCaller should start OBS as it opens: the club asked for it,
    /// race video is on, OBS is meant to be on this laptop, it isn't already
    /// open, and it is installed.
    /// </summary>
    public static bool ShouldStartWithHeatCaller(bool startWithHeatCaller, bool videoOn, bool obsOnThisPc, bool running, string? exe) =>
        startWithHeatCaller && videoOn && obsOnThisPc && !running && !string.IsNullOrEmpty(exe);

    /// <summary>What the OBS card's start button offers.</summary>
    public enum CardButton { None, StartObs, GetObs }

    /// <summary>
    /// The OBS card's button beside Set up OBS. WHY (29 Nov 2026, Asher: "I'm
    /// not seeing it"): Start OBS was only on the light at the top of the page,
    /// and only when that light was the page's worst; the OBS card, where he
    /// was looking, still said "Open OBS, and say where it is". Now the card
    /// has it whenever OBS is meant to be here, isn't connected, and isn't open.
    /// </summary>
    public static CardButton CardButtonFor(bool videoOn, bool obsOnThisPc, bool connected, bool running, bool installed) =>
        !videoOn || !obsOnThisPc || connected || running ? CardButton.None
        : installed ? CardButton.StartObs
        : CardButton.GetObs;

    /// <summary>
    /// Whether Set up OBS starts OBS first and waits for it, rather than
    /// refusing with "OBS isn't connected": same rule as the card's Start OBS.
    /// </summary>
    public static bool SetUpStartsObsFirst(bool videoOn, bool obsOnThisPc, bool connected, bool running, bool installed) =>
        CardButtonFor(videoOn, obsOnThisPc, connected, running, installed) == CardButton.StartObs;

    // ------------------------------------------------------------ Windows

    private static readonly object Gate = new();
    private static (DateTime AtUtc, string? Exe) _found = (DateTime.MinValue, null);
    private static (DateTime AtUtc, bool Running) _running = (DateTime.MinValue, false);

    /// <summary>OBS on this laptop, or null when it isn't installed. Looked for once a minute at most.</summary>
    public static string? FindOnThisPc()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _found.AtUtc < TimeSpan.FromMinutes(1))
            {
                return _found.Exe;
            }
        }

        var exe = First(
            Candidates(
                InstalledAt(),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                SteamFolder()),
            SafeExists);

        lock (Gate)
        {
            _found = (DateTime.UtcNow, exe);
        }

        return exe;
    }

    /// <summary>Whether OBS is open on this laptop. Asked every few seconds at most (the Stream page asks often).</summary>
    public static bool IsRunning()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _running.AtUtc < TimeSpan.FromSeconds(3))
            {
                return _running.Running;
            }
        }

        bool running;
        try
        {
            var found = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName));
            running = found.Length > 0;
            foreach (var p in found)
            {
                p.Dispose();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            running = false;
        }

        lock (Gate)
        {
            _running = (DateTime.UtcNow, running);
        }

        return running;
    }

    /// <summary>Starts OBS. Null when it started, else the words saying why not.</summary>
    public static string? Start(string exe)
    {
        try
        {
            using var _ = Process.Start(StartInfo(exe));

            lock (Gate)
            {
                // The next look sees it open, rather than a kept "closed" from a moment ago.
                _running = (DateTime.UtcNow, true);
            }

            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return $"Windows wouldn't start OBS ({ex.Message}). Start it from the Start menu.";
        }
    }

    private static bool SafeExists(string path)
    {
        try
        {
            return File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? InstalledAt() =>
        ReadKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\OBS Studio", null)
        ?? ReadKey(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\OBS Studio", null)
        ?? ReadKey(RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\OBS Studio", null);

    private static string? SteamFolder() =>
        ReadKey(RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Valve\Steam", "SteamPath");

    private static string? ReadKey(RegistryHive hive, RegistryView view, string path, string? name)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name) as string;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }
}
