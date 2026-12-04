using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;

namespace HeatCaller;

/// <summary>
/// CAN THE OBS PC REACH THIS LAPTOP? (1 Dec 2026, Asher: "if the firewall
/// rule hasn't been completed, heatcaller should recognize that and fix it
/// automatically"; plans/stream-network-setup-plan.md.)
///
/// OBS on a second PC loads HeatCaller's graphics, card and stream sound
/// from this laptop's server. Two Windows changes decide whether it can: the
/// permission to listen on every address (without it the server runs for
/// this laptop only) and a firewall rule letting other devices in on the
/// port. Neither showed anywhere: the OBS link is the laptop calling OBS, so
/// it connected and every light stayed green while OBS showed the camera
/// with no graphics or sound.
///
/// <see cref="For"/> is pure: everything comes in through a
/// <see cref="Snapshot"/>, so each case is tested without the real firewall
/// (the CI runner's differs from any club's). <see cref="NetworkReachReader"/>
/// reads Windows.
/// </summary>
public static class NetworkReach
{
    /// <summary>What is in the way, worst first. Fine: nothing; NotKnown: couldn't tell, say nothing.</summary>
    public enum Verdict { Fine, NotKnown, ThisLaptopOnly, Blocked, NoRule, PublicNetwork, NotSeen, BlockAll }

    // INetFwPolicy2's profile bits.
    internal const int Domain = 1;
    internal const int Private = 2;
    internal const int Public = 4;
    internal const int AllProfiles = 0x7FFFFFFF;

    /// <summary>How long the OBS PC can go without asking for anything, while it should be, before that counts as not seen.</summary>
    internal static readonly TimeSpan SeenWithin = TimeSpan.FromSeconds(30);

    /// <summary>One firewall rule as Windows lists it (INetFwRule).</summary>
    internal sealed record Rule(
        string Name,
        bool Enabled,
        bool Inbound,
        bool Allow,
        int Protocol,
        string LocalPorts,
        int Profiles,
        string ApplicationName = "",
        string ServiceName = "",
        string RemoteAddresses = "*",
        string AppPackage = "");

    /// <summary>Everything the verdict is worked out from.</summary>
    internal sealed record Snapshot
    {
        public int Port { get; init; } = 8080;
        public bool ServerRunning { get; init; }

        /// <summary>The server runs on localhost only, for want of Windows' permission.</summary>
        public bool ThisLaptopOnly { get; init; }

        /// <summary>The firewall is on for <see cref="FacingProfile"/>; null when not known.</summary>
        public bool? FirewallOn { get; init; }

        /// <summary>The firewall is set to block all incoming connections for that network, rules or not; null when not known.</summary>
        public bool? BlockAllInbound { get; init; }

        /// <summary>The firewall lets in what no rule decides, for that network (its default turned to Allow); null when not known.</summary>
        public bool? DefaultAllowsInbound { get; init; }

        /// <summary>Windows' firewall rules; null when they couldn't be read.</summary>
        public IReadOnlyList<Rule>? Rules { get; init; }

        /// <summary>The profile (Domain, Private, Public) of the network facing the OBS PC; null when not known.</summary>
        public int? FacingProfile { get; init; }

        /// <summary>
        /// FacingProfile is the network the OBS link itself uses. False when it
        /// is a guess from the connected networks (the link is down): then a
        /// Public network is only "may be".
        /// </summary>
        public bool FacingSure { get; init; }

        /// <summary>OBS should be asking for HeatCaller's pages (connected, on HeatCaller's scenes, the server running) since this time; null while it shouldn't.</summary>
        public DateTime? ShouldAskSinceUtc { get; init; }

        /// <summary>When the OBS PC last asked this laptop's server for anything, or null.</summary>
        public DateTime? ObsPcAskedUtc { get; init; }

        public DateTime NowUtc { get; init; }
    }

