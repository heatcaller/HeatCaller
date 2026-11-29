namespace HeatCaller.Tests;

/// <summary>
/// The stream setup items the look-back left unbuilt (28 Nov 2026, stream
/// setup plan section 11): tonight's peak viewers in the sponsor report and
/// the closing checklist (S5.17), and the second-laptop sign-in warning
/// (S5.13).
/// </summary>
public class StreamSetupFinishTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Night = new(2026, 11, 28, 21, 0, 0, DateTimeKind.Local);

    // ---- S5.17: peak viewers ----

    [Fact]
    public void The_peak_is_kept_across_broadcast_objects_on_one_night()
    {
        var kept = (NightId: string.Empty, Peak: 0);
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 37);

        // A new sign-in made a new YouTubeNight, which starts at 0 and then sees 12.
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 0);
        kept = StreamWiring.KeepPeak(kept, "2026-11-28", 12);

        Assert.Equal(("2026-11-28", 37), kept);
    }

    [Fact]
    public void A_new_race_night_starts_the_peak_again()
    {
        var kept = StreamWiring.KeepPeak(("2026-11-27", 90), "2026-11-28", 5);
        Assert.Equal(("2026-11-28", 5), kept);
    }

    [Fact]
    public void The_peak_is_said_only_signed_in_tonight_and_above_nought()
    {
        Assert.Equal(37, StreamWiring.PeakToSay(true, ("2026-11-28", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(false, ("2026-11-28", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(true, ("2026-11-27", 37), "2026-11-28"));
        Assert.Null(StreamWiring.PeakToSay(true, ("2026-11-28", 0), "2026-11-28"));
    }

    [Fact]
    public void Sponsor_report_says_the_peak_viewers_when_there_is_one()
    {
        var sponsors = new[] { new SponsorBooking { Id = "a", Name = "Ralph's Tavern", Weight = 1, Enabled = true } };

        var with = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night, peakViewers: 37);
        var without = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night);
        var zero = SponsorReport.ForTheNight(sponsors, null, SponsorPlacement.Everywhere, "Club Night", Night, peakViewers: 0);

        Assert.Contains("Peak viewers on the stream: 37", with);
        Assert.DoesNotContain("Peak viewers", without);
        Assert.DoesNotContain("Peak viewers", zero);
        Assert.Equal(without, zero);
    }

    [Fact]
    public void NightClose_note_ends_with_the_peak_viewers_when_known()
    {
        Assert.Equal(" Peak viewers on the stream: 37.", NightClose.ViewersWords(37));
        Assert.Equal(string.Empty, NightClose.ViewersWords(null));
        Assert.Equal(string.Empty, NightClose.ViewersWords(0));
    }

    // ---- S5.13: a sign-in made on another laptop ----

    [Fact]
    public void The_card_warns_when_the_saved_sign_in_names_another_laptop()
    {
        var other = new YouTubeSignedIn("UC1", "Thunder Valley RC", "", "TIMING-PC", Now);

        Assert.Equal(
            "Signed in as Thunder Valley RC on TIMING-PC. " + YouTubeWords.OtherLaptopMaySignOut,
            StreamWiring.SignInWords(other, null, "STANDBY-PC"));
        Assert.Equal(
            "Signed in as Thunder Valley RC on TIMING-PC.",
            StreamWiring.SignInWords(other, null, "timing-pc"));
    }

    [Fact]
    public void Sign_in_warns_before_replacing_another_laptops_sign_in()
    {
        var other = new YouTubeSignedIn("UC1", "Thunder Valley RC", "", "TIMING-PC", Now);
        var mine = other with { Laptop = "STANDBY-PC" };

        Assert.Equal(YouTubeWords.OtherLaptopMaySignOut + " ", StreamWiring.SignInNote(other, "STANDBY-PC"));
        Assert.Equal(string.Empty, StreamWiring.SignInNote(mine, "STANDBY-PC"));
        Assert.Equal(YouTubeWords.UseClubChannel + " ", StreamWiring.SignInNote(null, "STANDBY-PC"));
    }
}
