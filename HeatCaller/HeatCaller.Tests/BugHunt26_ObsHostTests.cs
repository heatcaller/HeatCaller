using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026) #23: an OBS on a second PC was handed the
/// laptop's best-guess address for the overlay, the card and the sound -
/// the wrong network when the laptop is on two, and "localhost" when it has
/// no private address (a direct cable). And the once-a-minute follow wrote
/// that guess back over an address a director had corrected by hand.
/// </summary>
public sealed class BugHunt26_ObsHostTests
{
    private static readonly IPAddress Wifi = IPAddress.Parse("192.168.1.142");
    private static readonly IPAddress Cable = IPAddress.Parse("169.254.20.7");
    private static readonly IPAddress[] Own = [Wifi, Cable, IPAddress.Loopback];

    [Fact]
    public void BugHunt26_23_The_address_talking_to_obs_wins_over_the_guess()
    {
        // Two networks: the guess prefers the Wi-Fi (it has a gateway); OBS's PC is on the cable.
        Assert.Equal("169.254.20.7", ObsHost.HostForAnotherPc(Cable, "192.168.1.142"));

        // A direct cable and no private address: the guess was "localhost".
        Assert.Equal("169.254.20.7", ObsHost.HostForAnotherPc(Cable, null));
        Assert.Equal("169.254.20.7", ObsHost.HostForAnotherPc(Cable.MapToIPv6(), "localhost"));
    }

