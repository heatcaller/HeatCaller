using System.Net.NetworkInformation;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Phase 4 of plans/stream-reliability-plan.md (3 Dec 2026): the stream going
/// out through a VPN is said, once. (Its keyframe half is held: see the plan's
/// Phase 4 lookback.)
/// </summary>
public sealed class StreamReliabilityPhase4Tests
{
    private static VpnCheck.Adapter Wifi => new("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", NetworkInterfaceType.Wireless80211, Up: true, HasGateway: true);

    [Fact]
    public void A_VPN_carrying_the_internet_is_found_by_its_name()
    {
        Assert.Equal("ExpressVPN", VpnCheck.Find([Wifi, new("Local Area Connection", "ExpressVPN Lightway Adapter", NetworkInterfaceType.Ethernet, true, true)]));
        Assert.Equal("WireGuard", VpnCheck.Find([Wifi, new("wg0", "WireGuard Tunnel", NetworkInterfaceType.Unknown, true, true)]));
        Assert.Equal("Some Tunnel Thing", VpnCheck.Find([Wifi, new("tun1", "Some Tunnel Thing", NetworkInterfaceType.Tunnel, true, true)]));
    }

    [Fact]
    public void ExpressVPN_connected_with_no_gateway_is_found()
    {
        // As read on Asher's laptop on 3 Dec 2026 with ExpressVPN connected:
        // the TUN adapter is Up (interface type 53) with no gateway; its two
        // half routes carry the traffic.
        Assert.Equal("ExpressVPN", VpnCheck.Find([new("Local Area Connection 3", "ExpressVPN TUN Driver", (NetworkInterfaceType)53, true, false), Wifi]));
    }

    [Fact]
    public void A_VPN_that_is_off_or_carries_nothing_is_not_said()
    {
        Assert.Null(VpnCheck.Find([Wifi]));
        Assert.Null(VpnCheck.Find([Wifi, new("Local Area Connection", "ExpressVPN Lightway Adapter", NetworkInterfaceType.Ethernet, Up: false, HasGateway: true)]));
        Assert.Null(VpnCheck.Find([Wifi, new("Local Area Connection", "TAP-Windows Adapter V9", NetworkInterfaceType.Ethernet, Up: false, HasGateway: false)]));
        Assert.Null(VpnCheck.Find([Wifi, new("tun1", "Some Tunnel Thing", NetworkInterfaceType.Tunnel, Up: true, HasGateway: false)]));

        // Windows' own tunnels with no gateway (Teredo, loopback) are not VPNs.
        Assert.Null(VpnCheck.Find([Wifi, new("Teredo", "Teredo Tunneling Pseudo-Interface", NetworkInterfaceType.Tunnel, true, false)]));
    }

    [Fact]
    public void The_words_name_the_VPN_and_say_what_to_do()
    {
        var words = VpnCheck.Words("ExpressVPN");
        Assert.Contains("ExpressVPN", words, StringComparison.Ordinal);
        Assert.Contains("turn the VPN off for race night", words, StringComparison.Ordinal);
    }

    [Fact]
    public void Go_live_and_the_test_say_it_once_a_run()
    {
        var flow = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));
        Assert.Equal(2, flow.Split("SayVpnOnce();").Length - 1); // Go live and Test the stream
        Assert.Contains("if (_vpnSaid || _p.Vpn() is not { } vpn)", flow, StringComparison.Ordinal);

        Assert.Contains("Vpn = VpnCheck.Now,", File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void This_laptops_adapters_can_be_read_without_throwing()
    {
        // Whatever this PC has; only that asking never breaks Go live.
        _ = VpnCheck.Now();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
