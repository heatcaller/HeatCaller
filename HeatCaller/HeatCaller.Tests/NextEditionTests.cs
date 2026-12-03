namespace HeatCaller.Tests;

/// <summary>
/// The 2.0 preview, built on the next branch, kept apart from the beta
/// (2 Dec 2026, Asher: "this would be a 2.0 change. I don't want it mingling
/// with [main] during the beta."). Each check is a way a 2.0 build could
/// otherwise reach a beta club or the beta on the same PC.
/// </summary>
public sealed class NextEditionTests
{
    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
            {
                folder = folder.Parent;
            }

            return folder?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
        }
    }

    private static string PackScript => File.ReadAllText(Path.Combine(RepoRoot, "pack.cmd"));

    [Fact]
    public void This_build_is_the_2_0_preview() =>
        Assert.True(Edition.IsNext);

    [Fact]
    public void It_never_updates_itself_and_never_from_the_betas_feed()
    {
        Assert.Empty(AppUpdates.FeedUrl);
        Assert.NotEqual("beta", AppUpdates.Channel);
    }

    [Fact]
    public void It_installs_beside_the_beta_never_over_it()
    {
        Assert.NotEqual("HeatCallerApp", Edition.PackId);
        Assert.DoesNotContain("vpk pack -u HeatCallerApp ", PackScript, StringComparison.Ordinal);
        Assert.Contains($"vpk pack -u {Edition.PackId} ", PackScript, StringComparison.Ordinal);
        Assert.Contains($"--packTitle \"{Edition.PackTitle}\"", PackScript, StringComparison.Ordinal);
        Assert.Contains($"-c {Edition.UpdateChannel} ", PackScript, StringComparison.Ordinal);
        Assert.DoesNotContain(" -c beta ", PackScript, StringComparison.Ordinal);

        // Never packed into the folder the beta's releases are cut from.
        Assert.DoesNotContain("\\HeatCaller-releases\"", PackScript, StringComparison.Ordinal);
    }

    [Fact]
    public void Its_folders_are_not_the_betas()
    {
        Assert.NotEqual("HeatCaller", AppPaths.FolderName);
        Assert.NotEqual("HeatCaller", AppDataMigration.DataFolderName);
        Assert.NotEqual("HeatCaller Results", AppDataMigration.ResultsFolderName);
        Assert.NotEqual("HeatCaller Backups", AppDataMigration.BackupsFolderName);
        Assert.NotEqual("HeatCaller Backups", CloudBackup.FolderName);

        // The data folder and the app's own folder are the same name, as on the beta.
        Assert.Equal(AppPaths.FolderName, AppDataMigration.DataFolderName);
    }

    [Theory]
    [InlineData("HeatCaller Backups", "HeatCaller Next Backups")]
    [InlineData("HeatCaller Results", "HeatCaller Next Results")]
    [InlineData("HeatCaller Race Audio", "HeatCaller Next Race Audio")]
    [InlineData("HeatCaller Backups (this PC only)", "HeatCaller Next Backups (this PC only)")]
    [InlineData("HeatCaller Next Backups", "HeatCaller Next Backups")]
    [InlineData("Highlights", "Highlights")]
    public void A_folder_the_beta_names_in_Documents_gets_the_previews_own_name(string beta, string next) =>
        Assert.Equal(next, Edition.DocumentsName(beta));

    [Fact]
    public void Backups_results_and_race_audio_never_land_in_the_betas_Documents_folders()
    {
        // WHY (2 Dec 2026, setting up next): these are typed where they are
        // used, and a preview first backed up into the beta's own folder.
        Assert.EndsWith("HeatCaller Next Backups", BackupService.DefaultBackupFolder, StringComparison.Ordinal);
        Assert.EndsWith("HeatCaller Next Race Audio", RaceAudioStore.DefaultFolder, StringComparison.Ordinal);
        Assert.EndsWith("HeatCaller Next Backups (this PC only)", BackupService.LocalOnlyBackupFolder, StringComparison.Ordinal);
        Assert.Equal(AppDataMigration.BackupsFolderName, Edition.DocumentsName("HeatCaller Backups"));
        Assert.Equal(AppDataMigration.ResultsFolderName, Edition.DocumentsName("HeatCaller Results"));
    }

    [Fact]
    public void It_can_run_while_the_beta_is_open_and_leaves_the_betas_obs_scenes_alone()
    {
        Assert.NotEqual(@"Local\HeatCaller", Edition.SingleInstanceName);
        Assert.NotEqual("HeatCaller", ObsSetupPlan.Collection);
    }

    [Fact]
    public void Its_window_says_2_0_preview_not_beta()
    {
        // WHY (2 Dec 2026, Asher: "Yes, change it"): the title bar read
        // "HeatCaller - BETA 2.0.0", so the preview looked like the beta.
        Assert.StartsWith("HeatCaller 2.0 Preview", AppVersion.Full, StringComparison.Ordinal);
        Assert.DoesNotContain("BETA", AppVersion.Full, StringComparison.Ordinal);
        Assert.Contains(AppVersion.Number, AppVersion.Full, StringComparison.Ordinal);
        Assert.StartsWith("PREVIEW ", AppVersion.Short, StringComparison.Ordinal);
    }

    [Fact]
    public void The_relay_deploys_to_a_fly_app_of_its_own()
    {
        // WHY (2 Dec 2026, Asher: "let's spin up the new fly app"): a deploy
        // from next to heatcaller-relay would put 2.0 on every beta club's phones.
        var fly = File.ReadAllText(Path.Combine(RepoRoot, "relay", "fly.toml"));

        Assert.Contains("app = 'heatcaller-relay-next'", fly, StringComparison.Ordinal);
        Assert.DoesNotContain("app = 'heatcaller-relay'", fly, StringComparison.Ordinal);
    }

    [Fact]
    public void It_moves_no_old_data_into_its_own_folders() =>
        // The move from the GridCaller-era folders is the beta's to make.
        Assert.True(AppDataMigration.Run());

    [Fact]
    public void Every_place_that_named_the_beta_folder_now_reads_the_edition()
    {
        var app = Path.Combine(RepoRoot, "HeatCaller", "HeatCaller");

        foreach (var file in new[] { "OverlayPreview.cs", "StreamViewersPlayer.cs", "BundledLlmClient.cs", "Program.cs" })
        {
            var source = File.ReadAllText(Path.Combine(app, file));

            Assert.Contains("Edition.", source, StringComparison.Ordinal);
            Assert.DoesNotContain("\"HeatCaller\", \"WebView2\"", source, StringComparison.Ordinal);
            Assert.DoesNotContain(@"@""Local\HeatCaller""", source, StringComparison.Ordinal);
        }
    }
}
