using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The announcer's ear (co-announcer plan, phase 2 step 4): refused rather
/// than swapped when it is missing or is the speakers, nudges at a breath,
/// the name first, one every 8 s, and never in a silent part.
/// </summary>
public class BoothEarTests
{
    private static readonly SoundDevice Speakers = new("{speakers}", "Speakers (Realtek Audio)");
    private static readonly SoundDevice Earpiece = new("{ear}", "Headphones (USB Earpiece)");

    private static Nudge NudgeFor(string key, string name = "Mia", string shortLine = "never beaten Jake") =>
        new(NudgeKind.FirstsAndHistory, key, name, shortLine, "Mia has never beaten Jake.", DateTime.UtcNow, TimeSpan.FromMinutes(2));

    private sealed class Rig
    {
        public List<SoundDevice> Outputs { get; } = new() { Speakers, Earpiece };
        public string? SpeakersId { get; set; } = Speakers.Id;
        public DateTime Now { get; set; } = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);
        public List<(string Words, string Device)> Played { get; } = new();
        public BoothEar Ear { get; }

        public Rig()
        {
            Ear = new BoothEar(
                text => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(text)),
                (wav, id) =>
                {
                    lock (Played)
                    {
                        Played.Add((System.Text.Encoding.UTF8.GetString(wav), id));
                    }

                    return Task.CompletedTask;
                },
                () => Outputs,
                () => SpeakersId,
                () => Now)
            {
                EarId = Earpiece.Id,
            };
        }
    }

    [Fact]
    public void No_earpiece_picked_is_not_a_problem_and_says_nothing()
    {
        var rig = new Rig();
        rig.Ear.EarId = string.Empty;
        rig.Ear.Offer(NudgeFor("a"));

        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, humanTalking: false, atABreath: false));
        Assert.Null(rig.Ear.Problem);
        Assert.Empty(rig.Played);
    }

    [Fact]
    public void An_unplugged_earpiece_is_refused_and_nothing_falls_back_to_the_speakers()
    {
        var rig = new Rig();
        rig.Outputs.Remove(Earpiece);
        rig.Ear.Offer(NudgeFor("a"));

        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        Assert.Contains("isn't plugged in", rig.Ear.Problem);
        Assert.Empty(rig.Played);
    }

    [Fact]
    public void An_earpiece_that_became_the_speakers_is_refused_at_the_next_nudge()
    {
        var rig = new Rig();
        Assert.True(rig.Ear.CheckDevice());

        // Windows moves its default output to the earpiece mid-night.
        rig.SpeakersId = Earpiece.Id;
        rig.Ear.Offer(NudgeFor("a"));

        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        // Says why it thinks the earpiece is the speakers (6 Dec 2026, plans/announcer-layout-plan.md, section 4).
        Assert.Equal(EarRules.SpeakersLine, rig.Ear.Problem);
        Assert.Contains("Windows' default output", rig.Ear.Problem);
        Assert.Empty(rig.Played);
    }

    [Fact]
    public void A_nudge_goes_to_the_earpiece_by_id_with_the_name_first()
    {
        var rig = new Rig();
        rig.Ear.Offer(NudgeFor("a"));

        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        SpinUntil(() => rig.Played.Count == 1);
        Assert.Equal(("Mia. never beaten Jake", Earpiece.Id), rig.Played[0]);
    }

    [Fact]
    public void While_the_human_talks_the_nudge_waits_for_a_breath()
    {
        var rig = new Rig();
        rig.Ear.Offer(NudgeFor("a"));

        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, humanTalking: true, atABreath: false));
        Assert.NotNull(rig.Ear.Waiting);

        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, humanTalking: true, atABreath: true));
        SpinUntil(() => rig.Played.Count == 1);
    }

    [Fact]
    public void At_most_one_nudge_every_eight_seconds()
    {
        var rig = new Rig();
        rig.Ear.Offer(NudgeFor("a"));
        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        SpinUntil(() => rig.Played.Count == 1);

        rig.Now += TimeSpan.FromSeconds(7);
        rig.Ear.Offer(NudgeFor("b", "Jake", "fastest lap tonight"));
        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, false, false));

        rig.Now += TimeSpan.FromSeconds(1);
        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        SpinUntil(() => rig.Played.Count == 2);
        Assert.Equal("Jake. fastest lap tonight", rig.Played[1].Words);
    }

    [Theory]
    [InlineData(HumanRole.Silent)]
    [InlineData(HumanRole.BriefReminder)]
    [InlineData(HumanRole.AfterFlagCard)]
    [InlineData(HumanRole.NextBrief)]
    public void Nothing_goes_to_the_ear_in_the_parts_that_are_not_for_nudges(HumanRole role)
    {
        var rig = new Rig();
        rig.Ear.Offer(NudgeFor("a"));

        Assert.False(rig.Ear.TryNow(role, false, false));
        Assert.Empty(rig.Played);
    }

    [Fact]
    public void A_nudge_the_card_dropped_is_not_said_later()
    {
        var rig = new Rig();
        rig.Ear.Offer(NudgeFor("a"));
        rig.Ear.Offer(null);

        Assert.Null(rig.Ear.Waiting);
        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, false, false));
    }

    [Fact]
    public void A_nudge_is_said_once_a_night_however_long_the_card_shows_it()
    {
        var rig = new Rig();
        var nudge = NudgeFor("a");
        rig.Ear.Offer(nudge);
        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, false, false));
        SpinUntil(() => rig.Played.Count == 1);

        rig.Now += TimeSpan.FromSeconds(30);
        rig.Ear.Offer(nudge);
        Assert.False(rig.Ear.TryNow(HumanRole.Nudges, false, false));

        rig.Ear.NewNight();
        rig.Ear.Offer(nudge);
        Assert.True(rig.Ear.TryNow(HumanRole.Nudges, false, false));
    }

    [Fact]
    public void A_failed_play_is_shown_as_the_ear_problem()
    {
        var ear = new BoothEar(
            _ => Task.FromResult(new byte[] { 1 }),
            (_, _) => Task.FromException(new InvalidOperationException("device gone")),
            () => new[] { Earpiece },
            () => Speakers.Id,
            () => DateTime.UtcNow)
        { EarId = Earpiece.Id };

        ear.Offer(NudgeFor("a"));
        Assert.True(ear.TryNow(HumanRole.Nudges, false, false));
        SpinUntil(() => ear.Problem is not null);
        Assert.Contains("device gone", ear.Problem);
    }

    [Fact]
    public void Words_put_the_name_first_once()
    {
        Assert.Equal("Mia. never beaten Jake", EarRules.Words("Mia", "never beaten Jake"));
        Assert.Equal("Mia closing fast", EarRules.Words("Mia", "Mia closing fast"));
        Assert.Equal("closing fast", EarRules.Words(null, " closing fast "));
    }

    [Theory]
    [InlineData("Headset (Jabra Evolve 65 Hands-Free AG Audio)", "Headphones (Jabra Evolve 65 Stereo)", true)]
    [InlineData("Headset (Jabra Evolve 65 Hands-Free AG Audio)", "Headphones (USB Earpiece)", false)]
    [InlineData("Microphone (Shure MV7)", "Headphones (Shure MV7)", false)]
    [InlineData(null, "Headphones (Jabra Evolve 65 Stereo)", false)]
    public void Same_bluetooth_headset_is_spotted(string? mic, string ear, bool same) =>
        Assert.Equal(same, EarRules.SameBluetoothHeadset(mic, ear));

    [Fact]
    public void Nudge_gap_and_roles_are_the_rules_alone()
    {
        var now = DateTime.UtcNow;
        Assert.True(EarRules.MayNudge(HumanRole.EarGapsOnly, false, false, null, now));
        Assert.False(EarRules.MayNudge(HumanRole.Nudges, true, false, null, now));
        Assert.False(EarRules.MayNudge(HumanRole.Nudges, false, false, now.AddSeconds(-7.9), now));
        Assert.True(EarRules.MayNudge(HumanRole.Nudges, false, false, now.AddSeconds(-8), now));
    }

    private static void SpinUntil(Func<bool> done)
    {
        Assert.True(SpinWait.SpinUntil(done, TimeSpan.FromSeconds(5)), "Timed out waiting for the ear.");
    }
}

/// <summary>Lookback of the co-announcer phases (3 Dec 2026): the earpiece and Quiet.</summary>
public class BoothEarHandsTests
{
    [Theory]
    [InlineData("Nudges", false, false, true)]
    [InlineData("SpotterOnly", false, false, true)]
    [InlineData("Nudges", true, false, false)]
    [InlineData("Nudges", false, true, false)]
    [InlineData("SpotterOnly", true, true, false)]
    [InlineData("Silent", false, false, false)]
    [InlineData("BriefReminder", false, false, false)]
    public void A_card_goes_to_the_ear_only_for_nudges_and_never_through_Quiet_or_You_Take_It(string role, bool quiet, bool takenOver, bool offered) =>
        Assert.Equal(offered, EarRules.MayOffer(Enum.Parse<HumanRole>(role), quiet, takenOver));
}