    [Fact]
    public void BugHunt26_23_With_the_link_down_it_falls_back_to_the_present_guess()
    {
        Assert.Equal("192.168.1.142", ObsHost.HostForAnotherPc(null, "192.168.1.142"));

        // A link whose own end is this PC says nothing about the network.
        Assert.Equal("192.168.1.142", ObsHost.HostForAnotherPc(IPAddress.Loopback, "192.168.1.142"));
        Assert.Equal("192.168.1.142", ObsHost.HostForAnotherPc(IPAddress.IPv6Loopback, " 192.168.1.142 "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void BugHunt26_23_Localhost_is_never_handed_to_another_pc(string? guess)
    {
        Assert.Null(ObsHost.HostForAnotherPc(null, guess));
        Assert.Null(ObsHost.HostForAnotherPc(IPAddress.Loopback, guess));
        Assert.Null(ObsHost.HostForAnotherPc(IPAddress.Parse("127.0.0.2"), guess));
    }

    [Fact]
    public void BugHunt26_23_An_ipv6_address_is_bracketed_and_a_link_local_one_is_not_used()
    {
        Assert.Equal("[fd00::7]", ObsHost.HostForAnotherPc(IPAddress.Parse("fd00::7"), null));
        Assert.Equal("192.168.1.142", ObsHost.HostForAnotherPc(IPAddress.Parse("fe80::1c2d"), "192.168.1.142"));
        Assert.Null(ObsHost.HostForAnotherPc(IPAddress.Parse("fe80::1c2d"), null));
    }

    [Fact]
    public void BugHunt26_23_An_address_that_is_the_laptops_own_on_the_right_port_reaches_it()
    {
        Assert.True(ObsHost.ReachesThisLaptop("http://169.254.20.7:8080/overlay/auto", 8080, Own));
        Assert.True(ObsHost.ReachesThisLaptop(" http://192.168.1.142:8080/stream-audio ", 8080, Own));

        // Another venue's address, the wrong port, a name, nothing.
        Assert.False(ObsHost.ReachesThisLaptop("http://10.0.0.7:8080/overlay/auto", 8080, Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://192.168.1.142:8081/overlay/auto", 8080, Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://race-laptop:8080/overlay/auto", 8080, Own));
        Assert.False(ObsHost.ReachesThisLaptop("", 8080, Own));
        Assert.False(ObsHost.ReachesThisLaptop(null, 8080, Own));

        // On another PC "localhost" is the other PC, though it is one of this laptop's own.
        Assert.False(ObsHost.ReachesThisLaptop("http://localhost:8080/overlay/auto", 8080, Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://127.0.0.1:8080/overlay/auto", 8080, Own));
    }

    [Theory]
    [InlineData("http://race-laptop:8080/overlay/auto")]
    [InlineData("http://RACE-LAPTOP:8080/overlay/auto")]
    [InlineData("http://race-laptop.local:8080/stream-audio")]
    [InlineData(" http://race-laptop:8080/overlay/auto ")]
    public void BugHunt26_23_Lookback_The_laptops_own_name_reaches_it_as_its_own_address_does(string obsHas)
    {
        // A name typed into OBS by hand was not a number, so it never "reached" and was written over every minute.
        Assert.True(ObsHost.ReachesThisLaptop(obsHas, 8080, "RACE-LAPTOP", Own));

        // So the once-a-minute follow leaves it alone while what HeatCaller wants hasn't moved.
        const string wanted = "http://192.168.1.142:8080/";
        Assert.False(ObsHost.FollowIsDue(obsHas, wanted, wanted, 8080, "RACE-LAPTOP", Own));
        Assert.True(ObsHost.FollowIsDue(obsHas, "http://169.254.20.7:8080/", wanted, 8080, "RACE-LAPTOP", Own));
    }

    [Fact]
    public void BugHunt26_23_Lookback_Another_pcs_name_the_wrong_port_and_localhost_still_do_not_reach_it()
    {
        Assert.False(ObsHost.ReachesThisLaptop("http://stream-pc:8080/overlay/auto", 8080, "RACE-LAPTOP", Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://race-laptop:8081/overlay/auto", 8080, "RACE-LAPTOP", Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://race-laptop.example.com:8080/overlay/auto", 8080, "RACE-LAPTOP", Own));

        // On another PC "localhost" is the other PC, whatever this laptop is called.
        Assert.False(ObsHost.ReachesThisLaptop("http://localhost:8080/overlay/auto", 8080, "RACE-LAPTOP", Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://localhost:8080/overlay/auto", 8080, "localhost", Own));
        Assert.False(ObsHost.ReachesThisLaptop("http://127.0.0.1:8080/overlay/auto", 8080, "RACE-LAPTOP", Own));

        // No name known counts no name; the laptop's own addresses still reach it.
        Assert.False(ObsHost.ReachesThisLaptop("http://race-laptop:8080/overlay/auto", 8080, string.Empty, Own));
        Assert.True(ObsHost.ReachesThisLaptop("http://169.254.20.7:8080/overlay/auto", 8080, "RACE-LAPTOP", Own));
        Assert.True(ObsHost.FollowIsDue("http://stream-pc:8080/overlay/auto", "http://192.168.1.142:8080/", "http://192.168.1.142:8080/", 8080, "RACE-LAPTOP", Own));
    }

    [Fact]
    public void BugHunt26_23_A_hand_corrected_address_is_left_alone_and_a_stale_one_still_follows()
    {
        const string wanted = "http://192.168.1.142:8080/";

        // The director pointed OBS at the laptop's cable address; HeatCaller
        // wants what it wanted a minute ago. It used to be rewritten every minute.
        Assert.False(ObsHost.FollowIsDue("http://169.254.20.7:8080/overlay/auto", wanted, wanted, 8080, Own));
        Assert.False(ObsHost.FollowIsDue("http://169.254.20.7:8080/overlay/auto", wanted, "http://192.168.1.142:8080", 8080, Own));

        // Another venue's address no longer reaches the laptop: it follows (S3.3, hunt 25 #19).
        Assert.True(ObsHost.FollowIsDue("http://10.0.0.7:8080/overlay/auto", wanted, wanted, 8080, Own));

        // "localhost" on another PC never reached it.
        Assert.True(ObsHost.FollowIsDue("http://localhost:8080/overlay/auto", wanted, wanted, 8080, Own));

        // What HeatCaller wants has itself moved (the link came back over the cable): it follows.
        Assert.True(ObsHost.FollowIsDue("http://192.168.1.142:8080/overlay/auto", "http://169.254.20.7:8080/", wanted, 8080, Own));

        // The first look of a run has nothing to compare with: it follows.
        Assert.True(ObsHost.FollowIsDue("http://169.254.20.7:8080/overlay/auto", wanted, null, 8080, Own));
    }
}
