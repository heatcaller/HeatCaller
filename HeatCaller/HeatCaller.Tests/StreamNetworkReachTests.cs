using System.Net;
using System.Net.Sockets;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The OBS PC and this laptop's Windows settings (1 Dec 2026, Asher: "if the
/// firewall rule hasn't been completed, heatcaller should recognize that and
/// fix it automatically"; plans/stream-network-setup-plan.md). Every case is
/// worked out from a made-up snapshot: nothing here reads or changes the
/// real firewall, which differs on the CI runner.
/// </summary>
public sealed class StreamNetworkReachTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    private static NetworkReach.Rule Ours(int profiles = NetworkReach.Private, bool enabled = true) =>
        new("HeatCaller web 8080", enabled, Inbound: true, Allow: true, Protocol: 6, LocalPorts: "8080", Profiles: profiles);

    private static NetworkReach.Snapshot Snap(params NetworkReach.Rule[] rules) => new()
    {
        Port = 8080,
        ServerRunning = true,
        FirewallOn = true,
        Rules = rules,
        FacingProfile = NetworkReach.Private,
        FacingSure = true,
        NowUtc = Now,
    };

    // --- What a rule takes in ----------------------------------------------------------

    [Theory]
    [InlineData("8080", 8080, true)]
    [InlineData("80,8080", 8080, true)]
    [InlineData("8000-8100", 8080, true)]
    [InlineData("*", 8080, true)]
    [InlineData("Any", 8080, true)]
    [InlineData("80,443", 8080, false)]
    [InlineData("8081-8090", 8080, false)]
    public void A_rule_s_ports_are_read_as_Windows_writes_them(string ports, int port, bool takesIt) =>
        Assert.Equal(takesIt, NetworkReach.PortIn(ports, port));

    [Fact]
    public void A_rule_for_one_program_is_not_counted_either_way()
    {
        // The Windows HTTP service takes the port, not HeatCaller.exe (not
        // confirmed on a real block rule yet), so neither side is claimed.
        var program = Ours() with { ApplicationName = @"C:\HeatCaller\HeatCaller.exe" };
        Assert.False(NetworkReach.Covers(program, 8080, NetworkReach.Private));
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(program)));
    }

    [Fact]
    public void A_Store_app_s_rule_with_no_port_doesn_t_count_as_letting_the_port_in()
    {
        // WHY (1 Dec 2026, found on Asher's PC): Edge, Teams, Xbox and the
        // rest have rules naming no port and no program, only their package
        // or owner. 48 of them read as letting port 8080 in, so a missing
        // HeatCaller rule would never have shown.
        var edge = new NetworkReach.Rule("Microsoft Edge", true, true, true, 256, "", NetworkReach.AllProfiles, AppPackage: "S-1-15-2-3624051433");
        Assert.False(NetworkReach.Covers(edge, 8080, NetworkReach.Private));
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(edge)));
    }

    [Fact]
    public void A_rule_for_some_remote_addresses_only_isn_t_taken_for_every_caller()
    {
        // Review, 1 Dec 2026: a VPN's block for its own range stopped Go live
        // for an OBS PC outside it.
        var vpnBlock = new NetworkReach.Rule("VPN: block", true, true, Allow: false, 6, "8080", NetworkReach.AllProfiles, RemoteAddresses: "10.8.0.0/255.255.0.0");
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(Ours(), vpnBlock)));

        // An allow for the local subnet is where the OBS PC is; one for a single other address isn't.
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(Ours() with { RemoteAddresses = "LocalSubnet" })));
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(Ours() with { RemoteAddresses = "192.168.5.9" })));
    }

    [Fact]
    public void Block_all_incoming_is_named_and_a_default_of_allow_needs_no_rule()
    {
        // Review, 1 Dec 2026: "block all incoming connections" overrules
        // every rule, and was blamed on something between the PCs.
        var blockAll = Snap(Ours()) with { BlockAllInbound = true };
        Assert.Equal(NetworkReach.Verdict.BlockAll, NetworkReach.For(blockAll));
        Assert.Equal(NetworkSetup.Parts.None, NetworkReach.Missing(blockAll));
        Assert.Contains("block all incoming connections", NetworkReach.Words(NetworkReach.Verdict.BlockAll, 8080), StringComparison.Ordinal);

        // A firewall that lets in what no rule decides: no prompt for a rule it doesn't need.
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap() with { DefaultAllowsInbound = true }));
    }

    [Fact]
    public void A_disabled_outbound_or_UDP_rule_lets_nothing_in()
    {
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(Ours(enabled: false))));
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(Ours() with { Inbound = false })));
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(Snap(Ours() with { Protocol = 17 })));
    }

    // --- The verdict ---------------------------------------------------------------------

    [Fact]
    public void HeatCaller_s_own_rule_on_a_private_network_is_fine() =>
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(Ours())));

    [Fact]
    public void A_club_s_own_rule_counts_by_what_it_does_not_its_name() =>
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(new NetworkReach.Rule("IT: web 8000-9000", true, true, true, 256, "8000-9000", NetworkReach.AllProfiles))));

    [Fact]
    public void No_rule_with_the_firewall_on_is_no_rule()
    {
        var s = Snap();
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(s));
        Assert.Equal(NetworkSetup.Parts.FirewallRule, NetworkReach.Missing(s));
        Assert.Equal(StreamChain.Fix.LetObsPcIn, NetworkReach.FixFor(NetworkReach.Verdict.NoRule));
    }

    [Fact]
    public void The_firewall_off_for_that_network_lets_everything_in() =>
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap() with { FirewallOn = false }));

    [Fact]
    public void A_block_rule_wins_and_isn_t_HeatCaller_s_to_remove()
    {
        var block = new NetworkReach.Rule("Policy: no 8080", true, true, Allow: false, 6, "8080", NetworkReach.AllProfiles);
        var s = Snap(Ours(), block);

        Assert.Equal(NetworkReach.Verdict.Blocked, NetworkReach.For(s));
        Assert.Equal(NetworkSetup.Parts.None, NetworkReach.Missing(s));
        Assert.Equal(StreamChain.Fix.None, NetworkReach.FixFor(NetworkReach.Verdict.Blocked));
    }

    [Fact]
    public void Our_private_rule_on_a_public_network_is_the_network_s_setting_not_a_missing_rule()
    {
        var s = Snap(Ours()) with { FacingProfile = NetworkReach.Public };

        Assert.Equal(NetworkReach.Verdict.PublicNetwork, NetworkReach.For(s));
        Assert.Equal(NetworkSetup.Parts.None, NetworkReach.Missing(s));
        Assert.Equal(StreamChain.Fix.OpenNetworkSettings, NetworkReach.FixFor(NetworkReach.Verdict.PublicNetwork));

        // A guessed network is only "may be".
        Assert.StartsWith("Windows may be", NetworkReach.Words(NetworkReach.Verdict.PublicNetwork, 8080, facingSure: false));
        Assert.StartsWith("Windows treats", NetworkReach.Words(NetworkReach.Verdict.PublicNetwork, 8080, facingSure: true));
    }

    [Fact]
    public void A_server_for_this_laptop_only_needs_the_permission_and_any_missing_rule_in_one_prompt()
    {
        var s = Snap() with { ThisLaptopOnly = true };

        Assert.Equal(NetworkReach.Verdict.ThisLaptopOnly, NetworkReach.For(s));
        Assert.Equal(NetworkSetup.Parts.Both, NetworkReach.Missing(s));
        Assert.Equal(NetworkSetup.Parts.Reservation, NetworkReach.Missing(Snap(Ours()) with { ThisLaptopOnly = true }));
    }

    [Fact]
    public void The_server_off_is_its_own_light_and_says_nothing_here() =>
        Assert.Equal(NetworkReach.Verdict.NotKnown, NetworkReach.For(Snap() with { ServerRunning = false }));

    [Fact]
    public void Rules_that_couldn_t_be_read_are_no_reason_on_their_own() =>
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap() with { Rules = null }));

    [Fact]
    public void An_OBS_PC_that_should_be_asking_and_hasn_t_for_30_seconds_is_not_seen()
    {
        var waiting = Snap(Ours()) with { ShouldAskSinceUtc = Now.AddSeconds(-31) };
        Assert.Equal(NetworkReach.Verdict.NotSeen, NetworkReach.For(waiting));

        // Asked a moment ago: fine. Only just expected to: give it its 30 s.
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(waiting with { ObsPcAskedUtc = Now.AddSeconds(-2) }));
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(Ours()) with { ShouldAskSinceUtc = Now.AddSeconds(-10) }));

        // Not expected to ask at all (OBS off HeatCaller's scenes): never "not seen".
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(Snap(Ours())));
        Assert.Equal(NetworkSetup.Parts.None, NetworkReach.Missing(waiting));
    }

    [Fact]
    public void The_network_guess_takes_the_worst_active_profile()
    {
        Assert.Equal(NetworkReach.Public, NetworkReach.GuessedProfile(NetworkReach.Private | NetworkReach.Public));
        Assert.Equal(NetworkReach.Private, NetworkReach.GuessedProfile(NetworkReach.Private));
        Assert.Null(NetworkReach.GuessedProfile(0));
        Assert.Equal(NetworkReach.Public, NetworkReach.ProfileOfCategory(0));
        Assert.Equal(NetworkReach.Private, NetworkReach.ProfileOfCategory(1));
    }

    [Fact]
    public void Open_network_settings_goes_to_the_kind_of_network_the_OBS_link_uses()
    {
        Assert.Equal("ms-settings:network-wifi", NetworkReach.SettingsPageFor(true));
        Assert.Equal("ms-settings:network-ethernet", NetworkReach.SettingsPageFor(false));
        Assert.Equal("ms-settings:network-status", NetworkReach.SettingsPageFor(null));
    }

    // --- The fix, by parts ----------------------------------------------------------------

    [Fact]
    public void A_firewall_only_fix_never_touches_the_permission_a_running_server_holds()
    {
        var script = NetworkSetup.ScriptText(8080, NetworkSetup.Parts.FirewallRule);

        Assert.DoesNotContain("urlacl", script, StringComparison.Ordinal);
        Assert.Contains(NetworkSetup.FirewallCommand(8080), script, StringComparison.Ordinal);
    }

    [Fact]
    public void A_permission_only_fix_leaves_the_firewall_alone()
    {
        var script = NetworkSetup.ScriptText(8080, NetworkSetup.Parts.Reservation);

        Assert.DoesNotContain("advfirewall", script, StringComparison.Ordinal);
        Assert.Contains(NetworkSetup.UrlAclCommand(8080), script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_button_still_makes_both()
    {
        var both = NetworkSetup.ScriptText(8080);
        Assert.Equal(both, NetworkSetup.ScriptText(8080, NetworkSetup.Parts.Both));
        Assert.Contains("urlacl", both, StringComparison.Ordinal);
        Assert.Contains("advfirewall", both, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_part_fix_says_what_it_made_and_never_the_other_half()
    {
        var rule = NetworkSetup.Read(NetworkSetup.ExitBothDone, string.Empty, 8080, NetworkSetup.Parts.FirewallRule);
        Assert.True(rule.Done);
        Assert.Contains("firewall", rule.Message, StringComparison.Ordinal);

        var refused = NetworkSetup.Read(NetworkSetup.ExitUrlAclFailed, string.Empty, 8080, NetworkSetup.Parts.Reservation);
        Assert.False(refused.Done);
        Assert.DoesNotContain("firewall rule was added", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_to_make_runs_nothing()
    {
        var result = await NetworkSetup.RunAsync(8080, NetworkSetup.Parts.None);
        Assert.True(result.Done);
    }

    // --- The server ------------------------------------------------------------------------

    [Fact]
    public void Only_a_refusal_for_want_of_permission_falls_back_to_this_laptop()
    {
        Assert.Equal("http://localhost:8080/", WebServerService.FallbackPrefix(8080, 5));
        Assert.Null(WebServerService.FallbackPrefix(8080, 183));
        Assert.Null(WebServerService.FallbackPrefix(8080, 32));
    }

    [Theory]
    [InlineData("/overlay", true)]
    [InlineData("/overlay/auto", true)]
    [InlineData("/api/overlay-version", true)]
    [InlineData("/broadcast", true)]
    [InlineData("/stream-audio", true)]
    [InlineData("/api/state", false)]
    [InlineData("/remote", false)]
    [InlineData("/checkin", false)]
    [InlineData("/overlayx", false)]
    public void Only_pages_OBS_asks_for_and_phones_don_t_prove_the_OBS_PC_got_through(string path, bool obsOnly) =>
        Assert.Equal(obsOnly, WebServerService.IsStreamPagePath(path));

    [Fact]
    public async Task The_server_always_starts_and_says_when_it_is_for_this_laptop_only()
    {
        // On a PC with no permission for this port it runs on localhost; on
        // one running as administrator (the CI runner) everywhere. Never
        // not at all, which is what a fresh install used to get.
        var server = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings { DisplayLook = Looks.MidnightKey });
        var port = FreePort();

        try
        {
            Assert.True(server.Start(port, out var error), error);
            Assert.True(server.IsRunning);
            Assert.Equal(!server.ThisLaptopOnly, server.ReachableByOthers);

            if (server.ThisLaptopOnly)
            {
                // No address another PC can use, and opening up without the
                // permission fails, leaving the server running.
                Assert.Null(server.UrlForAnotherPc(IPAddress.Parse("192.168.1.20")));
                Assert.False(server.OpenToOtherDevices(out var openError));
                Assert.False(string.IsNullOrEmpty(openError));
                Assert.True(server.IsRunning);
            }

            // This laptop asking for a stream page is never the OBS PC.
            using var http = new HttpClient();
            await http.GetAsync($"http://localhost:{port}/overlay/auto");
            Assert.Null(server.LastStreamPageFromElsewhere);
            Assert.Null(server.LastAskedFrom([IPAddress.Loopback]));
        }
        finally
        {
            server.Stop();
        }

        Assert.False(server.ThisLaptopOnly);
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    // --- The lights ------------------------------------------------------------------------

    private static StreamChain.Input Connected(NetworkReach.Verdict reach, bool obsHere = false) => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = obsHere ? "localhost" : "192.168.1.40",
        ObsOnThisPc = obsHere,
        ObsSetUp = true,
        WebServerRunning = true,
        WebPort = 8080,
        Reach = reach,
        Picture = StreamChain.Picture.Moving,
    };

    [Fact]
    public void Camera_and_OBS_says_the_OBS_PC_is_kept_out_with_the_button_that_lets_it_in()
    {
        var light = StreamChain.CameraAndObs(Connected(NetworkReach.Verdict.NoRule));

        Assert.Equal(StreamChain.Light.Amber, light.Light);
        Assert.Equal(StreamChain.Fix.LetObsPcIn, light.Fix);
        Assert.Contains("no graphics or sound", light.Words, StringComparison.Ordinal);
        Assert.Equal("Let the OBS PC in", StreamPageControl.FixWords(StreamChain.Fix.LetObsPcIn));

        // Live, it's red: viewers are getting the camera with nothing on it.
        Assert.Equal(StreamChain.Light.Red, StreamChain.CameraAndObs(Connected(NetworkReach.Verdict.NoRule) with { Obs = StreamChain.ObsState.Streaming }).Light);
    }

    [Fact]
    public void OBS_on_this_laptop_is_never_told_about_another_PC() =>
        Assert.DoesNotContain("OBS PC", StreamChain.CameraAndObs(Connected(NetworkReach.Verdict.NoRule, obsHere: true)).Words, StringComparison.Ordinal);

    [Fact]
    public void Fine_and_not_known_say_nothing()
    {
        Assert.False(StreamChain.ReachProblem(Connected(NetworkReach.Verdict.Fine)));
        Assert.False(StreamChain.ReachProblem(Connected(NetworkReach.Verdict.NotKnown)));
    }

    [Fact]
    public void The_sound_light_says_why_nothing_is_taking_the_sound()
    {
        var live = Connected(NetworkReach.Verdict.NoRule) with { Obs = StreamChain.ObsState.Streaming, StreamMixOn = true, StreamSoundTicked = true, SoundListeners = 0 };
        Assert.Equal(StreamChain.ObsPcKeptOutSoundWords, StreamChain.Sound(live).Words);

        var fine = live with { Reach = NetworkReach.Verdict.Fine };
        Assert.NotEqual(StreamChain.ObsPcKeptOutSoundWords, StreamChain.Sound(fine).Words);
    }

    [Fact]
    public void The_graphics_row_and_its_setup_step_wait_for_the_OBS_PC()
    {
        var kept = StreamPageLayout.GraphicsRow(new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 0, 0, "kept out", StreamChain.Fix.LetObsPcIn));
        Assert.Equal(StreamChain.Light.Amber, kept.Light);
        Assert.Equal(StreamChain.Fix.LetObsPcIn, kept.Fix);

        var facts = new StreamPageLayout.GuideFacts { VideoOn = true, ServerRunning = true, ObsPcKeptOut = true };
        Assert.False(StreamPageLayout.StepGreen(StreamPageLayout.Step.Graphics, facts));
        Assert.True(StreamPageLayout.StepGreen(StreamPageLayout.Step.Graphics, facts with { ObsPcKeptOut = false }));

        // Fix all lets it in, as Go live does.
        Assert.True(StreamPageLayout.FixesItself(StreamChain.Fix.LetObsPcIn));
    }

    [Fact]
    public void Test_the_stream_passes_the_graphics_only_once_the_OBS_PC_has_loaded_them()
    {
        StreamWiring.TestLine Graphics(StreamWiring.TestFacts f) => StreamWiring.TestLines(f).Single(l => l.Check == StreamWiring.TestCheck.OverlayAnswering);
        var answered = new StreamWiring.TestFacts { OverlayAnswered = true, ObsPcElsewhere = true };

        Assert.Null(Graphics(answered).Passed);
        Assert.True(Graphics(answered with { ObsPcLoaded = true }).Passed);

        var failed = Graphics(answered with { ObsPcLoaded = false, ObsPcKeptOutWords = "Windows' firewall has no rule." });
        Assert.False(failed.Passed);
        Assert.Contains("Windows' firewall has no rule.", failed.Words, StringComparison.Ordinal);

        // OBS on this laptop: as before.
        Assert.True(Graphics(new StreamWiring.TestFacts { OverlayAnswered = true }).Passed);
    }

    // --- The flows ------------------------------------------------------------------------

    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Said { get; } = new();

        public List<StreamRun.Id> Steps { get; } = new();

        public void SayLive(string words) => Said.Add(words);

        public void SayObs(string words) => Said.Add(words);

        public void SayYouTube(string words) { }

        public bool Confirm(string question, string title) => true;

        public (string Server, string Key)? AskForClubStreamKey() => null;

        public void ShowStreamKey(string server, string key) { }

        public void HideStreamKey() { }

        public void ShowBeRightBack(bool on) { }

        public void SetChapters(string block, bool showCopyButton) { }

        public void ShowTesting(bool on) { }

        public bool YouTubeStudioShowsPicture => false;

        public void ShowTestLines(string lines, string? phoneLink) { }

        public void LookAtObsSoon() { }

        public void VideoFieldsChanged() { }

        public void CheckTheLinkSoon() { }

        public void AskTheRelaySoon() { }

        public void RunStep(StreamRun.Report report)
        {
            if (report.Id is { } id)
            {
                Steps.Add(id);
            }
        }
    }

    private sealed class Windows
    {
        public NetworkReach.Snapshot Now { get; set; } = Snap();

        public List<NetworkSetup.Parts> Asked { get; } = new();

        public bool Allow { get; set; } = true;

        /// <summary>The change Windows takes leaves the OBS PC out all the same (a policy-managed firewall).</summary>
        public bool Ignored { get; set; }

        public int Fixes { get; private set; }

        public Task<NetworkSetup.Result> Fix(NetworkSetup.Parts parts, CancellationToken token)
        {
            Asked.Add(parts);

            if (Ignored)
            {
                return Task.FromResult(new NetworkSetup.Result(true, "done"));
            }

            if (!Allow)
            {
                return Task.FromResult(new NetworkSetup.Result(false, "Nothing was changed - the administrator prompt was answered No."));
            }

            Now = Now with { ThisLaptopOnly = false, Rules = [.. Now.Rules ?? [], Ours(NetworkReach.Private | NetworkReach.Domain)] };
            Fixes++;
            return Task.FromResult(new NetworkSetup.Result(true, "done"));
        }
    }

    private static (StreamNightFlow Flow, Screen Screen) FlowWith(Windows windows, bool obsHere = false)
    {
        var settings = new AppSettings { VideoEnabled = true, VideoObsHost = obsHere ? "localhost" : "192.168.1.40" };
        var screen = new Screen();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => new StreamTonight(null, DateTime.UtcNow),
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
            ObsOnThisPc = () => obsHere,
            ServerRunning = () => true,
            Reach = () => windows.Now,
            ReadReach = _ => Task.FromResult<NetworkReach.Snapshot?>(windows.Now),
            LetObsPcIn = windows.Fix,
        }, screen);

        return (flow, screen);
    }

    [Fact]
    public async Task The_missing_rule_is_made_in_one_prompt_and_the_run_carries_on()
    {
        var windows = new Windows();
        var (flow, screen) = FlowWith(windows);

        Assert.Null(await flow.LetObsPcInAsync(CancellationToken.None));
        Assert.Equal([NetworkSetup.Parts.FirewallRule], windows.Asked);
        Assert.Contains(StreamNightFlow.LettingObsPcInWords, screen.Said);
        Assert.Contains(StreamRun.Id.LetObsPcIn, screen.Steps);

        // Once made, a second press asks nothing.
        Assert.Null(await flow.LetObsPcInAsync(CancellationToken.None));
        Assert.Single(windows.Asked);
    }

    [Fact]
    public async Task A_No_to_Windows_stops_with_its_sentence_and_never_the_netsh_text()
    {
        var windows = new Windows { Allow = false };
        var (flow, _) = FlowWith(windows);

        var why = await flow.LetObsPcInAsync(CancellationToken.None);
        Assert.NotNull(why);
        Assert.DoesNotContain("netsh", why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_HeatCaller_can_t_make_is_said_without_a_prompt()
    {
        var block = new NetworkReach.Rule("Policy: no 8080", true, true, Allow: false, 6, "8080", NetworkReach.AllProfiles);
        var windows = new Windows { Now = Snap(Ours(), block) };
        var (flow, _) = FlowWith(windows);

        Assert.Equal(NetworkReach.Words(NetworkReach.Verdict.Blocked, 8080), await flow.LetObsPcInAsync(CancellationToken.None));
        Assert.Empty(windows.Asked);

        // A Public network that is only a guess is said, and the run carries on.
        windows.Now = Snap(Ours()) with { FacingProfile = NetworkReach.Public, FacingSure = false };
        Assert.Null(await flow.LetObsPcInAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_change_Windows_takes_that_still_leaves_the_OBS_PC_out_never_sends_the_director_round_again()
    {
        // Review, 1 Dec 2026: "Press Let the OBS PC in" after a fix that
        // didn't take was another prompt and another stop at every press.
        var windows = new Windows { Ignored = true };
        var (flow, _) = FlowWith(windows);

        Assert.Equal(NetworkReach.StillKeptOutWords(8080), await flow.LetObsPcInAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_laptop_on_a_domain_network_is_let_in_by_the_rule_HeatCaller_makes()
    {
        // Review, 1 Dec 2026: the rule was private only, so on a club's
        // domain network it never applied and every press remade it.
        Assert.Contains("profile=private,domain", NetworkSetup.FirewallCommand(8080), StringComparison.Ordinal);

        var windows = new Windows { Now = Snap(Ours()) with { FacingProfile = NetworkReach.Domain } };
        Assert.Equal(NetworkReach.Verdict.NoRule, NetworkReach.For(windows.Now));

        var (flow, _) = FlowWith(windows);
        Assert.Null(await flow.LetObsPcInAsync(CancellationToken.None));
        Assert.Equal(NetworkReach.Verdict.Fine, NetworkReach.For(windows.Now));
    }

    [Fact]
    public async Task OBS_on_this_laptop_never_asks()
    {
        var windows = new Windows();
        var (flow, _) = FlowWith(windows, obsHere: true);

        Assert.Null(await flow.LetObsPcInAsync(CancellationToken.None));
        Assert.Empty(windows.Asked);
    }

    [Fact]
    public async Task Fix_all_lets_the_OBS_PC_in_before_OBS_is_set_up()
    {
        var windows = new Windows { Now = Snap() with { ThisLaptopOnly = true } };
        var (flow, screen) = FlowWith(windows);

        Assert.True(await flow.FixWhatItCanAsync(CancellationToken.None));
        Assert.Equal([NetworkSetup.Parts.Both], windows.Asked);
        Assert.Contains(StreamRun.Id.LetObsPcIn, screen.Steps);
    }

    [Fact]
    public void Go_live_s_plan_counts_the_step_when_something_is_missing()
    {
        var plan = StreamRun.PlanFor(new StreamRun.PlanFacts { VideoOn = true, ObsPcNeedsLettingIn = true });
        Assert.Contains(StreamRun.Id.LetObsPcIn, plan);
        Assert.Equal(StreamRun.Who.Person, StreamRun.For(StreamRun.Id.LetObsPcIn).Who);
    }

    [Fact]
    public void An_OBS_PC_that_doesn_t_answer_names_that_PC_s_firewall_and_hands_over_its_command()
    {
        // WHY (1 Dec 2026, Asher: "does the firewall rule have to be setup on
        // the streaming PC?"): HeatCaller calls OBS on that PC's port, a
        // Windows firewall drops the call without a word, and HeatCaller
        // can't change another PC.
        var silent = Connected(NetworkReach.Verdict.Fine) with { Obs = StreamChain.ObsState.NotAnswering, ObsPort = 4455 };
        var light = StreamChain.CameraAndObs(silent);

        Assert.Equal(StreamChain.Fix.CopyObsPcFirewallCommand, light.Fix);
        Assert.Contains("that PC's firewall", light.Words, StringComparison.Ordinal);
        Assert.Equal("Copy the command for the OBS PC", StreamPageControl.FixWords(StreamChain.Fix.CopyObsPcFirewallCommand));

        // The command: inbound TCP on OBS's port, private only, safe to run twice.
        var command = NetworkReach.ObsPcFirewallCommand(4455);
        Assert.Contains("dir=in action=allow protocol=TCP localport=4455 profile=private", command, StringComparison.Ordinal);
        Assert.True(command.IndexOf("delete rule", StringComparison.Ordinal) < command.IndexOf("add rule", StringComparison.Ordinal));

        // OBS on this laptop, or a port that isn't OBS's usual one: as before.
        Assert.NotEqual(StreamChain.Fix.CopyObsPcFirewallCommand, StreamChain.CameraAndObs(silent with { ObsOnThisPc = true, ObsHost = "localhost" }).Fix);
        Assert.Equal(StreamChain.Fix.TryPort4455, StreamChain.CameraAndObs(silent with { ObsPort = 4456 }).Fix);
    }

    [Fact]
    public void Ready_to_race_never_calls_a_server_for_this_laptop_only_up_on_the_Wi_Fi()
    {
        var facts = new ReadyFacts(null, false, PhoneServerRunning: false, null, null, false, null, [], null, null, PhoneServerThisLaptopOnly: true);
        var line = ReadyChecklist.Build(facts, Now, null, new HashSet<string>()).Single(i => i.Key == "server");

        Assert.False(line.SeenDone);
        Assert.Contains("Set up phone pages", line.Words, StringComparison.Ordinal);
    }

    // --- Reading Windows --------------------------------------------------------------------

    [Fact]
    public void Reading_Windows_never_throws_and_needs_no_administrator()
    {
        // What it finds differs by PC; that it answers at all, without
        // elevating, is what's held here.
        var facts = NetworkReachReader.ReadNow(null);
        Assert.NotNull(facts);
    }
}
