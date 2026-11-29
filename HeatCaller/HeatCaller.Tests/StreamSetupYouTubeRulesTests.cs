using System.Security.Cryptography;
using System.Text;

namespace HeatCaller.Tests;

/// <summary>
/// The stream setup plan's YouTube rules (28 Nov 2026, S5.8, S5.11,
/// S5.15, S5.1, N1): the pure parts, no Google and no window.
/// </summary>
public sealed class StreamSetupYouTubeRulesTests
{
    // ---- QuotaGuard (S5.11) ----

    [Fact]
    public void Backoff_doubles_after_each_error_and_stops_at_five_minutes()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), QuotaGuard.WaitAfter(1, 1));
        Assert.Equal(TimeSpan.FromSeconds(4), QuotaGuard.WaitAfter(2, 1));
        Assert.Equal(TimeSpan.FromSeconds(8), QuotaGuard.WaitAfter(3, 1));
        Assert.Equal(TimeSpan.FromMinutes(5), QuotaGuard.WaitAfter(30, 1));
    }

    [Fact]
    public void Jitter_takes_up_to_half_the_wait_off()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), QuotaGuard.WaitAfter(3, 0));
        Assert.Equal(TimeSpan.FromSeconds(6), QuotaGuard.WaitAfter(3, 0.5));
    }

    [Fact]
    public void A_call_waits_after_an_error_and_goes_once_the_wait_is_over()
    {
        var guard = new QuotaGuard(() => 1);
        var now = TimeSpan.FromMinutes(10);

        Assert.Equal(QuotaVerdict.Go, guard.May("a", now));
        guard.Failed("a", now);

        Assert.Equal(QuotaVerdict.Wait, guard.May("a", now + TimeSpan.FromSeconds(1)));
        Assert.Equal(QuotaVerdict.Go, guard.May("a", now + TimeSpan.FromSeconds(2)));

        // Another call isn't held back by this one's errors.
        Assert.Equal(QuotaVerdict.Go, guard.May("b", now));
    }

    [Fact]
    public void Never_more_than_three_retries_of_one_call_a_minute()
    {
        // Jitter 0 and a short first wait: the minute's cap is what stops it.
        var guard = new QuotaGuard(() => 0);
        var now = TimeSpan.FromMinutes(10);
        guard.Failed("a", now);

        var goes = 0;

        for (var s = 0; s < 60; s++)
        {
            var at = now + TimeSpan.FromSeconds(s);

            if (guard.May("a", at) == QuotaVerdict.Go)
            {
                goes++;
            }
        }

        Assert.Equal(QuotaGuard.MostRetriesAMinute, goes);
        Assert.Equal(QuotaVerdict.TooManyRetries, guard.May("a", now + TimeSpan.FromSeconds(59)));
        Assert.Equal(QuotaVerdict.Go, guard.May("a", now + TimeSpan.FromSeconds(62)));
    }

    [Fact]
    public void Success_starts_the_backoff_again()
    {
        var guard = new QuotaGuard(() => 1);
        guard.Failed("a", TimeSpan.Zero);
        guard.Failed("a", TimeSpan.Zero);
        guard.Succeeded("a");
        guard.Failed("a", TimeSpan.FromMinutes(1));

        Assert.Equal(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(2), guard.WaitUntil("a"));
    }

    [Fact]
    public void Quota_gone_stops_every_call_and_says_so_once()
    {
        var guard = new QuotaGuard();
        var told = 0;
        guard.QuotaWentAway += () => told++;

        guard.QuotaUsedUp();
        guard.QuotaUsedUp();

        Assert.True(guard.QuotaGone);
        Assert.Equal(1, told);
        Assert.Equal(QuotaVerdict.QuotaGone, guard.May("anything", TimeSpan.Zero));

        guard.Reset();
        Assert.Equal(QuotaVerdict.Go, guard.May("anything", TimeSpan.Zero));
    }

    [Theory]
    [InlineData("quotaExceeded", true, false)]
    [InlineData("dailyLimitExceeded", true, false)]
    [InlineData("rateLimitExceeded", false, true)]
    [InlineData("userRateLimitExceeded", false, true)]
    [InlineData("liveStreamingNotEnabled", false, false)]
    public void Only_quota_reasons_latch_and_rate_limits_only_slow_down(string reason, bool gone, bool slow)
    {
        Assert.Equal(gone, QuotaGuard.IsQuotaGone(reason));
        Assert.Equal(slow, QuotaGuard.IsRateLimit(reason));
    }

    // ---- YouTubeWords (S5.8) ----

    [Theory]
    [InlineData("liveStreamingNotEnabled", "Live streaming isn't turned on")]
    [InlineData("invalidEmbedSetting", "Feature eligibility")]
    [InlineData("insufficientLivePermissions", "isn't allowed to stream")]
    [InlineData("invalid_grant", "Sign in to YouTube again")]
    [InlineData("quotaExceeded", "paste the link by hand tonight")]
    [InlineData("dailyLimitExceeded", "paste the link by hand tonight")]
    [InlineData("noClientConfig", "isn't set up on this laptop")]
    public void Each_refusal_has_its_plain_sentence(string reason, string expected)
    {
        Assert.Contains(expected, YouTubeWords.For(reason));
    }

    [Fact]
    public void The_embedding_sentence_is_the_tier_one_sentence()
    {
        Assert.StartsWith("YouTube won't let this video play on other sites.", YouTubeWords.EmbeddingRefused);
        Assert.Contains("YouTube Studio → Settings → Channel → Feature eligibility", YouTubeWords.EmbeddingRefused);
    }

    [Fact]
    public void No_sentence_carries_a_code_name()
    {
        foreach (var reason in new[] { "liveStreamingNotEnabled", "invalidEmbedSetting", "insufficientLivePermissions", "invalid_grant", "quotaExceeded", "noClientConfig", "timeout", "whatever" })
        {
            var words = YouTubeWords.For(reason);
            Assert.DoesNotContain("_", words);
            Assert.DoesNotContain(reason, words);
        }
    }

    // ---- Chapters (S5.15) ----

    private static readonly DateTime Start = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    private static ChapterRace Race(string title, int secondsIn) => new(title, Start + TimeSpan.FromSeconds(secondsIn));

    [Fact]
    public void Chapters_start_with_starting_soon_at_zero_and_take_off_the_lead_in()
    {
        var lines = YouTubeChapters.Lines(new[]
        {
            Race("Stock Q1 Heat 1", 262),
            Race("Stock Q1 Heat 2", 700),
        }, Start, TimeSpan.FromSeconds(10));

        Assert.Equal(new[] { "0:00 Starting soon", "4:12 Stock Q1 Heat 1", "11:30 Stock Q1 Heat 2" }, lines);
    }

    [Fact]
    public void Fewer_than_three_chapters_writes_none()
    {
        Assert.Empty(YouTubeChapters.Lines(new[] { Race("Only race", 300) }, Start, TimeSpan.Zero));
    }

    [Fact]
    public void A_race_under_way_before_the_video_opens_at_zero_in_place_of_starting_soon()
    {
        var lines = YouTubeChapters.Lines(new[]
        {
            Race("Heat 1", -120),
            Race("Heat 2", -30),
            Race("Heat 3", 400),
            Race("Heat 4", 800),
        }, Start, TimeSpan.Zero);

        Assert.Equal(new[] { "0:00 Heat 2", "6:40 Heat 3", "13:20 Heat 4" }, lines);
    }

    [Fact]
    public void A_race_in_the_first_ten_seconds_is_the_opening_chapter()
    {
        var lines = YouTubeChapters.Lines(new[] { Race("Heat 1", 6), Race("Heat 2", 400), Race("Heat 3", 800) }, Start, TimeSpan.Zero);

        Assert.Equal("0:00 Heat 1", lines[0]);
        Assert.Equal(3, lines.Count);
    }

    [Fact]
    public void Of_two_races_under_ten_seconds_apart_the_earlier_is_kept()
    {
        var lines = YouTubeChapters.Lines(new[]
        {
            Race("Heat 1", 300),
            Race("Heat 1 restart", 305),
            Race("Heat 2", 700),
        }, Start, TimeSpan.Zero);

        Assert.Equal(new[] { "0:00 Starting soon", "5:00 Heat 1", "11:40 Heat 2" }, lines);
    }

    [Fact]
    public void Past_an_hour_every_stamp_has_hours()
    {
        var lines = YouTubeChapters.Lines(new[] { Race("A", 600), Race("B", 3725) }, Start, TimeSpan.Zero);

        Assert.Equal(new[] { "0:00:00 Starting soon", "0:10:00 A", "1:02:05 B" }, lines);
    }

    [Fact]
    public void The_block_ends_with_the_results_link_and_angle_brackets_go()
    {
        var block = YouTubeChapters.Block(new[] { Race("<Stock> Heat 1", 300), Race("Heat 2", 700) }, Start, TimeSpan.Zero, "https://heatcaller.com/c/club/results");

        Assert.Equal("0:00 Starting soon\n5:00 Stock Heat 1\n11:40 Heat 2\n\nRace results: https://heatcaller.com/c/club/results", block);
    }

    [Fact]
    public void Too_few_races_still_gives_the_results_link()
    {
        Assert.Equal("Race results: https://x.test/r", YouTubeChapters.Block(new[] { Race("Heat 1", 300) }, Start, TimeSpan.Zero, "https://x.test/r"));
    }

    [Fact]
    public void Writing_the_chapters_twice_does_not_double_them_and_keeps_the_clubs_words()
    {
        var block = "0:00 Starting soon\n5:00 Heat 1\n11:40 Heat 2\n\nRace results: https://x.test/r";
        var once = YouTubeChapters.MergeInto("Thanks for watching Upstate Mini Z!", block);
        var twice = YouTubeChapters.MergeInto(once, block);

        Assert.Equal("Thanks for watching Upstate Mini Z!\n\n" + block, once);
        Assert.Equal(once, twice);
    }

    // ---- BroadcastTitle (S5.3) ----

    [Fact]
    public void The_title_names_the_club_and_the_night()
    {
        Assert.Equal("Upstate Mini Z race night, Thu 12 Nov", BroadcastTitle.For("Upstate Mini Z", new DateTime(2026, 11, 12, 19, 0, 0)));
    }

    [Fact]
    public void After_midnight_it_is_still_the_night_that_began_the_evening_before()
    {
        Assert.Equal("Upstate Mini Z race night, Thu 12 Nov", BroadcastTitle.For("Upstate Mini Z", new DateTime(2026, 11, 13, 1, 30, 0)));
        Assert.Equal("Upstate Mini Z race night, Fri 13 Nov", BroadcastTitle.For("Upstate Mini Z", new DateTime(2026, 11, 13, 6, 0, 0)));
    }

    [Fact]
    public void A_blank_club_and_a_long_club_still_make_a_title_youtube_takes()
    {
        Assert.Equal("Race night, Thu 12 Nov", BroadcastTitle.For("  ", new DateTime(2026, 11, 12, 19, 0, 0)));

        var title = BroadcastTitle.For(new string('A', 200) + "<b>", new DateTime(2026, 11, 12, 19, 0, 0));
        Assert.True(title.Length <= BroadcastTitle.Longest);
        Assert.EndsWith(" race night, Thu 12 Nov", title);
        Assert.DoesNotContain("<", title);
    }

    // ---- The client (S5.1, decision 2) ----

    private const string ClientFile = """
        {"installed":{"client_id":"fake-id.apps.googleusercontent.com","project_id":"fake","auth_uri":"https://accounts.google.com/o/oauth2/auth","token_uri":"https://oauth2.googleapis.com/token","client_secret":"FAKE-SECRET-123","redirect_uris":["http://localhost"]}}
        """;

    [Fact]
    public void The_installed_client_file_is_read()
    {
        var config = YouTubeClientConfig.Parse(ClientFile);

        Assert.NotNull(config);
        Assert.Equal("fake-id.apps.googleusercontent.com", config!.ClientId);
        Assert.Equal("FAKE-SECRET-123", config.ClientSecret);
        Assert.Equal("https://oauth2.googleapis.com/token", config.TokenUri);
    }

    [Fact]
    public void A_client_file_pointing_the_secret_at_plain_http_is_refused()
    {
        Assert.Null(YouTubeClientConfig.Parse(ClientFile.Replace("https://oauth2.googleapis.com/token", "http://evil.test/token")));
        Assert.Null(YouTubeClientConfig.Parse("{\"something\":{}}"));
        Assert.Null(YouTubeClientConfig.Parse("not json"));
    }

    [Fact]
    public void The_client_never_prints_its_secret()
    {
        var config = YouTubeClientConfig.Parse(ClientFile)!;

        Assert.DoesNotContain("FAKE-SECRET-123", config.ToString());
    }

    private static YouTubeClientConfig.Resolution Resolve(string? id, string? sealedSecret, string? file, Dictionary<string, string> files) =>
        YouTubeClientConfig.Resolve(id, sealedSecret, file, @"C:\data\youtube-client.json",
            path => files.TryGetValue(path, out var text) ? text : null,
            s => s.StartsWith("sealed:", StringComparison.Ordinal) ? s["sealed:".Length..] : throw new CryptographicException("other PC"));

    [Fact]
    public void The_clubs_own_client_comes_first()
    {
        var result = Resolve("club-id", "sealed:club-secret", null, new() { [@"C:\data\youtube-client.json"] = ClientFile });

        Assert.True(result.CanSignIn);
        Assert.Equal(YouTubeClientSource.ClubAdvanced, result.Config!.Source);
        Assert.Equal("club-secret", result.Config.ClientSecret);
    }

    [Fact]
    public void A_clubs_secret_sealed_on_another_pc_is_said_not_swapped_for_heatcallers()
    {
        var result = Resolve("club-id", "dpapi2:from-another-pc", null, new() { [@"C:\data\youtube-client.json"] = ClientFile });

        Assert.False(result.CanSignIn);
        Assert.Equal(YouTubeWords.ClubSecretUnreadable, result.Problem);
    }

    [Fact]
    public void The_named_file_then_the_default_file()
    {
        var files = new Dictionary<string, string> { [@"D:\mine.json"] = ClientFile.Replace("fake-id", "named-id"), [@"C:\data\youtube-client.json"] = ClientFile };

        Assert.StartsWith("named-id", Resolve(null, null, "\"D:\\mine.json\"", files).Config!.ClientId);
        Assert.StartsWith("fake-id", Resolve(null, null, null, files).Config!.ClientId);
    }

    [Fact]
    public void With_no_client_at_all_sign_in_is_unavailable_in_plain_words()
    {
        var none = Resolve(null, null, null, new());
        Assert.False(none.CanSignIn);
        Assert.Equal(YouTubeWords.NoClientConfig, none.Problem);

        var missingNamed = Resolve(null, null, @"D:\gone.json", new());
        Assert.Equal(YouTubeWords.ClientFileUnreadable, missingNamed.Problem);
    }

    [Fact]
    public void A_clubs_secret_is_sealed_never_plain()
    {
        var sealedText = YouTubeClientConfig.SealSecret("club-secret-xyz");

        Assert.DoesNotContain("club-secret-xyz", sealedText);
        Assert.Equal("club-secret-xyz", SecretBox.Open(sealedText));
    }

    // ---- Sign-in pieces (S5.1, S5.14) ----

    [Fact]
    public void Pkce_challenge_is_sha256_of_the_verifier_in_base64url()
    {
        // RFC 7636 appendix B.
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", YouTubeAuth.ChallengeFor("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));

        var verifier = YouTubeAuth.NewVerifier();
        Assert.Equal(43, verifier.Length);
        Assert.DoesNotContain('=', verifier);
    }

    [Fact]
    public void The_sign_in_address_asks_for_one_scope_offline_with_pkce_and_state()
    {
        var config = YouTubeClientConfig.Parse(ClientFile)!;
        var url = YouTubeAuth.BuildAuthUrl(config, "http://127.0.0.1:50123/", "the-state", "the-challenge", chooseAccount: false).AbsoluteUri;

        Assert.StartsWith("https://accounts.google.com/o/oauth2/auth?", url);
        Assert.Contains("scope=" + Uri.EscapeDataString("https://www.googleapis.com/auth/youtube.force-ssl"), url);
        Assert.Contains("access_type=offline", url);
        Assert.Contains("code_challenge_method=S256", url);
        Assert.Contains("state=the-state", url);
        Assert.Contains("redirect_uri=" + Uri.EscapeDataString("http://127.0.0.1:50123/"), url);
        Assert.DoesNotContain("FAKE-SECRET-123", url);

        var switching = YouTubeAuth.BuildAuthUrl(config, "http://127.0.0.1:1/", "s", "c", chooseAccount: true).AbsoluteUri;
        Assert.Contains("prompt=" + Uri.EscapeDataString("select_account consent"), switching);
    }

    [Theory]
    [InlineData("/?state=good&code=4%2Fabc", (int)LoopbackCallback.CallbackKind.Code, "4/abc")]
    [InlineData("/?code=4%2Fabc&state=bad", (int)LoopbackCallback.CallbackKind.NotOurs, "")]
    [InlineData("/favicon.ico", (int)LoopbackCallback.CallbackKind.NotOurs, "")]
    [InlineData("/?state=good&error=access_denied", (int)LoopbackCallback.CallbackKind.Error, "access_denied")]
    [InlineData("/other?state=good&code=x", (int)LoopbackCallback.CallbackKind.NotOurs, "")]
    [InlineData(null, (int)LoopbackCallback.CallbackKind.NotOurs, "")]
    public void Only_the_request_carrying_our_state_counts(string? target, int kind, string value)
    {
        var answer = LoopbackCallback.ReadCallback(target, "good");

        Assert.Equal((LoopbackCallback.CallbackKind)kind, answer.Kind);
        Assert.Equal(value, answer.Value);
    }

    // ---- The clock (N1) ----

    [Fact]
    public void Google_ahead_of_the_laptop_is_a_positive_offset()
    {
        var sent = new DateTime(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

        // Google stamped 19:00:05 at the middle of a 1 s round trip that left at 19:00:00
        // by the laptop's clock: Google is about 5 s ahead (the half second is the
        // Date header's truncation, centred).
        var offset = GoogleHttp.OffsetFrom(new DateTimeOffset(sent.AddSeconds(5)), sent, TimeSpan.FromSeconds(1));

        Assert.Equal(TimeSpan.FromSeconds(5), offset);
    }

    [Fact]
    public void Google_errors_are_read_in_both_shapes()
    {
        Assert.Equal("quotaExceeded", GoogleHttp.ReadError(FakeGoogle.Error(403, "quotaExceeded")).Reason);
        Assert.Equal("invalid_grant", GoogleHttp.ReadError("{\"error\":\"invalid_grant\",\"error_description\":\"Bad\"}").Reason);
        Assert.Null(GoogleHttp.ReadError("<html>").Reason);
    }

    // ---- YouTubeNight's rules (S5.4, S5.5, S5.17) ----

    private static readonly TimeSpan T0 = TimeSpan.FromHours(2);

    [Fact]
    public void Waiting_asks_every_ten_seconds()
    {
        Assert.Equal(YouTubeDue.LiveCheck, YouTubeNight.Due(YouTubeNightState.WaitingForLive, T0, null, null, false, null));
        Assert.Equal(YouTubeDue.Nothing, YouTubeNight.Due(YouTubeNightState.WaitingForLive, T0 + TimeSpan.FromSeconds(9), T0, null, false, null));
        Assert.Equal(YouTubeDue.LiveCheck, YouTubeNight.Due(YouTubeNightState.WaitingForLive, T0 + TimeSpan.FromSeconds(10), T0, null, false, null));
    }

    [Fact]
    public void Live_checks_health_once_a_minute_in_and_viewers_every_ten_minutes()
    {
        Assert.Equal(YouTubeDue.Nothing, YouTubeNight.Due(YouTubeNightState.Live, T0 + TimeSpan.FromSeconds(59), T0, T0, false, null));
        Assert.Equal(YouTubeDue.HealthCheck, YouTubeNight.Due(YouTubeNightState.Live, T0 + TimeSpan.FromMinutes(1), T0, T0, false, null));
        Assert.Equal(YouTubeDue.Nothing, YouTubeNight.Due(YouTubeNightState.Live, T0 + TimeSpan.FromMinutes(5), T0, T0, true, null));
        Assert.Equal(YouTubeDue.Viewers, YouTubeNight.Due(YouTubeNightState.Live, T0 + TimeSpan.FromMinutes(10), T0, T0, true, null));
        Assert.Equal(YouTubeDue.Nothing, YouTubeNight.Due(YouTubeNightState.Live, T0 + TimeSpan.FromMinutes(15), T0, T0, true, T0 + TimeSpan.FromMinutes(10)));
    }

    [Theory]
    [InlineData((int)YouTubeNightState.Off)]
    [InlineData((int)YouTubeNightState.Scheduled)]
    [InlineData((int)YouTubeNightState.Ended)]
    [InlineData((int)YouTubeNightState.QuotaGone)]
    [InlineData((int)YouTubeNightState.Failed)]
    public void Nothing_is_asked_when_not_waiting_or_live(int state)
    {
        Assert.Equal(YouTubeDue.Nothing, YouTubeNight.Due((YouTubeNightState)state, T0 + TimeSpan.FromHours(1), null, T0, false, null));
    }

    [Fact]
    public void Tonights_broadcast_is_found_by_title_and_one_on_air_wins()
    {
        var upcoming = new YouTubeBroadcast("up", "Club race night, Thu 12 Nov", "ready", "unlisted", Start, null, null, "");
        var live = upcoming with { Id = "live", LifeCycleStatus = "live" };
        var over = upcoming with { Id = "old", LifeCycleStatus = "complete" };
        var other = upcoming with { Id = "x", Title = "Club race night, Thu 6 Nov" };

        Assert.Equal("live", YouTubeNight.TonightsBroadcast(new[] { upcoming, over, live, other }, "club race night, Thu 12 Nov")!.Id);
        Assert.Equal("up", YouTubeNight.TonightsBroadcast(new[] { over, upcoming }, "Club race night, Thu 12 Nov")!.Id);
        Assert.Null(YouTubeNight.TonightsBroadcast(new[] { over, other }, "Club race night, Thu 12 Nov"));
    }

    [Theory]
    [InlineData("noData", (int)YouTubeLight.Red, YouTubeWords.NotGettingPicture)]
    [InlineData("bad", (int)YouTubeLight.Amber, YouTubeWords.PoorPicture)]
    [InlineData("good", (int)YouTubeLight.Green, null)]
    public void Stream_health_turns_the_light(string health, int light, string? words)
    {
        Assert.Equal(((YouTubeLight)light, words), YouTubeNight.ForHealth(health));
    }

    [Theory]
    [InlineData(null, "ultraLow")]
    [InlineData("low", "low")]
    [InlineData("LOW", "low")]
    [InlineData("normal", "ultraLow")]
    public void Only_ultra_low_or_low_go_to_youtube(string? setting, string expected)
    {
        Assert.Equal(expected, YouTubeLive.LatencyFor(setting));
    }

    [Theory]
    [InlineData("public", "public")]
    [InlineData("private", "private")]
    [InlineData("", "unlisted")]
    [InlineData("anything", "unlisted")]
    public void Privacy_is_the_clubs_choice_or_unlisted(string setting, string expected)
    {
        Assert.Equal(expected, YouTubeLive.PrivacyFor(setting));
    }

    // ---- Settings (decisions 3 and 9) ----

    [Fact]
    public void A_new_laptop_starts_at_ultra_low_unlisted_not_for_kids_with_obs_following_go_live()
    {
        var settings = new AppSettings();

        Assert.Equal("ultraLow", settings.YouTubeLatency);
        Assert.Equal("unlisted", settings.YouTubePrivacy);
        Assert.False(settings.YouTubeMadeForKids);
        Assert.True(settings.ObsStartStopWithGoLive);
        Assert.Equal(string.Empty, settings.YouTubeClientId);
        Assert.Equal(string.Empty, settings.YouTubeClientSecretProtected);
        Assert.Equal(string.Empty, settings.YouTubeReusableStreamId);
    }

    [Fact]
    public void The_clubs_youtube_choices_survive_restore_defaults()
    {
        foreach (var name in new[]
        {
            nameof(AppSettings.YouTubeClientId), nameof(AppSettings.YouTubeClientSecretProtected), nameof(AppSettings.YouTubeClientFile),
            nameof(AppSettings.YouTubeReusableStreamId), nameof(AppSettings.YouTubePrivacy), nameof(AppSettings.YouTubeMadeForKids),
        })
        {
            Assert.Equal(SettingGroup.KeptOnRestore, SettingsTable.App[name]);
        }
    }

    [Fact]
    public void Tonights_plan_comes_from_the_settings_and_the_race_night()
    {
        var settings = new AppSettings { YouTubeReusableStreamId = "stream-1", YouTubePrivacy = "public", YouTubeMadeForKids = true, YouTubeLatency = "low" };
        var plan = YouTubeNightPlan.For(settings, "Upstate Mini Z", new DateTime(2026, 11, 13, 1, 0, 0));

        Assert.Equal("Upstate Mini Z race night, Thu 12 Nov", plan.Title);
        Assert.Equal("2026-11-12", plan.NightId);
        Assert.Equal("stream-1", plan.StreamId);
        Assert.Equal("public", plan.Privacy);
        Assert.True(plan.MadeForKids);
        Assert.Equal("low", plan.Latency);
    }

    [Fact]
    public void A_stream_never_prints_its_key()
    {
        var stream = new YouTubeStream("s1", "HeatCaller", "abcd-efgh-ijkl-mnop", "rtmps://a.rtmps.youtube.com/live2", "rtmp://a.rtmp.youtube.com/live2", "active", "good");

        Assert.DoesNotContain("abcd", stream.ToString());
        Assert.Equal("…mnop", stream.KeyEnding);
        Assert.DoesNotContain("efgh", Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(stream.KeyEnding)));
    }
}
