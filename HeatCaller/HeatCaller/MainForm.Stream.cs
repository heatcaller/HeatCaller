namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S WIRING (28 Nov 2026, stream setup plan S1). The page
/// (StreamPageControl) only draws; this works out what its six lights are
/// from the parts that know - the OBS link, tonight's pieces, the phone
/// pages server, the relay - and answers its buttons.
/// </summary>
public sealed partial class MainForm
{
    private readonly Panel pageStream = new();
    private StreamPageControl? _streamPage;
    private Section? _raceVideoCard;
    private RelaySettingsControl? _clubWebsite;

    private void BuildStreamPage()
    {
        ConfigurePage(pageStream);
        pageStream.Dock = DockStyle.Fill;
        pageStream.BackColor = AppTheme.Background;
        pageStream.Visible = false;

        var page = new StreamPageControl { InputSource = StreamInput };
        page.FixRequested += OnStreamFix;

        if (_raceVideoCard is { } card)
        {
            page.HostCard(card, last: true);
        }

        pageStream.Controls.Add(page);
        _streamPage = page;
    }

    /// <summary>What the OBS link's State says, as StreamChain's kinds.</summary>
    internal static StreamChain.ObsState ObsStateOf(string? state) => state switch
    {
        null or "" or "off" => StreamChain.ObsState.Off,
        "connecting" => StreamChain.ObsState.Connecting,
        "connected" => StreamChain.ObsState.Connected,
        "streaming" => StreamChain.ObsState.Streaming,
        var s when s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.PasswordRefused,
        var s when s.Contains("refused", StringComparison.OrdinalIgnoreCase) && !s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.Refused,
        var s when s.Contains("can't reach", StringComparison.OrdinalIgnoreCase) || s.Contains("no route", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.NoRoute,
        var s when s.Contains("too old", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.TooOld,
        _ => StreamChain.ObsState.NotAnswering,
    };

    /// <summary>Everything the Stream page's lights are worked out from, now.</summary>
    private StreamChain.Input StreamInput()
    {
        var now = DateTime.UtcNow;
        var pieces = _streamTonight?.Pieces ?? Array.Empty<StreamTonight.Piece>();
        var open = pieces.LastOrDefault(p => p.EndedUtc is null);
        var dead = _relayPublisher.DeadVideos;
        var host = (_settings.VideoObsHost ?? string.Empty).Trim();

        return new StreamChain.Input
        {
            NowUtc = now,
            VideoOn = _settings.VideoEnabled,
            Obs = ObsStateOf(_obsLink?.State),
            ObsHost = host.Length > 0 ? host : "localhost",
            ObsPort = _settings.VideoObsPort,
            ObsOnThisPc = ObsHost.IsThisPc(host),
            // HeatCaller's own scene collection isn't built yet (S3): the
            // lights say "connected" without "set up" until it is.
            ObsSetUp = _settings.ObsSwitchScenes,
            WebServerRunning = _webServer.IsRunning,
            OpenPieceSinceUtc = open?.StartedUtc,
            OpenPieceVideoId = open?.VideoId ?? string.Empty,
            PiecesWithoutLink = pieces.Count(p => p.EndedUtc is not null && string.IsNullOrEmpty(p.VideoId) && !p.Hidden),
            LinkCheck = open is { VideoId.Length: > 0 } && dead.Contains(open.VideoId)
                ? StreamChain.VideoCheck.Refused
                : StreamChain.VideoCheck.NotAsked,
            Racing = _race.State is RaceState.Racing,
            PublishingOn = _settings.RelayEnabled,
        };
    }

    /// <summary>The Next Up bar's STREAM block (S7.1): "All good" when nothing is wrong, else the worst link's name and words.</summary>
    internal static (string Words, StreamChain.Light Light) StreamBarWords(StreamChain.Status worst) =>
        worst.Light switch
        {
            StreamChain.Light.Red or StreamChain.Light.Amber => ($"{worst.Name}: {worst.Words}", worst.Light),
            StreamChain.Light.Green => ("All good", StreamChain.Light.Green),
            _ => ("Not streaming", StreamChain.Light.Off),
        };

    /// <summary>When Test the stream last passed (S6), for Ready to race's stream line. Tonight only.</summary>
    private DateTime? _streamTestedUtc;

    /// <summary>Ready to race's stream line (S1.4): null with race video off, empty when no light is red or amber, else the worst light's words.</summary>
    private string? StreamProblemForReady()
    {
        if (!_settings.VideoEnabled)
        {
            return null;
        }

        var worst = StreamChain.Worst(StreamChain.For(StreamInput()));
        return worst.Light is StreamChain.Light.Red or StreamChain.Light.Amber ? $"{worst.Name}: {worst.Words}" : string.Empty;
    }

    /// <summary>A fix button beside one of the Stream page's lights.</summary>
    private void OnStreamFix(StreamChain.Fix fix)
    {
        switch (fix)
        {
            case StreamChain.Fix.StartWebServer:
                _localScreens?.StartServerFromElsewhere();
                break;
            case StreamChain.Fix.TurnOnPublishing:
                GoToPage("Club Website");
                break;
            case StreamChain.Fix.TryPort4455:
                _settings.VideoObsPort = 4455;
                _settings.Save();
                break;
            case StreamChain.Fix.OpenObsHelp:
            case StreamChain.Fix.CopyObsPasswordAgain:
                AppSupport.OpenGuide(GuidePages.For("Stream"));
                break;
        }
    }
}
