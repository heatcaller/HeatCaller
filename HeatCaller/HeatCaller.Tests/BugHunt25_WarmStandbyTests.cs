using System.IO.Compression;
using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #1 (29 Nov 2026), the standby PC's copies. They are plain
/// zips of every driver's details and were always kept in
/// Documents\HeatCaller Backups\Standby Copies - which OneDrive (or Google
/// Drive, or iCloud) uploads when it looks after Documents. They now stay
/// out of a cloud folder, the ones already there are brought over for Take
/// Over and not left behind, and a copy this PC could not save is no longer
/// reported as the timing PC being out of reach.
///
/// The cloud folders here are made up, inside the test's own folder.
/// </summary>
public sealed class BugHunt25_WarmStandbyTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose()
    {
        BackupService.SyncRootOverride = null;
        _data.Dispose();
    }

    private string OneDrive => Path.Combine(_data.Folder, "OneDrive");

    private string? Roots(CloudService service) => service == CloudService.OneDrive ? OneDrive : null;

    private string InCloud => Path.Combine(OneDrive, "Documents", "HeatCaller Backups", WarmStandby.MirrorFolderName);

    private string OnThisPc => Path.Combine(_data.Folder, "this pc only", WarmStandby.MirrorFolderName);

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return buffer.ToArray();
    }

    private static byte[] GoodCopy(string driver = "Mia Kent") => Zip(("profiles.json", $"[{{\"DriverName\":\"{driver}\"}}]"));

    private sealed class FakeTimingPc : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Answer { get; set; } = () => new HttpResponseMessage(HttpStatusCode.NotFound);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Answer());
    }

    private StandbyMirror Mirror(string folder, FakeTimingPc timingPc) => new(
        () => new StandbyMirror.Target(new Uri("http://192.168.1.20:8080" + WarmStandby.SnapshotPath), "12345678", null),
        folder, AppPaths.Root, timingPc);

    // ------------------------------------------------------------ where the copies are kept

    [Fact]
    public void The_copies_are_kept_out_of_a_folder_a_cloud_app_uploads()
    {
        Assert.Equal(OnThisPc, WarmStandby.FolderForCopies(InCloud, OnThisPc, Roots));
    }

    [Fact]
    public void The_copies_stay_in_the_usual_folder_when_no_cloud_app_uploads_it()
    {
        var usual = Path.Combine(_data.Folder, "Documents", "HeatCaller Backups", WarmStandby.MirrorFolderName);

        Assert.Equal(usual, WarmStandby.FolderForCopies(usual, OnThisPc, Roots));
        Assert.Equal(InCloud, WarmStandby.FolderForCopies(InCloud, OnThisPc, _ => null));
    }

    [Fact]
    public void The_apps_own_folder_for_the_copies_follows_that_rule()
    {
        // Whatever Documents is on the PC running this, the folder in use is
        // one of the two - and with the usual one called a cloud folder, it
        // is the one on this PC, beside the backups kept here for the same reason.
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        BackupService.SyncRootOverride = service => service == CloudService.OneDrive ? documents : null;

        Assert.Equal(WarmStandby.LocalOnlyMirrorFolder, WarmStandby.MirrorFolder);
        Assert.True(PlainFileName.IsInside(BackupService.LocalOnlyBackupFolder, WarmStandby.MirrorFolder));
        Assert.False(PlainFileName.IsInside(AppPaths.Root, WarmStandby.MirrorFolder), "the copies are never inside the data folder");

        BackupService.SyncRootOverride = _ => null;

        Assert.Equal(WarmStandby.UsualMirrorFolder, WarmStandby.MirrorFolder);
    }

    [Fact]
    public void The_mirror_looks_in_the_other_folder_for_copies_made_before()
    {
        Assert.Equal("usual", StandbyMirror.OtherFolder("local", "usual", "local"));
        Assert.Equal("local", StandbyMirror.OtherFolder("usual", "usual", "local"));

        // In the constructor, before it looks for what is on disk - and
        // never from a test run, which must not move real files.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StandbyMirror.cs"));
        var brought = source.IndexOf("BringOldCopiesOver();", StringComparison.Ordinal);
        var looked = source.IndexOf("File.Exists(latest) ? File.GetLastWriteTimeUtc(latest)", StringComparison.Ordinal);

        Assert.True(brought > 0 && looked > brought);
        Assert.Contains("if (mirrorFolder is null && !AppPaths.IsRedirected)", source);
    }

    // ------------------------------------------------------------ the copies already there

    [Fact]
    public void Copies_already_in_the_cloud_folder_are_brought_over_for_Take_Over_and_none_is_left_behind()
    {
        Directory.CreateDirectory(InCloud);
        var made = new DateTime(2026, 11, 28, 19, 30, 0, DateTimeKind.Utc);

        File.WriteAllBytes(Path.Combine(InCloud, WarmStandby.LatestFileName), GoodCopy("Mia Kent"));
        File.SetLastWriteTimeUtc(Path.Combine(InCloud, WarmStandby.LatestFileName), made);
        File.WriteAllBytes(Path.Combine(InCloud, WarmStandby.PreviousFileName), GoodCopy("Sam Parker"));
        File.WriteAllBytes(Path.Combine(InCloud, WarmStandby.TakingOverFileName), GoodCopy());
        File.WriteAllBytes(Path.Combine(InCloud, WarmStandby.LatestFileName + ".partial"), new byte[] { 1, 2, 3 });

        Assert.True(WarmStandby.BringCopiesOver(InCloud, OnThisPc));

        Assert.False(Directory.Exists(InCloud), "nothing of the copies is left in the cloud folder");

        using var mirror = Mirror(OnThisPc, new FakeTimingPc());

        Assert.True(mirror.HasCopy, "Take Over still has its copy");
        Assert.Equal(made, File.GetLastWriteTimeUtc(mirror.LatestPath));
        Assert.Equal((DateTime?)made, mirror.Status.LastCopyUtc);
        Assert.True(File.Exists(mirror.PreviousPath));

        using var kept = File.OpenRead(mirror.LatestPath);
        Assert.True(WarmStandby.Validate(kept).Ok);
    }

    [Fact]
    public void A_newer_copy_already_on_this_pc_is_not_replaced_by_an_older_one_from_the_cloud_folder()
    {
        Directory.CreateDirectory(InCloud);
        Directory.CreateDirectory(OnThisPc);

        var old = Path.Combine(InCloud, WarmStandby.LatestFileName);
        var kept = Path.Combine(OnThisPc, WarmStandby.LatestFileName);

        File.WriteAllBytes(old, GoodCopy("Old Night"));
        File.SetLastWriteTimeUtc(old, new DateTime(2026, 11, 20, 20, 0, 0, DateTimeKind.Utc));
        File.WriteAllBytes(kept, GoodCopy("Tonight"));
        File.SetLastWriteTimeUtc(kept, new DateTime(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc));
        var tonight = File.ReadAllBytes(kept);

        Assert.True(WarmStandby.BringCopiesOver(InCloud, OnThisPc));

        Assert.Equal(tonight, File.ReadAllBytes(kept));
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void A_copy_another_program_is_holding_is_still_brought_over_and_cleared_away_the_next_time()
    {
        Directory.CreateDirectory(InCloud);
        var old = Path.Combine(InCloud, WarmStandby.LatestFileName);
        File.WriteAllBytes(old, GoodCopy());

        // Held the way a cloud app holds a file it is uploading: it can be
        // read, but not moved or deleted.
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(WarmStandby.BringCopiesOver(InCloud, OnThisPc));
            Assert.True(File.Exists(Path.Combine(OnThisPc, WarmStandby.LatestFileName)), "Take Over has it all the same");
        }

        Assert.True(WarmStandby.BringCopiesOver(InCloud, OnThisPc));
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void Nothing_to_bring_over_is_no_trouble()
    {
        Assert.True(WarmStandby.BringCopiesOver(Path.Combine(_data.Folder, "never made"), OnThisPc));
        Assert.True(WarmStandby.BringCopiesOver(OnThisPc, OnThisPc));
        Assert.False(Directory.Exists(OnThisPc));
    }

    [Fact]
    public void Take_Over_sets_its_copy_aside_beside_the_newest_wherever_that_is()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "BackupRestoreControl.Standby.cs"));

        Assert.Contains("Path.Combine(Path.GetDirectoryName(mirror.LatestPath)!, WarmStandby.TakingOverFileName)", source);
        Assert.Equal("standby-taking-over.zip", WarmStandby.TakingOverFileName);
    }

    // ------------------------------------------------------------ the words

    [Fact]
    public async Task A_copy_this_pc_could_not_save_is_not_called_the_timing_pc_being_out_of_reach()
    {
        var folder = Path.Combine(_data.Folder, "mirror");
        var timingPc = new FakeTimingPc
        {
            Answer = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(GoodCopy()) },
        };

        using var mirror = Mirror(folder, timingPc);

        Assert.True(await mirror.AskOnceAsync());
        Assert.Null(mirror.Status.LastError);

        // Another program has the newest copy open, as a cloud app
        // uploading it or a virus scan does.
        using (new FileStream(mirror.LatestPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(await mirror.AskOnceAsync());
        }

        Assert.Equal(WarmStandby.CouldNotKeepCopy, mirror.Status.LastError);
        Assert.DoesNotContain("reach the timing PC", mirror.Status.LastError);
        Assert.DoesNotContain("network", mirror.Status.LastError);
        Assert.True(mirror.HasCopy, "the last good copy is still there");
        Assert.False(File.Exists(mirror.LatestPath + ".partial"));

        // And it carries on once the file is let go.
        Assert.True(await mirror.AskOnceAsync());
        Assert.Null(mirror.Status.LastError);
    }

    [Fact]
    public async Task A_timing_pc_that_really_is_out_of_reach_is_still_said_to_be()
    {
        var timingPc = new FakeTimingPc { Answer = () => throw new HttpRequestException("No such host") };

        using var mirror = Mirror(Path.Combine(_data.Folder, "mirror"), timingPc);

        Assert.False(await mirror.AskOnceAsync());
        Assert.Contains("Can't reach the timing PC", mirror.Status.LastError);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }
}
