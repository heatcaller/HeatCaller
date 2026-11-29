namespace HeatCaller.Tests;

/// <summary>
/// HeatCaller's own Google client built into the installer (28 Nov 2026,
/// Asher: "build A, installer is built on this laptop"): used last, after
/// the club's own client and any client file, and never in place of a file
/// the club named. Fake ids only - the real client is never in a test.
/// </summary>
public class StreamSetupBuiltInClientTests
{
    private const string Fake = """
        {"installed":{"client_id":"123-builtin.apps.googleusercontent.com","client_secret":"GOCSPX-fake-built-in",
        "auth_uri":"https://accounts.google.com/o/oauth2/auth","token_uri":"https://oauth2.googleapis.com/token"}}
        """;

    private static YouTubeClientConfig.Resolution Resolve(string? clubId = null, string? named = null, string? fileJson = null, string? builtIn = Fake) =>
        YouTubeClientConfig.Resolve(clubId, clubId is null ? null : "sealed", named, @"C:\nowhere\youtube-client.json",
            _ => fileJson, sealedSecret => "club-secret", () => builtIn);

    [Fact]
    public void With_nothing_else_the_built_in_client_signs_in()
    {
        var r = Resolve();
        Assert.True(r.CanSignIn);
        Assert.Equal(YouTubeClientSource.BuiltIn, r.Config!.Source);
        Assert.Equal("123-builtin.apps.googleusercontent.com", r.Config.ClientId);
    }

    [Fact]
    public void The_clubs_own_client_and_a_client_file_come_first()
    {
        Assert.Equal(YouTubeClientSource.ClubAdvanced, Resolve(clubId: "club-id.apps.googleusercontent.com").Config!.Source);
        Assert.Equal(YouTubeClientSource.File, Resolve(fileJson: Fake.Replace("123-builtin", "456-file")).Config!.Source);
    }

    [Fact]
    public void A_file_the_club_named_that_is_missing_never_falls_back()
    {
        var r = Resolve(named: @"C:\club\our-client.json");
        Assert.False(r.CanSignIn);
        Assert.Equal(YouTubeWords.ClientFileUnreadable, r.Problem);
    }

    [Fact]
    public void Without_a_built_in_client_sign_in_is_unavailable()
    {
        Assert.Equal(YouTubeWords.NoClientConfig, Resolve(builtIn: null).Problem);
        Assert.Equal(YouTubeWords.NoClientConfig, Resolve(builtIn: "not json").Problem);
    }

    [Fact]
    public void A_test_build_carries_no_client()
    {
        // The project builds it into Release only: this Debug test build must not have it.
        Assert.Null(typeof(YouTubeClientConfig).Assembly.GetManifestResourceStream(YouTubeClientConfig.BuiltInResource));
    }

    [Fact]
    public void The_secret_never_shows_in_words()
    {
        var r = Resolve();
        Assert.DoesNotContain("GOCSPX", r.Config!.ToString());
    }
}
