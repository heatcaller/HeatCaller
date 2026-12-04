using System.Net.NetworkInformation;

namespace HeatCaller;

/// <summary>
/// Whether the laptop's internet goes through a VPN (3 Dec 2026,
/// plans/stream-reliability-plan.md phase 4, finding F7).
/// </summary>
/// <remarks>
/// WHY: on 3 Dec 2026 OBS's log showed the stream and the upload check both
/// going through ExpressVPN, and nothing in HeatCaller said so. A VPN adds a
/// hop and often caps the upload, so YouTube stutters or gets no picture.
/// HeatCaller says so once; it never turns a VPN off.
/// </remarks>
internal static class VpnCheck
{
    /// <summary>One network adapter, as much of it as the rule needs.</summary>
    internal sealed record Adapter(string Name, string Description, NetworkInterfaceType Type, bool Up, bool HasGateway);

    // Words in a VPN adapter's name or description (the drivers most VPNs install).
    private static readonly string[] Signs =
    [
        "vpn", "wireguard", "wintun", "tap-windows", "openvpn", "nordlynx", "expressvpn", "lightway", "surfshark",
        "protonvpn", "cyberghost", "mullvad", "tailscale", "zerotier", "fortinet", "cisco anyconnect", "globalprotect",
    ];

    /// <summary>
    /// The VPN the internet goes through, by a name worth saying, or null.
    /// An adapter with a VPN's name counts when it is up. A tunnel or PPP link
    /// with no such name counts only when it also has a default gateway. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, phase 4 lookback, checked on Asher's laptop): the first
    /// rule wanted a gateway on every VPN. ExpressVPN, connected, has none: it
    /// takes the traffic with two half routes (0.0.0.0/1 and 128.0.0.0/1) over
    /// its "ExpressVPN TUN Driver", which reads Up. So it was missed. Windows'
    /// own tunnels (Teredo) have no VPN name and no gateway, and stay out.
    /// </remarks>
    internal static string? Find(IEnumerable<Adapter> adapters)
    {
        foreach (var a in adapters)
        {
            if (!a.Up)
            {
                continue;
            }

            var text = (a.Name + " " + a.Description).ToLowerInvariant();
            var named = Signs.Any(text.Contains);

            if (named || (a.HasGateway && a.Type is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp))
            {
                return Plain(a);
            }
        }

        return null;
    }

    /// <summary>The words said once when the stream goes out through a VPN.</summary>
    internal static string Words(string vpn) =>
        $"The stream goes out through {vpn}. If YouTube stutters or gets no picture, turn the VPN off for race night.";

    /// <summary>This laptop's adapters now, or null when Windows won't say.</summary>
    internal static string? Now()
    {
        try
        {
            return Find(NetworkInterface.GetAllNetworkInterfaces().Select(n =>
            {
                var gateway = false;

                try
                {
                    gateway = n.GetIPProperties().GatewayAddresses.Any(g => g.Address is { } ip && !ip.Equals(System.Net.IPAddress.Any) && !ip.Equals(System.Net.IPAddress.IPv6Any));
                }
                catch (NetworkInformationException)
                {
                    // An adapter Windows won't describe: no gateway known.
                }

                return new Adapter(n.Name, n.Description, n.NetworkInterfaceType, n.OperationalStatus == OperationalStatus.Up, gateway);
            }));
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    // The VPN's own name where its description says it ("ExpressVPN Lightway"), else the adapter's.
    private static string Plain(Adapter a)
    {
        var said = a.Description.Trim();

        foreach (var known in new[] { "ExpressVPN", "NordVPN", "Surfshark", "ProtonVPN", "CyberGhost", "Mullvad", "WireGuard", "OpenVPN", "Tailscale", "ZeroTier", "GlobalProtect", "FortiClient" })
        {
            if (said.Contains(known, StringComparison.OrdinalIgnoreCase) || a.Name.Contains(known, StringComparison.OrdinalIgnoreCase))
            {
                return known;
            }
        }

        return said.Length > 0 ? said : a.Name.Length > 0 ? a.Name : "a VPN";
    }
}
