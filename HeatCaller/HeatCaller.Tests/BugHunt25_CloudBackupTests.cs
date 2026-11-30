namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #31 (29 Nov 2026): "is this folder in the cloud?" asked about
/// one folder per service - the first OneDrive found, and Google's "My
/// Drive" only. A backup folder in a second (work) OneDrive, or on a Google
/// shared drive, was answered "no", so an unlocked backup was written there
/// and uploaded. Every folder each service uploads from is asked now.
///
/// The folders here are made up and never exist on disk.
/// </summary>
public sealed class BugHunt25_CloudBackupTests
{
    private const string Personal = @"C:\Users\x\OneDrive";
    private const string Work = @"C:\Users\x\OneDrive - Club";

    private static string? Variable(string name) => name switch
    {
        "OneDriveConsumer" => Personal,
        "OneDrive" => Personal,
        "OneDriveCommercial" => Work,
        _ => null,
    };

    [Fact]
    public void Both_OneDrive_folders_count_when_a_personal_and_a_work_account_are_signed_in()
    {
        var roots = CloudBackup.OneDriveRoots(Variable, _ => true);

        Assert.Equal(new[] { Personal, Work }, roots);
    }

    [Fact]
    public void A_OneDrive_folder_that_is_not_there_does_not_count_and_an_accounts_own_folder_does()
    {
        var second = @"C:\Users\x\OneDrive - School";

        var roots = CloudBackup.OneDriveRoots(Variable, folder => folder != Work, new[] { null, " ", Personal, second });

        Assert.Equal(new[] { Personal, second }, roots);
    }

    [Fact]
    public void A_backup_folder_in_the_work_OneDrive_is_in_the_cloud()
    {
        IEnumerable<string> Roots(CloudService service) => service == CloudService.OneDrive
            ? CloudBackup.OneDriveRoots(Variable, _ => true)
            : Array.Empty<string>();

        var inWork = Path.Combine(Work, "Documents", "HeatCaller Backups");

        Assert.Equal("OneDrive", CloudBackup.ServiceHoldingAny(inWork, Roots));
        Assert.Equal("OneDrive", CloudBackup.ServiceHoldingAny(Path.Combine(Personal, "Documents"), Roots));
        Assert.Null(CloudBackup.ServiceHoldingAny(@"C:\Users\x\Documents\HeatCaller Backups", Roots));

        // The fault: asked about the first OneDrive only, the work one's
        // folder was "not in the cloud" - "OneDrive - Club" is not inside "OneDrive".
        Assert.Null(CloudBackup.ServiceHolding(inWork, service => service == CloudService.OneDrive ? Personal : null));
    }

    [Fact]
    public void A_backup_folder_on_a_Google_shared_drive_is_in_the_cloud()
    {
        IEnumerable<string> Roots(CloudService service) => service == CloudService.GoogleDrive
            ? CloudBackup.GoogleDriveRoots(new[] { @"G:\" }, @"G:\My Drive")
            : Array.Empty<string>();

        Assert.Equal("Google Drive", CloudBackup.ServiceHoldingAny(@"G:\Shared drives\Club\HeatCaller Backups", Roots));
        Assert.Equal("Google Drive", CloudBackup.ServiceHoldingAny(@"G:\My Drive\HeatCaller Backups", Roots));
        Assert.Null(CloudBackup.ServiceHoldingAny(@"D:\HeatCaller Backups", Roots));
    }

    [Fact]
    public void Google_Drive_kept_in_the_users_profile_still_counts()
    {
        var mirrored = @"C:\Users\x\My Drive";

        Assert.Equal(new[] { mirrored }, CloudBackup.GoogleDriveRoots(Array.Empty<string>(), mirrored));
        Assert.Empty(CloudBackup.GoogleDriveRoots(Array.Empty<string>(), null));
    }

    [Fact]
    public void A_caller_with_its_own_folders_is_answered_from_those_alone()
    {
        // The hunt 24 tests hand in one made-up folder per service; what is
        // installed on the PC running them must not come into it.
        Assert.Null(CloudBackup.ServiceHolding(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "anything"), _ => null));
    }

    [Fact]
    public void The_backup_folder_guard_asks_every_folder_not_the_first()
    {
        // BackupService.FolderForBackup, the Backups page's warning line and
        // its folder picker all ask ServiceHolding; with no folders handed
        // in, it must ask every one.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "CloudBackup.cs"));

        Assert.Contains("? ServiceHoldingAny(folder, AllSyncRoots)", source);
        Assert.DoesNotContain("(syncRoot ?? FindSyncRoot)(service)", source);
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
