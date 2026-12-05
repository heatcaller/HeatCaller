using System.Net;

namespace HeatCaller;

/// <summary>
/// The OBS PC and this laptop's Windows settings (1 Dec 2026, Asher: "if the
/// firewall rule hasn't been completed, heatcaller should recognize that and
/// fix it automatically"; plans/stream-network-setup-plan.md). The rules are
/// NetworkReach's; this file only gathers what they're worked out from and
/// runs the fix.
/// </summary>
public sealed partial class MainForm
{
    // Since when OBS on another PC should be asking this laptop for its pages
    // (connected, on HeatCaller's scenes, the server open to it); null while
    // it shouldn't. Window's thread only.
    private DateTime? _obsShouldAskSinceUtc;

    /// <summary>The port the server uses, or will use.</summary>
    private int WebPortNow => _webServer.IsRunning ? _webServer.Port : _settings.WebServerPort;

    /// <summary>OBS is set to another PC, with race video on.</summary>
    private bool ObsElsewhere => _settings.VideoEnabled && !ObsHost.IsThisPc((_settings.VideoObsHost ?? string.Empty).Trim());

    /// <summary>
    /// What NetworkReach is told now, from Windows as last read (a fresh read
    /// starts in the background when that's old), or null with OBS on this
    /// laptop (nothing to reach). Window's thread; never reads Windows on it.
    /// </summary>
    private NetworkReach.Snapshot? ReachSnapshot()
    {
        if (!ObsElsewhere)
        {
            _obsShouldAskSinceUtc = null;
            return null;
        }

        var local = _obsLink?.LocalAddress;
        var facts = NetworkReachReader.Latest(local);
        var now = DateTime.UtcNow;

        // HeatCaller's scenes hold the browser sources that ask for the
        // graphics, the card and the sound: only then is silence a sign.
        var shouldAsk = _obsLink?.Status.Connected == true && _obsCollectionCurrent && _webServer.ReachableByOthers;
        _obsShouldAskSinceUtc = shouldAsk ? _obsShouldAskSinceUtc ?? now : null;

        return new NetworkReach.Snapshot
        {
            Port = WebPortNow,
            ServerRunning = _webServer.IsRunning,
            ThisLaptopOnly = _webServer.ThisLaptopOnly,
            FirewallOn = facts?.FirewallOn,
            BlockAllInbound = facts?.BlockAllInbound,
            DefaultAllowsInbound = facts?.DefaultAllowsInbound,
            Rules = facts?.Rules,
            FacingProfile = facts?.FacingProfile,
            FacingSure = facts?.FacingSure == true,
            ShouldAskSinceUtc = _obsShouldAskSinceUtc,
            ObsPcAskedUtc = ObsPcAskedUtc(),
            NowUtc = now,
        };
    }

    /// <summary>Windows read now, off the window's thread, then the snapshot (for the flows' steps that act on it).</summary>
    private async Task<NetworkReach.Snapshot?> ReadReachAsync(CancellationToken token)
    {
        if (!ObsElsewhere)
        {
            return null;
        }

        // A server that started for this laptop only may have its permission
        // by now (Set up phone pages, or someone with an admin account): it
        // is opened first, with no prompt, so the prompt is only for what's
        // really missing.
        if (_webServer.ThisLaptopOnly && _webServer.OpenToOtherDevices(out _))
        {
            _localScreens?.ServerStateChanged();
        }

        var local = _obsLink?.LocalAddress;
        await Task.Run(() => NetworkReachReader.ReadNow(local), token);
        return ReachSnapshot();
    }

    /// <summary>
    /// When the OBS PC last asked this laptop's server for anything: by its
    /// address on the OBS link, or the address OBS is set to, and - since an
    /// OBS PC with two network cards may ask from the other one - any device
    /// asking for a page only OBS asks for (L13).
    /// </summary>
    private DateTime? ObsPcAskedUtc()
    {
        var addresses = new List<IPAddress>();

        if (_obsLink?.RemoteAddress is { } remote)
        {
            addresses.Add(remote);
        }

        if (IPAddress.TryParse((_settings.VideoObsHost ?? string.Empty).Trim().Trim('[', ']'), out var typed))
        {
            addresses.Add(typed);
        }

        // WHY (1 Dec 2026, the build's review): any device asking for a
        // stream page counted, so a phone or a standby PC opening one would
        // have passed for the OBS PC. The page rule is only for when the OBS
        // PC's address isn't known at all.
        return addresses.Count > 0 ? _webServer.LastAskedFrom(addresses) : _webServer.LastStreamPageFromElsewhere;
    }

