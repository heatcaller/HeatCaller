using System.Net;
using System.Net.NetworkInformation;

namespace HeatCaller;

/// <summary>
/// WHERE OBS IS: on this laptop, or on another PC (the Race video card's
/// "OBS on:" box). It decides the stream overlay's address: localhost when
/// OBS is here, the laptop's network address when OBS has to reach it over
/// the network.
///
/// WHY (28 Nov 2026, Asher, stream setup plan S2.8 / network review N0): only
/// the exact text "localhost" or "127.0.0.1" counted as this PC. Asher's box
/// said 127.0.0.2, which is this PC too, so OBS on the same laptop was given
/// the Wi-Fi address (http://192.168.1.142:8080/overlay/...). That worked until
/// the Wi-Fi changed, dropped, or Windows treated it as a Public network, and
/// then the overlay went blank with nothing saying why. Now any loopback
/// address (127.x.x.x, ::1), the laptop's own name, and any of the laptop's
/// own addresses count as this PC.
/// </summary>
internal static class ObsHost
{
    /// <summary>
    /// True when <paramref name="host"/> names this PC. A blank host is this PC
    /// (no OBS address typed, as before). <paramref name="machineName"/> and
    /// <paramref name="ownAddresses"/> are passed in so the rule can be tested
    /// without the real network.
    /// </summary>
    public static bool IsThisPc(string? host, string machineName, IEnumerable<IPAddress> ownAddresses)
    {
        var h = (host ?? string.Empty).Trim().TrimEnd('.');
        if (h.Length == 0)
        {
            return true;
        }

        if (h.StartsWith('[') && h.EndsWith(']'))
        {
            h = h[1..^1];
        }

        if (string.Equals(h, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IPAddress.TryParse(h, out var address))
        {
            if (IPAddress.IsLoopback(address))
            {
                return true;
            }

            var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            return ownAddresses.Any(a => (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Equals(plain));
        }

        return machineName.Length > 0
            && (string.Equals(h, machineName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(h, machineName + ".local", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>IsThisPc against this laptop's real name and addresses.</summary>
    public static bool IsThisPc(string? host) => IsThisPc(host, Environment.MachineName, OwnAddresses());

    /// <summary>
    /// The address the OBS link connects to for the "OBS on:" box: what was
    /// typed, or "localhost" when nothing was. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 C1): a blank box was this laptop
    /// everywhere (IsThisPc, the page's "localhost", Go live, Set up OBS,
    /// Start OBS) except the OBS link, which treated it as "nowhere" and never
    /// tried. A club with OBS on the race laptop, which the guide says types
    /// nothing, pressed Go live or Start OBS, OBS opened, and HeatCaller
    /// waited 45 seconds and then gave WebSocket advice that was wrong. The
    /// setting is left blank; only the link reads it as localhost.
    /// </remarks>
    public static string ForLink(string? host) =>
        (host ?? string.Empty).Trim() is { Length: > 0 } typed ? typed : "localhost";

    /// <summary>
    /// The laptop's address to hand an OBS on ANOTHER PC (for the overlay,
    /// the card and the sound), or null when there is none worth handing
    /// over: first the laptop's own end of the connection that is talking to
    /// OBS (ObsLink.LocalAddress), then the best guess (GetLocalIPv4).
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #23): the guess alone was handed over.
    /// With two networks up it could name the one the OBS PC isn't on, and
    /// with no private address at all (a direct cable) it was "localhost",
    /// which on the other PC is the other PC, so OBS showed nothing and
    /// nothing said why. The connection's own address is the one the OBS PC
    /// is already reaching the laptop at. "localhost" and every other
    /// loopback address are never handed to another PC: null says so, and
    /// the caller says it in words instead.
    /// </summary>
    /// <param name="linkLocal">ObsLink.LocalAddress: null while the link is down.</param>
    /// <param name="guess">The present guess (WebServerService.GetLocalIPv4), or null.</param>
    public static string? HostForAnotherPc(IPAddress? linkLocal, string? guess)
    {
        if (linkLocal is not null)
        {
            var plain = linkLocal.IsIPv4MappedToIPv6 ? linkLocal.MapToIPv4() : linkLocal;

            // An IPv6 link-local address only means something with the other
            // PC's own adapter number after it, which the laptop can't know.
            if (!IPAddress.IsLoopback(plain) && !plain.Equals(IPAddress.Any) && !plain.Equals(IPAddress.IPv6Any) && !plain.IsIPv6LinkLocal)
            {
                return plain.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{plain}]" : plain.ToString();
            }
        }

        var g = (guess ?? string.Empty).Trim();

        if (g.Length == 0 || string.Equals(g, "localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(g, out var guessed) && IPAddress.IsLoopback(guessed)))
        {
            return null;
        }

        return g;
    }

    /// <summary>
    /// True when the address an OBS on another PC holds for one of
    /// HeatCaller's pages already reaches this laptop: its host is one of the
    /// laptop's own network addresses (not a loopback one, which on the other
    /// PC is the other PC) and its port is the web server's.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #23): the once-a-minute follow wrote the
    /// guessed address back over anything different, so a director who had
    /// corrected the address in OBS by hand (to the laptop's address on the
    /// cable, say) had it undone within a minute, every minute. An address
    /// that is the laptop's own and on the right port is not out of date and
    /// is left alone; one that is no longer the laptop's (another venue, a
    /// new lease) still follows, which is what the follow is for (S3.3).
    /// </summary>
    public static bool ReachesThisLaptop(string? obsHasUrl, int port, IEnumerable<IPAddress> ownAddresses) =>
        ReachesThisLaptop(obsHasUrl, port, string.Empty, ownAddresses);

    /// <summary>
    /// ReachesThisLaptop, with the laptop's own name counted as well.
    /// WHY (30 Nov 2026, bug hunt 26 #23, lookback): only a number counted,
    /// so a source a director had corrected to the laptop's name
    /// (http://race-laptop:8080/overlay/...), which goes on working when the
    /// laptop's address changes, was written over every minute. The laptop's
    /// name and name.local reach it, as IsThisPc already says. "localhost"
    /// still does not: on the other PC that is the other PC.
    /// </summary>
    /// <param name="machineName">This laptop's name; empty counts no name.</param>
    public static bool ReachesThisLaptop(string? obsHasUrl, int port, string machineName, IEnumerable<IPAddress> ownAddresses)
    {
        if (!Uri.TryCreate((obsHasUrl ?? string.Empty).Trim(), UriKind.Absolute, out var has) || has.Port != port)
        {
            return false;
        }

        var host = has.Host.Trim('[', ']').TrimEnd('.');

        if (!IPAddress.TryParse(host, out var address))
        {
            return machineName.Length > 0
                && !string.Equals(machineName, "localhost", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(host, machineName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(host, machineName + ".local", StringComparison.OrdinalIgnoreCase));
        }

        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return ownAddresses.Any(a => (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Equals(plain));
    }

    /// <summary>ReachesThisLaptop against this laptop's real name and addresses.</summary>
    public static bool ReachesThisLaptop(string? obsHasUrl, int port) => ReachesThisLaptop(obsHasUrl, port, Environment.MachineName, OwnAddresses());

    /// <summary>
    /// Whether the once-a-minute look may give one of OBS's HeatCaller
    /// sources the laptop's address of the moment (bug hunt 26 #23). Yes
    /// when the address OBS holds no longer reaches this laptop (another
    /// venue, a new lease, "localhost" on another PC), and yes when the
    /// address HeatCaller wants has itself changed since its last look
    /// (<paramref name="lastWantedBase"/>; null on the first look of a run).
    /// No when OBS holds one of the laptop's own addresses on the right port
    /// and what HeatCaller wants is what it wanted a minute ago: then a
    /// person put it there, and it is left alone.
    /// </summary>
    /// <param name="obsHasUrl">The address in OBS's source now.</param>
    /// <param name="wantedBase">The laptop's address HeatCaller would give now ("http://10.0.0.7:8080/").</param>
    /// <param name="lastWantedBase">What it would have given at the last look, or null when there was none this run.</param>
    /// <param name="port">The web server's port.</param>
    public static bool FollowIsDue(string? obsHasUrl, string wantedBase, string? lastWantedBase, int port, IEnumerable<IPAddress> ownAddresses) =>
        FollowIsDue(obsHasUrl, wantedBase, lastWantedBase, port, string.Empty, ownAddresses);

    /// <summary>FollowIsDue, with the laptop's own name counted as reaching it (bug hunt 26 #23, lookback).</summary>
    public static bool FollowIsDue(string? obsHasUrl, string wantedBase, string? lastWantedBase, int port, string machineName, IEnumerable<IPAddress> ownAddresses) =>
        !ReachesThisLaptop(obsHasUrl, port, machineName, ownAddresses)
        || !string.Equals((lastWantedBase ?? string.Empty).Trim().TrimEnd('/'), wantedBase.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>FollowIsDue against this laptop's real name and addresses.</summary>
    public static bool FollowIsDue(string? obsHasUrl, string wantedBase, string? lastWantedBase, int port) =>
        FollowIsDue(obsHasUrl, wantedBase, lastWantedBase, port, Environment.MachineName, OwnAddresses());

    /// <summary>Every address on this laptop's network adapters (an empty list if they can't be read).</summary>
    private static IEnumerable<IPAddress> OwnAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(u => u.Address)
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
