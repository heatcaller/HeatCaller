namespace HeatCaller.Tests;

using L = StreamChain.Light;
using R = StreamPageLayout.Row;
using S = StreamPageLayout.Step;

/// <summary>
/// The Stream page overhaul (29 Nov 2026, Asher: "it's a mess right now ...
/// it's confusing"; plans/stream-tab-redesign-plan.md, option H with the
/// fix guide): the rows, the set-up guide, the fix guide, the main button
/// and the night's problems, without a form.
/// </summary>
public class StreamPageLayoutTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

    private static StreamChain.Status Link(StreamChain.LinkId id, L light, string words = "words", StreamChain.Fix fix = StreamChain.Fix.None) =>
        new(id, id.ToString(), light, words, fix);

    private static IReadOnlyList<StreamChain.Status> Chain(L camera = L.Green, L sound = L.Green, L upload = L.Green, L youTube = L.Green, L heatCaller = L.Green, L phones = L.Green) =>
    [
        Link(StreamChain.LinkId.CameraAndObs, camera, "camera words", camera == L.Green ? StreamChain.Fix.None : StreamChain.Fix.StartObs),
        Link(StreamChain.LinkId.Sound, sound),
        Link(StreamChain.LinkId.ObsToYouTube, upload, "upload words"),
        Link(StreamChain.LinkId.YouTube, youTube),
        Link(StreamChain.LinkId.HeatCaller, heatCaller, "heatcaller words"),
        Link(StreamChain.LinkId.Phones, phones, "phones words"),
    ];

    private static readonly StreamPageLayout.GraphicsFacts Graphics = new(true, true, "Race night (auto)", true, 9, 16);

    private static StreamPageLayout.RowLook Look(R row, L light, StreamChain.Fix fix = StreamChain.Fix.None) =>
        new(row, StreamPageLayout.RowName(row), light, row + " words", fix);

    [Fact]
    public void The_six_rows_come_from_the_six_links_with_heatcaller_folded_into_phones()
    {
        var rows = StreamPageLayout.Rows(Chain(upload: L.Amber, heatCaller: L.Red), Graphics);

        Assert.Equal(StreamPageLayout.AllRows, rows.Select(r => r.Row));
        Assert.Equal(["Camera and OBS", "Graphics", "Sound", "YouTube", "Upload", "Drivers' phones"], rows.Select(r => r.Name));
        Assert.Equal("upload words", rows.Single(r => r.Row == R.Upload).Words);

        // The worse of HeatCaller and Phones shows on Drivers' phones.
        var phones = rows.Single(r => r.Row == R.Phones);
        Assert.Equal(L.Red, phones.Light);
        Assert.Equal("heatcaller words", phones.Words);
        Assert.Equal("phones words", StreamPageLayout.Rows(Chain(), Graphics).Single(r => r.Row == R.Phones).Words);
    }

    [Fact]
    public void Graphics_is_green_with_the_look_and_amber_without_the_phone_pages_server()
    {
        Assert.Equal("Race night (auto) · follows the race by itself", StreamPageLayout.GraphicsRow(Graphics).Words);
        Assert.Equal("Upstate · 9 of 16 graphics showing", StreamPageLayout.GraphicsRow(Graphics with { LookName = "Upstate", FollowsTheRace = false }).Words);

        var off = StreamPageLayout.GraphicsRow(Graphics with { ServerRunning = false });
        Assert.Equal(L.Amber, off.Light);
        Assert.Equal(StreamChain.Fix.StartWebServer, off.Fix);
        Assert.Equal(L.Off, StreamPageLayout.GraphicsRow(Graphics with { VideoOn = false }).Light);
    }

    [Fact]
    public void Set_up_is_each_step_green_once_and_an_existing_club_starts_from_what_is_green_now()
    {
        var allGreen = new StreamPageLayout.GuideFacts { VideoOn = true, YouTubeChosen = true, ServerRunning = true, Camera = L.Green, Sound = L.Green, Tested = true };
        Assert.True(StreamPageLayout.SetUp(StreamPageLayout.Done([], allGreen)));

        // A later night with OBS closed: still set up (it was saved), so a red row, not an unfinished guide.
        var saved = StreamPageLayout.AllSteps.Select(s => s.ToString());
        var obsClosed = allGreen with { Camera = L.Red };
        Assert.True(StreamPageLayout.SetUp(StreamPageLayout.Done(saved, obsClosed)));

        // A first visit: nothing saved, video off.
        var first = StreamPageLayout.Done([], new StreamPageLayout.GuideFacts());
        Assert.Empty(first);
        Assert.Equal(S.TurnOn, StreamPageLayout.FirstToDo(first));

        // Half way: the next step to do is the first not done.
        var half = StreamPageLayout.Done(["TurnOn", "YouTube", "Graphics", "nonsense"], new StreamPageLayout.GuideFacts { VideoOn = true });
        Assert.Equal(S.CameraAndObs, StreamPageLayout.FirstToDo(half));
        Assert.Equal("3 of 6 done", StreamPageLayout.Progress(half));
    }

    [Fact]
    public void The_guide_and_the_rows_are_one_value_each_way()
    {
        foreach (var step in StreamPageLayout.AllSteps)
        {
            if (StreamPageLayout.RowFor(step) is { } row)
            {
                Assert.Equal(step, StreamPageLayout.StepFor(row));
            }

            Assert.False(string.IsNullOrWhiteSpace(StreamPageLayout.StepWords(step)), step.ToString());
        }

        Assert.Null(StreamPageLayout.StepFor(R.Upload));
        Assert.Null(StreamPageLayout.StepFor(R.Phones));
        Assert.Null(StreamPageLayout.RowFor(S.TurnOn));
        Assert.Null(StreamPageLayout.RowFor(S.Test));
    }

    [Fact]
    public void The_fix_guide_waits_out_a_blip_and_opens_after_the_grace()
    {
        Assert.False(StreamPageLayout.ShouldOpen(null, Now, startingUp: false));
        Assert.False(StreamPageLayout.ShouldOpen(Now.AddSeconds(-4), Now, startingUp: false));
        Assert.True(StreamPageLayout.ShouldOpen(Now.AddSeconds(-5), Now, startingUp: false));
        Assert.False(StreamPageLayout.ShouldOpen(Now.AddSeconds(-8), Now, startingUp: true));
        Assert.True(StreamPageLayout.ShouldOpen(Now.AddSeconds(-10), Now, startingUp: true));
    }

    [Fact]
    public void Two_problems_give_two_steps_in_row_order_with_the_second_waiting_for_obs()
    {
        IReadOnlyList<StreamPageLayout.RowLook> rows =
        [
            Look(R.CameraAndObs, L.Red, StreamChain.Fix.StartObs),
            Look(R.Graphics, L.Green),
            Look(R.Sound, L.Amber, StreamChain.Fix.SetUpObs),
            Look(R.YouTube, L.Green),
            Look(R.Upload, L.Green),
            Look(R.Phones, L.Green),
        ];

        // Bug hunt 27 L10: OBS isn't open here (Start OBS), so OBS itself is wrong and Sound still waits for it.
        var steps = StreamPageLayout.FixSteps(rows, _ => true, obsItselfWrong: true);

        Assert.Equal([R.CameraAndObs, R.Sound], steps.Select(s => s.Row));
        Assert.Null(steps[0].WaitsFor);
        Assert.Equal(R.CameraAndObs, steps[1].WaitsFor);
        Assert.All(steps, s => Assert.True(s.ByItself));
        Assert.Equal("Still fine: Graphics · YouTube · Upload · Drivers' phones", StreamPageLayout.StillFine(rows));
        Assert.Equal("2 things need you before going live", StreamPageLayout.FixTitle(2, live: false));
        Assert.Equal("1 thing needs you while live", StreamPageLayout.FixTitle(1, live: true));

        // Within the grace, nothing yet.
        Assert.Empty(StreamPageLayout.FixSteps(rows, _ => false, obsItselfWrong: true));
    }

    [Fact]
    public void The_main_button_is_fix_both_when_heatcaller_can_do_both_and_the_persons_step_when_not()
    {
        var both = new List<StreamPageLayout.FixStep>
        {
            new(R.CameraAndObs, "OBS isn't open", StreamChain.Fix.StartObs, true, null),
            new(R.Sound, "sound", StreamChain.Fix.SetUpObs, true, R.CameraAndObs),
        };

        Assert.Equal(new StreamPageLayout.MainButton("Fix both", StreamPageLayout.MainAction.FixAll), StreamPageLayout.MainButtonFor(true, false, false, both, false));
        Assert.Equal("Fix all 3", StreamPageLayout.MainButtonFor(true, false, false, [.. both, both[1] with { Row = R.Upload }], false).Text);

        var withPerson = new List<StreamPageLayout.FixStep> { both[0], new(R.YouTube, "sign in", StreamChain.Fix.SignInToYouTube, false, null) };
        var main = StreamPageLayout.MainButtonFor(true, false, false, withPerson, false);
        Assert.Equal(StreamPageLayout.MainAction.Fix, main.Action);
        Assert.Equal("Sign in with YouTube", main.Text);

        Assert.Equal("Start OBS", StreamPageLayout.MainButtonFor(true, false, false, [both[0]], false).Text);
        Assert.Equal("Go live", StreamPageLayout.MainButtonFor(true, false, false, [], false).Text);
        Assert.Equal("Turn it on", StreamPageLayout.MainButtonFor(false, false, false, both, false).Text);
    }

    [Fact]
    public void While_live_a_black_camera_makes_be_right_back_the_main_button_until_it_is_on()
    {
        var camera = new List<StreamPageLayout.FixStep> { new(R.CameraAndObs, "black", StreamChain.Fix.RestartCamera, true, null) };

        // While racing (bug hunt 26 #8: the picture counts only then).
        Assert.True(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Black, racing: true));
        // A Camera and OBS problem alone (a laptop skipping frames) is not, since 29 Nov 2026.
        Assert.False(StreamPageLayout.ViewersSeeIt(camera, StreamChain.Picture.Unknown, racing: true));
        Assert.False(StreamPageLayout.ViewersSeeIt([new(R.Sound, "s", StreamChain.Fix.None, false, null)], StreamChain.Picture.Moving, racing: true));

        Assert.Equal(StreamPageLayout.MainAction.BeRightBack, StreamPageLayout.MainButtonFor(true, true, false, camera, true).Action);
        Assert.Equal(StreamPageLayout.MainAction.Stop, StreamPageLayout.MainButtonFor(true, true, true, camera, true).Action);
        Assert.Equal(StreamPageLayout.MainAction.Stop, StreamPageLayout.MainButtonFor(true, true, false, [], false).Action);

        Assert.Equal("The camera went black 20 seconds ago.", StreamPageLayout.LiveProblemWords(StreamChain.Picture.Black, TimeSpan.FromSeconds(20), "x"));
        Assert.Equal("The camera picture froze 2 min ago.", StreamPageLayout.LiveProblemWords(StreamChain.Picture.Frozen, TimeSpan.FromMinutes(2.5), "x"));
        Assert.Equal("The upload can't keep up (30 seconds ago).", StreamPageLayout.LiveProblemWords(StreamChain.Picture.Moving, TimeSpan.FromSeconds(30), "The upload can't keep up."));
    }

    [Fact]
    public void Back_to_the_race_by_itself_only_after_heatcallers_own_be_right_back()
    {
        Assert.True(StreamPageLayout.BackToTheRaceByItself(true, heatCallerPutItOn: true, StreamChain.Picture.Moving));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(true, heatCallerPutItOn: false, StreamChain.Picture.Moving));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(true, heatCallerPutItOn: true, StreamChain.Picture.Black));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(false, heatCallerPutItOn: true, StreamChain.Picture.Moving));
    }

    [Fact]
    public void The_header_line_says_not_live_with_the_upload_or_how_long_live()
    {
        Assert.Equal("Not live · 39.4 Mbps up · 1080p30", StreamPageLayout.HeaderLine(true, false, TimeSpan.Zero, null, 39.4, "1080p30"));
        Assert.Equal("Not live", StreamPageLayout.HeaderLine(true, false, TimeSpan.Zero, null, 0, null));
        Assert.Equal("LIVE 1:24:05 · 37 watching", StreamPageLayout.HeaderLine(true, true, new TimeSpan(1, 24, 5), 37, 0, null));
        Assert.Equal("LIVE 2:46", StreamPageLayout.HeaderLine(true, true, TimeSpan.FromSeconds(166), null, 0, null));
        Assert.Equal("Race video is off", StreamPageLayout.HeaderLine(false, false, TimeSpan.Zero, null, 0, null));
    }

    [Fact]
    public void The_night_keeps_each_problem_with_how_long_it_lasted_and_what_fixed_it()
    {
        var log = new StreamProblemLog();
        IReadOnlyList<StreamPageLayout.RowLook> Rows(L camera) => [Look(R.CameraAndObs, camera, StreamChain.Fix.RestartCamera), Look(R.Upload, L.Green)];

        // A two-second blip isn't a problem.
        log.Update(Rows(L.Red), Now);
        log.Update(Rows(L.Green), Now.AddSeconds(2));
        Assert.Empty(log.Problems);

        // A real one: 1 min 12 s, fixed by the cable.
        var start = Now.AddMinutes(1);
        log.Update(Rows(L.Red), start);
        Assert.Equal(start, log.BadSince(R.CameraAndObs));
        log.Update(Rows(L.Red), start.AddSeconds(6));
        log.Fixing(R.CameraAndObs, "cable");
        log.Update(Rows(L.Green), start.AddSeconds(72));

        var p = Assert.Single(log.Problems);
        Assert.Equal(start.AddSeconds(72), p.EndUtc);
        Assert.Equal("1 problem tonight: Camera and OBS 1:12 (cable)", log.NightWords());
        Assert.Null(log.BadSince(R.CameraAndObs));
    }

    [Fact]
    public void A_problem_before_going_live_is_not_one_of_tonights_problems_but_still_waits_its_grace()
    {
        var log = new StreamProblemLog();
        IReadOnlyList<StreamPageLayout.RowLook> Rows(L camera) => [Look(R.CameraAndObs, camera, StreamChain.Fix.StartObs)];

        log.Update(Rows(L.Red), Now, live: false);
        log.Update(Rows(L.Red), Now.AddSeconds(30), live: false);
        Assert.Equal(Now, log.BadSince(R.CameraAndObs));
        log.Update(Rows(L.Green), Now.AddSeconds(40), live: false);

        Assert.Empty(log.Problems);
        Assert.Equal(string.Empty, log.NightWords());
    }

    [Fact]
    public void Three_drops_in_ten_minutes_say_the_upload_keeps_dropping()
    {
        var log = new StreamProblemLog();
        IReadOnlyList<StreamPageLayout.RowLook> Rows(L upload) => [Look(R.Upload, upload)];
        var t = Now;

        for (var i = 0; i < 3; i++)
        {
            log.Update(Rows(L.Red), t);
            log.Update(Rows(L.Red), t.AddSeconds(6));
            log.Update(Rows(L.Green), t.AddSeconds(20));
            t = t.AddMinutes(3);
        }

        Assert.Equal("The upload has dropped 3 times in 10 minutes. A cable instead of Wi-Fi would help.", log.FlakyWords(R.Upload, t));
        Assert.Null(log.FlakyWords(R.Upload, t.AddMinutes(20)));
        Assert.Equal(string.Empty, new StreamProblemLog().NightWords());
    }
}
