namespace HeatCaller;

/// <summary>
/// WHETHER WINDOWS TREATS THIS NETWORK AS PUBLIC (28 Nov 2026, stream setup
/// plan S2.9, network review N6). Windows marks a Wi-Fi it hasn't seen
/// before as Public, and on a Public network its firewall keeps other PCs
/// out - so OBS on a second PC can't reach the laptop's overlay, and the
/// laptop can't reach OBS, with nothing saying why but "OBS isn't
/// answering". The Stream page names it when the other PC doesn't answer.
///
/// Asked through Windows' Network List Manager (the same thing Settings >
/// Network reads), once a minute at most; any failure is "not known" (null),
/// never a guess.
/// </summary>
internal static class NetworkProfile
{
    /// <summary>NLM_NETWORK_CATEGORY: 0 public, 1 private, 2 domain.</summary>
    internal static bool? IsPublicFrom(IEnumerable<int> connectedCategories)
    {
        var categories = connectedCategories.ToList();
        return categories.Count == 0 ? null : categories.Any(c => c == 0);
    }

    private static readonly object Gate = new();
    private static DateTime _askedUtc = DateTime.MinValue;
    private static bool? _answer;

    /// <summary>True when any connected network is Public, false when none is, null when Windows couldn't be asked.</summary>
    public static bool? ConnectedNetworkIsPublic()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _askedUtc < TimeSpan.FromMinutes(1))
            {
                return _answer;
            }

            _askedUtc = DateTime.UtcNow;
            _answer = Ask();
            return _answer;
        }
    }

    private static bool? Ask()
    {
        try
        {
            // CLSID_NetworkListManager. Late-bound, so nothing is linked in.
            var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));

            if (type is null || Activator.CreateInstance(type) is not { } manager)
            {
                return null;
            }

            dynamic nlm = manager;
            var categories = new List<int>();

            // NLM_ENUM_NETWORK_CONNECTED = 1.
            foreach (dynamic network in nlm.GetNetworks(1))
            {
                categories.Add((int)network.GetCategory());
            }

            return IsPublicFrom(categories);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException
                                       or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or NotSupportedException
                                       or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
