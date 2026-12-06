using System.Net;

namespace HeatCaller;

/// <summary>
/// The iPad Announcer (plans/announcer-tablet-plan.md): /announcer, its view
/// at /api/announcer and its presses at /api/announcer/press, behind the
/// Announcer PIN. Never on the relay.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad as a new local screen"): a press to the PC on
/// the track's Wi-Fi takes milliseconds, where the relay's would wait up to
/// four seconds for the PC to collect it - far too slow for Quiet. The
/// spotlight lines can carry a driver's notes, some of them juniors', which
/// is why it has a PIN of its own and why nothing here is ever published.
/// </remarks>
public sealed partial class WebServerService
{
    /// <summary>
    /// The PIN the iPad Announcer needs. Required: with none set, or one
    /// shorter than four digits, the page won't open. Separate from the
    /// remote's: whoever has the announcer's iPad shouldn't be able to throw
    /// a red flag, and a marshal with the remote shouldn't be able to silence
    /// the PA.
    /// </summary>
    public string AnnouncerPin
    {
        get => _announcerPin;
        set => _announcerPin = PinChanged(_announcerPin, value, _announcerPinLockout);
    }

    private string _announcerPin = string.Empty;

    /// <summary>The whole-PIN limit for the Announcer PIN. See PinLockout.</summary>
    private readonly PinLockout _announcerPinLockout = new(50);

    /// <summary>The last presses' ids, so a press sent twice is run once.</summary>
    private readonly AnnouncerPressIds _announcerPresses = new();

    /// <summary>How long a press waits for the PC's answer.</summary>
    internal static readonly TimeSpan AnnouncerPressWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The Announcer view as last published (AnnouncerControl.PublishedView),
    /// safe from any thread. Null until the window exists.
    /// </summary>
    internal Func<AnnouncerPublished?>? AnnouncerViewNow { get; set; }

    /// <summary>
    /// Runs a press from the iPad on the UI thread and waits for it, as
    /// RunCommand does for the remote. Null for a press the PC doesn't know.
    /// </summary>
    internal Func<AnnouncerPress, AnnouncerPressAnswer?>? RunAnnouncerPress { get; set; }

    /// <summary>GET /api/announcer?v=N: the view, or "same" with the live part when nothing else changed since N.</summary>
    private void HandleAnnouncerView(HttpListenerContext context)
    {
        if (!PinAccepted(context, AnnouncerPin, required: true, scope: "announcer"))
        {
            return;
        }

        if (AnnouncerViewNow?.Invoke() is not { } published)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, "{\"ok\":false,\"error\":\"Laptop still starting - try again in a moment.\"}");
            return;
        }

        int? asked = int.TryParse(context.Request.QueryString["v"], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v
            : null;

        WriteJson(context, AnnouncerJson.Answer(published, asked));
    }

    /// <summary>POST /api/announcer/press: one press, run once, answered in words.</summary>
    private void HandleAnnouncerPress(HttpListenerContext context)
    {
        if (!IsAppWrite(context) || !PinAccepted(context, AnnouncerPin, required: true, scope: "announcer")
            || !HostAccepting(context))
        {
            return;
        }

        var press = AnnouncerPressRules.Parse(ReadCappedBodyAsync(context.Request, AnnouncerPressRules.MaxBody).GetAwaiter().GetResult());

        if (press is null)
        {
            context.Response.StatusCode = 400;
            WriteJson(context, AnnouncerPressRules.Json(new AnnouncerPressAnswer(false, AnnouncerPressRules.Unknown)));
            return;
        }

        // The id is kept per device, so one iPad's ids can't answer another's.
        var id = ClientKey(context) + "|" + press.Id;

        if (!_announcerPresses.TryBegin(id, DateTime.UtcNow, out var first))
        {
            // Sent twice: the first press's answer, never a second run.
            WriteAnnouncerAnswer(context, first.Wait(AnnouncerPressWait) ? first.Result : NotAnswered());
            return;
        }

        var answer = RunAnnouncer(press);
        _announcerPresses.Finish(id, answer ?? new AnnouncerPressAnswer(false, AnnouncerPressRules.Unknown));

        if (answer is null)
        {
            context.Response.StatusCode = 400;
            WriteJson(context, AnnouncerPressRules.Json(new AnnouncerPressAnswer(false, AnnouncerPressRules.Unknown)));
            return;
        }

        WriteAnnouncerAnswer(context, answer);
    }

    private AnnouncerPressAnswer? RunAnnouncer(AnnouncerPress press)
    {
        // Read once: the host can set or clear it from its own thread.
        var run = RunAnnouncerPress;

        if (run is null)
        {
            return new AnnouncerPressAnswer(false, "Laptop still starting - try again in a moment.");
        }

        try
        {
            return run(press);
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] iPad Announcer press {press.Press}: failed on the laptop ({ex.Message}).");
            return new AnnouncerPressAnswer(false, "The PC hit a problem with that. Check the PC.");
        }
    }

    private static AnnouncerPressAnswer NotAnswered() =>
        new(false, "The PC didn't answer. Try again, or use the PC.");

    private static void WriteAnnouncerAnswer(HttpListenerContext context, AnnouncerPressAnswer answer)
    {
        // A press the PC turned down is still a press it heard: 200, with ok
        // false and the reason, so the page shows the words, not an error.
        WriteJson(context, AnnouncerPressRules.Json(answer));
    }
}
