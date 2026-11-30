namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #49 (29 Nov 2026), the Cast tab. A seat's Play turns itself
/// off while its sample renders - a paid ElevenLabs request every press - but
/// setting the notices out again (another seat's Play finishing, Load Voices
/// answering, the tab shown again) switched every seat's Play back on. A
/// second press then bought a second take and played it over the first.
/// </summary>
public sealed class BugHunt25_CastControlTests
{
    [Theory]
    // Offered, something to play it with, nothing playing: on.
    [InlineData(true, true, false, true)]
    // Its sample is still being rendered: off, whatever set the notices out again.
    [InlineData(true, true, true, false)]
    // Not offered, or nothing to play it with.
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)]
    public void A_seats_play_button_stays_off_while_its_sample_is_being_made(bool offer, bool canPlay, bool playing, bool on)
    {
        Assert.Equal(on, CastControl.PlayButtonOn(offer, canPlay, playing));
    }

    [Fact]
    public void Setting_the_notices_out_again_does_not_switch_a_playing_seats_button_back_on()
    {
        var source = Source("CastControl.cs");

        var refresh = source[source.IndexOf("private void RefreshSeatNotices()", StringComparison.Ordinal)..];
        refresh = refresh[..refresh.IndexOf("private async Task PlayReplacementAsync(", StringComparison.Ordinal)];

        // From the rule, not from the offer alone.
        Assert.Contains("notice.Play.Enabled = PlayButtonOn(offer, PlayElevenLabsVoice is not null, notice.Playing);", refresh, StringComparison.Ordinal);
        Assert.DoesNotContain("notice.Play.Enabled = offer && PlayElevenLabsVoice is not null;", refresh, StringComparison.Ordinal);

        // And its "Playing ..." line is left alone meanwhile.
        Assert.Contains("if (!(notice.Playing && words is not null))", refresh, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_press_while_a_sample_renders_is_not_a_second_paid_take()
    {
        var source = Source("CastControl.cs");

        var play = source[source.IndexOf("private async Task PlayReplacementAsync(", StringComparison.Ordinal)..];
        play = play[..play.IndexOf("private void SwitchSeat(", StringComparison.Ordinal)];

        // Turned away at the door, marked before the render is asked for...
        var door = play.IndexOf("if (PlayElevenLabsVoice is not { } play || notice.Playing)", StringComparison.Ordinal);
        var marked = play.IndexOf("notice.Playing = true;", StringComparison.Ordinal);
        var render = play.IndexOf("problem = await play(", StringComparison.Ordinal);
        var cleared = play.IndexOf("notice.Playing = false;", StringComparison.Ordinal);
        var refreshed = play.IndexOf("RefreshSeatNotices();", StringComparison.Ordinal);

        Assert.True(door >= 0 && marked > door && render > marked, "the seat should be marked as playing before its sample is asked for");

        // ...and cleared once it is done, before the notices are set out again
        // (so the button comes back) and before the page-closed return.
        Assert.True(cleared > render && refreshed > cleared, "the mark should be cleared before the notices are set out again");
        Assert.True(cleared < play.IndexOf("if (IsDisposed)", StringComparison.Ordinal));
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file)).Replace("\r\n", "\n");
    }
}