    /// <summary>
    /// Makes what Windows is missing (one administrator prompt), opens a
    /// this-laptop-only server to other devices, and reads Windows again so
    /// the next look is fresh. Never throws.
    /// </summary>
    private async Task<NetworkSetup.Result> LetOthersInAsync(NetworkSetup.Parts parts, CancellationToken token)
    {
        var port = WebPortNow;
        var result = await NetworkSetup.RunAsync(port, parts);

        SessionLog.Write(result.Transcript.Length > 0
            ? $"[web] Letting other devices in, port {port}:\r\n{result.Transcript}"
            : $"[web] Letting other devices in, port {port}: {result.Message}");

        if (!result.Done)
        {
            SessionLog.Write("[web] The two commands, for an admin Command Prompt:\r\n" + NetworkSetup.BothCommands(port));
        }
        else if (_webServer.ThisLaptopOnly && !_webServer.OpenToOtherDevices(out var error))
        {
            result = new NetworkSetup.Result(false,
                $"Windows gave the permission, but the server couldn't open to other devices ({error}). Stop the server on Local Screens and start it again.",
                result.Transcript);
        }

        var local = _obsLink?.LocalAddress;

        try
        {
            await Task.Run(() => NetworkReachReader.ReadNow(local), token);
        }
        catch (OperationCanceledException)
        {
            // The press was let go of; the next look reads Windows again anyway.
        }

        _localScreens?.ServerStateChanged();
        return result;
    }

    /// <summary>What the Graphics row says while OBS on another PC is kept from the graphics, with its fix; empty when it isn't.</summary>
    private string ObsPcKeptOutWords(out StreamChain.Fix fix)
    {
        var reach = ReachSnapshot();
        var verdict = reach is null ? NetworkReach.Verdict.NotKnown : NetworkReach.For(reach);
        fix = NetworkReach.FixFor(verdict);
        return verdict is NetworkReach.Verdict.Fine or NetworkReach.Verdict.NotKnown
            ? string.Empty
            : NetworkReach.Words(verdict, WebPortNow, reach?.FacingSure != false);
    }

    /// <summary>The Camera and OBS light's Let the OBS PC in: what Go live would do for it, and nothing else.</summary>
    private void LetObsPcInFromLight() =>
        StreamRunMain(async ct =>
        {
            if (await Flow.LetObsPcInAsync(ct) is { } keptOut)
            {
                _streamFlow?.SayLive(keptOut);
                AppDialog.Show(this, keptOut, "Stream", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }, what: StreamPageLayout.LongRun.FixAll);

    /// <summary>
    /// The OBS PC's own firewall command onto the clipboard, with where to run
    /// it (1 Dec 2026, Asher: "does the firewall rule have to be setup on the
    /// streaming PC?"). Yes - HeatCaller calls OBS on that PC's port - and
    /// HeatCaller can't change another PC, so it hands the command over.
    /// </summary>
    private void CopyObsPcFirewallCommand()
    {
        var command = NetworkReach.ObsPcFirewallCommand(_settings.VideoObsPort > 0 ? _settings.VideoObsPort : 4455);

        try
        {
            Clipboard.SetText(command);
            AppDialog.Show(this, NetworkReach.ObsPcCommandCopiedWords + "\r\n\r\n" + command, "Copy the command for the OBS PC", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another program holding the clipboard: the command is shown to copy by hand.
            AppDialog.Show(this, "Run this on the OBS PC, in a Command Prompt opened as administrator:\r\n\r\n" + command, "Copy the command for the OBS PC", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        SessionLog.Write("[obs] The command for the OBS PC's firewall: " + command);
    }

    /// <summary>Windows' settings for the network the OBS link uses (Wi-Fi or Ethernet), to set it to Private.</summary>
    private void OpenNetworkSettingsForObsPc()
    {
        var facts = NetworkReachReader.Latest(_obsLink?.LocalAddress);
        AppSupport.Open(NetworkReach.SettingsPageFor(facts?.Wireless));
    }
}