    /// <summary>
    /// Whether <paramref name="localPorts"/> ("8080", "80,8080", "8000-8100",
    /// "*", "Any") takes in <paramref name="port"/>. Pure.
    /// </summary>
    internal static bool PortIn(string? localPorts, int port)
    {
        var all = (localPorts ?? string.Empty).Trim();

        if (all.Length == 0 || all == "*" || all.Equals("Any", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var raw in all.Split(','))
        {
            var part = raw.Trim();
            var dash = part.IndexOf('-');

            if (dash > 0
                && int.TryParse(part[..dash], out var from)
                && int.TryParse(part[(dash + 1)..], out var to)
                && port >= from && port <= to)
            {
                return true;
            }

            if (int.TryParse(part, out var one) && one == port)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a rule decides inbound TCP on the port for the profile.
    /// Matched by what it does, not its name: a club's IT person may have
    /// added their own. A rule for one program doesn't count either way,
    /// because the Windows HTTP service takes this port, not HeatCaller.exe -
    /// not confirmed on a real block rule yet (plan section 3), so neither
    /// side is claimed from one.
    /// </summary>
    internal static bool Covers(Rule r, int port, int profile) =>
        r.Enabled
        && r.Inbound
        && r.Protocol is 6 or 256
        && string.IsNullOrWhiteSpace(r.ApplicationName)

        // WHY (1 Dec 2026, found on Asher's PC): a Store app's rule (Edge,
        // Teams, Xbox...) names no program or port, only its package, and
        // 49 of them read as letting port 8080 in - so a missing rule would
        // never have shown. They're one app's, like a program rule.
        && string.IsNullOrWhiteSpace(r.AppPackage)
        && (string.IsNullOrWhiteSpace(r.ServiceName) || r.ServiceName.Trim() == "*")
        && PortIn(r.LocalPorts, port)
        && (r.Profiles == AllProfiles || (r.Profiles & profile) != 0)

        // WHY (1 Dec 2026, the build's review): a rule for some remote
        // addresses only (a VPN's, a security suite's) was taken for every
        // caller: a block for one range stopped Go live for an OBS PC outside
        // it. A block counts only for every address; an allow for every
        // address or the local subnet (where the OBS PC is).
        && (AnyRemote(r.RemoteAddresses) || (r.Allow && r.RemoteAddresses.Contains("LocalSubnet", StringComparison.OrdinalIgnoreCase)));

    /// <summary>"*", "Any" or empty: every remote address.</summary>
    private static bool AnyRemote(string? remote) =>
        string.IsNullOrWhiteSpace(remote) || remote.Trim() == "*" || remote.Trim().Equals("Any", StringComparison.OrdinalIgnoreCase);

    /// <summary>What is in the way of the OBS PC reaching this laptop. Pure.</summary>
    internal static Verdict For(Snapshot s)
    {
        if (!s.ServerRunning)
        {
            // The server being off has its own light and its own fix.
            return Verdict.NotKnown;
        }

        if (s.ThisLaptopOnly)
        {
            return Verdict.ThisLaptopOnly;
        }

        if (RuleVerdict(s) is { } rule)
        {
            return rule;
        }

        if (s.ShouldAskSinceUtc is { } since && s.NowUtc - since >= SeenWithin
            && (s.ObsPcAskedUtc is not { } asked || s.NowUtc - asked >= SeenWithin))
        {
            return Verdict.NotSeen;
        }

        return Verdict.Fine;
    }

    /// <summary>The firewall's part of the verdict, or null when the firewall is no reason.</summary>
    private static Verdict? RuleVerdict(Snapshot s)
    {
        // A firewall that's off for that network lets everything in.
        if (s.FirewallOn == false || s.Rules is not { } rules)
        {
            return null;
        }

        // WHY (1 Dec 2026, the build's review): "block all incoming
        // connections" overrules every rule, so the rules looked fine and
        // the words blamed something between the PCs. HeatCaller doesn't
        // turn it off: someone chose it.
        if (s.BlockAllInbound == true)
        {
            return Verdict.BlockAll;
        }

        // Not knowing which network faces the OBS PC, the rule HeatCaller
        // makes (Private) is the one looked for.
        var profile = s.FacingProfile ?? Private;

        if (rules.Any(r => !r.Allow && Covers(r, s.Port, profile)))
        {
            return Verdict.Blocked;
        }

        // A firewall whose default lets in what no rule decides needs no rule.
        if (s.DefaultAllowsInbound == true || rules.Any(r => r.Allow && Covers(r, s.Port, profile)))
        {
            return null;
        }

        // Let in on a Private network, and this one is Public: that's the network's setting, not a missing rule.
        if (profile == Public && rules.Any(r => r.Allow && Covers(r, s.Port, Private)))
        {
            return Verdict.PublicNetwork;
        }

        return Verdict.NoRule;
    }

    /// <summary>What HeatCaller can make itself (one administrator prompt) to clear the verdict; None when nothing it can make would.</summary>
    internal static NetworkSetup.Parts Missing(Snapshot s)
    {
        var parts = NetworkSetup.Parts.None;

        if (s.ServerRunning && s.ThisLaptopOnly)
        {
            parts |= NetworkSetup.Parts.Reservation;
        }

        if (RuleVerdict(s) == Verdict.NoRule)
        {
            parts |= NetworkSetup.Parts.FirewallRule;
        }

        return parts;
    }

    /// <summary>
    /// What Go live says when the prompt was allowed and Windows still keeps
    /// the OBS PC out. WHY (1 Dec 2026, the build's review): a fix that
    /// didn't clear the verdict said "Press Let the OBS PC in" again, so
    /// every press was another prompt and another stop.
    /// </summary>
    internal static string StillKeptOutWords(int port) =>
        $"Windows took the change, but it still lets nothing in on port {port}. A firewall managed by the club's IT policy is the usual reason: they can let port {port} in for this laptop.";

    /// <summary>The words for a verdict, for the lights and Go live. Empty for Fine and NotKnown.</summary>
    internal static string Words(Verdict v, int port, bool facingSure = true) => v switch
    {
        Verdict.ThisLaptopOnly =>
            "Windows hasn't given HeatCaller permission to accept connections from other devices, so the OBS PC gets no graphics or sound. Press Let the OBS PC in and allow it.",
        Verdict.NoRule =>
            $"Windows' firewall has no rule letting the OBS PC in on port {port}, so OBS shows the camera with no graphics or sound. Press Let the OBS PC in and allow it.",
        Verdict.Blocked =>
            $"A Windows firewall rule blocks port {port}, so the OBS PC gets no graphics or sound. It isn't HeatCaller's: whoever looks after this laptop can remove it.",
        Verdict.PublicNetwork => facingSure
            ? "Windows treats the network to the OBS PC as Public, which keeps it out. Press Open network settings and choose Private."
            : "Windows may be treating the network to the OBS PC as Public, which would keep it out. Press Open network settings and choose Private.",
        Verdict.BlockAll =>
            "Windows' firewall on this laptop is set to block all incoming connections, which keeps the OBS PC out. In Windows Security > Firewall & network protection, open this network and untick Blocks all incoming connections.",
        Verdict.NotSeen =>
            $"The OBS PC hasn't loaded the graphics from this laptop for 30 seconds. Something between the two PCs is blocking port {port}: another firewall, or a Wi-Fi that keeps devices apart.",
        _ => string.Empty,
    };

    /// <summary>
    /// The one command that lets HeatCaller reach OBS through the OBS PC's
    /// own firewall: inbound TCP on OBS's WebSocket port, private and domain
    /// networks only, like this laptop's own rule. Run there, as
    /// administrator; the laptop can't make it. Deleting first makes it safe
    /// to run twice.
    /// </summary>
    internal static string ObsPcFirewallCommand(int obsPort) =>
        $"netsh advfirewall firewall delete rule name=\"OBS WebSocket {obsPort}\" & "
        + $"netsh advfirewall firewall add rule name=\"OBS WebSocket {obsPort}\" dir=in action=allow protocol=TCP localport={obsPort} profile=private,domain";

    /// <summary>What HeatCaller says once the command is on the clipboard.</summary>
    internal const string ObsPcCommandCopiedWords =
        "The command is copied. On the OBS PC: press Start, type cmd, choose Run as administrator, paste it (right-click), press Enter, and allow Windows' prompt. HeatCaller connects by itself once it's through.";

    /// <summary>The fix button beside a verdict.</summary>
    internal static StreamChain.Fix FixFor(Verdict v) => v switch
    {
        Verdict.ThisLaptopOnly or Verdict.NoRule => StreamChain.Fix.LetObsPcIn,
        Verdict.PublicNetwork => StreamChain.Fix.OpenNetworkSettings,
        Verdict.NotSeen => StreamChain.Fix.OpenObsHelp,
        _ => StreamChain.Fix.None,
    };

    /// <summary>The profile bit for an NLM_NETWORK_CATEGORY (0 public, 1 private, 2 domain), or null.</summary>
    internal static int? ProfileOfCategory(int category) => category switch
    {
        0 => Public,
        1 => Private,
        2 => Domain,
        _ => null,
    };

    /// <summary>
    /// The profile to take when the network facing the OBS PC isn't known:
    /// Public if any active profile is (the worst case, said as "may be"),
    /// else Private, else Domain. Null for none. Pure.
    /// </summary>
    internal static int? GuessedProfile(int activeProfiles) =>
        (activeProfiles & Public) != 0 ? Public
        : (activeProfiles & Private) != 0 ? Private
        : (activeProfiles & Domain) != 0 ? Domain
        : null;

    /// <summary>Windows' settings page for the kind of network an adapter is on (null: not known, the network status page).</summary>
    internal static string SettingsPageFor(bool? wireless) => wireless switch
    {
        true => "ms-settings:network-wifi",
        false => "ms-settings:network-ethernet",
        _ => "ms-settings:network-status",
    };
}

/// <summary>
/// Reads what <see cref="NetworkReach"/> needs from Windows: the firewall's
/// rules, whether it is on, and which network a local address is on. Reading
/// needs no administrator (checked 1 Dec 2026). Every failure is "not known"
/// (null), never a guess. Slow (a few hundred rules over COM), so it runs off
/// the window's thread and keeps its last answer for half a minute.
/// </summary>
internal static class NetworkReachReader
{
    private static readonly object Gate = new();
    private static (DateTime AtUtc, IPAddress? Local, Facts Facts, long Seq)? _last;
    private static Task? _reading;

    // WHY (1 Dec 2026, the build's review): a background read started just
    // before a fix could finish after the fresh read that followed it and
    // put the pre-fix answer back, so the lights said "no rule" for half a
    // minute after a fix that worked. Each read is numbered as it starts,
    // and an older one never replaces a newer one.
    private static long _nextSeq;

    private static void Keep(IPAddress? local, Facts facts, long seq)
    {
        lock (Gate)
        {
            if (_last is not { } last || seq > last.Seq)
            {
                _last = (DateTime.UtcNow, local, facts, seq);
            }
        }
    }

    /// <summary>What was read: the rules, the firewall's state for the facing profile, and that profile.</summary>
    internal sealed record Facts(IReadOnlyList<NetworkReach.Rule>? Rules, bool? FirewallOn, int? FacingProfile, bool FacingSure, bool? Wireless, bool? BlockAllInbound = null, bool? DefaultAllowsInbound = null);

    /// <summary>The last read, or null before the first; starts a fresh read in the background when it's older than 30 s (or <paramref name="force"/>).</summary>
    internal static Facts? Latest(IPAddress? local, bool force = false)
    {
        lock (Gate)
        {
            var stale = _last is not { } last || force || !Equals(last.Local, local) || DateTime.UtcNow - last.AtUtc > TimeSpan.FromSeconds(30);

            if (stale && _reading is null or { IsCompleted: true })
            {
                var seq = Interlocked.Increment(ref _nextSeq);
                _reading = Task.Run(() => Keep(local, Read(local), seq));
            }

            return _last?.Facts;
        }
    }

    /// <summary>Reads now, on this thread, and keeps it (after a fix, so the next look is fresh).</summary>
    internal static Facts ReadNow(IPAddress? local)
    {
        var seq = Interlocked.Increment(ref _nextSeq);
        var facts = Read(local);
        Keep(local, facts, seq);
        return facts;
    }

    private static Facts Read(IPAddress? local)
    {
        var (profile, sure, wireless) = FacingProfile(local);
        object? policy = null;

        try
        {
            policy = Type.GetTypeFromProgID("HNetCfg.FwPolicy2") is { } type ? Activator.CreateInstance(type) : null;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or NotSupportedException)
        {
            policy = null;
        }

        if (policy is null)
        {
            return new Facts(null, null, profile, sure, wireless);
        }

        if (profile is null && Get(policy, "CurrentProfileTypes") is int active)
        {
            profile = NetworkReach.GuessedProfile(active);
            sure = false;
        }

        bool? on = profile is { } p && Get(policy, "FirewallEnabled", p) is bool enabled ? enabled : null;
        bool? blockAll = profile is { } b && Get(policy, "BlockAllInboundTraffic", b) is bool all ? all : null;

        // NET_FW_ACTION: 0 block, 1 allow.
        bool? defaultAllows = profile is { } d && Get(policy, "DefaultInboundAction", d) is int action ? action == 1 : null;
        return new Facts(Rules(policy), on, profile, sure, wireless, blockAll, defaultAllows);
    }

    private static object? Get(object target, string property, params object[] args)
    {
        try
        {
            return target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, args);
        }
        catch (Exception ex) when (ex is TargetInvocationException or System.Runtime.InteropServices.COMException or MissingMethodException or ArgumentException)
        {
            return null;
        }
    }

    private static IReadOnlyList<NetworkReach.Rule>? Rules(object policy)
    {
        try
        {
            var list = new List<NetworkReach.Rule>();

            foreach (dynamic r in (dynamic)policy.GetType().InvokeMember("Rules", BindingFlags.GetProperty, null, policy, null)!)
            {
                list.Add(new NetworkReach.Rule(
                    (string?)r.Name ?? string.Empty,
                    (bool)r.Enabled,
                    (int)r.Direction == 1,
                    (int)r.Action == 1,
                    (int)r.Protocol,
                    (string?)r.LocalPorts ?? string.Empty,
                    (int)r.Profiles,
                    (string?)r.ApplicationName ?? string.Empty,
                    (string?)r.serviceName ?? string.Empty,
                    (string?)r.RemoteAddresses ?? "*",
                    PackageOf(r)));
            }

            return list;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException
                                       or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or TargetInvocationException
                                       or UnauthorizedAccessException or NullReferenceException)
        {
            return null;
        }
    }

    /// <summary>
    /// A rule's Store app package or its owner (INetFwRule3.LocalAppPackageId,
    /// LocalUserOwner), or empty for neither or a rule too old to have them.
    /// Windows writes some Store apps' rules with only the owner filled in.
    /// </summary>
    private static string PackageOf(dynamic rule)
    {
        try
        {
            var package = (string?)rule.LocalAppPackageId ?? string.Empty;
            return package.Length > 0 ? package : (string?)rule.LocalUserOwner ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The profile of the network the adapter holding <paramref name="local"/> is on, through Windows' Network List Manager.</summary>
    private static (int? Profile, bool Sure, bool? Wireless) FacingProfile(IPAddress? local)
    {
        if (local is null)
        {
            return (null, false, null);
        }

        try
        {
            var plain = local.IsIPv4MappedToIPv6 ? local.MapToIPv4() : local;
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(plain)));

            if (nic is null || !Guid.TryParse(nic.Id, out var adapter))
            {
                return (null, false, null);
            }

            var wireless = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));

            if (type is null || Activator.CreateInstance(type) is not { } manager)
            {
                return (null, false, wireless);
            }

            dynamic nlm = manager;

            foreach (dynamic connection in nlm.GetNetworkConnections())
            {
                // WHY (1 Dec 2026, found on Asher's PC): GetAdapterId hands back
                // a GUID, which late binding can't carry (E_INVALIDARG), so the
                // connection is asked through its own interface for that one.
                if (connection is INetworkConnectionIds ids && ids.GetAdapterId(out var id) == 0 && id == adapter)
                {
                    return (NetworkReach.ProfileOfCategory((int)connection.GetNetwork().GetCategory()), true, wireless);
                }
            }

            return (null, false, wireless);
        }
        catch (Exception)
        {
            // Windows' network list is advice, never a reason to stop: any
            // failure is "not known" (bug caught 1 Dec 2026 - an exception
            // this list didn't name reached the window).
            return (null, false, null);
        }
    }

    /// <summary>
    /// INetworkConnection, as far as GetAdapterId: a dual interface, so its
    /// own methods follow IDispatch's in this order (netlistmgr.h).
    /// </summary>
    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsDual)]
    internal interface INetworkConnectionIds
    {
        [System.Runtime.InteropServices.PreserveSig]
        int GetNetwork(out IntPtr network);

        [System.Runtime.InteropServices.PreserveSig]
        int IsConnectedToInternet(out short connected);

        [System.Runtime.InteropServices.PreserveSig]
        int IsConnected(out short connected);

        [System.Runtime.InteropServices.PreserveSig]
        int GetConnectivity(out int connectivity);

        [System.Runtime.InteropServices.PreserveSig]
        int GetConnectionId(out Guid id);

        [System.Runtime.InteropServices.PreserveSig]
        int GetAdapterId(out Guid id);
    }
}
