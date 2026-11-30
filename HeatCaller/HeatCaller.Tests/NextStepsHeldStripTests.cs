using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// 30 Nov 2026: the first screenshot of Next Steps' held-results strip showed
/// its button as "Make" - Make Results Final cut off, because it was left to
/// AutoSize inside a plain panel. It is now sized from its caption.
/// </summary>
public sealed class NextStepsHeldStripTests
{
    [Fact]
    public void Make_Results_Final_shows_its_whole_caption_inside_the_strip()
    {
        var seen = StaThread.Run(() =>
        {
            using var data = new TempAppData();
            new AppSettings { StartMaximized = false, HasCompletedFirstRun = true, HasSeenRaceDaySetup = true, AutoBackupEnabled = false, ConnectDecodersAtStartup = false }.Save();

            var events = RaceEventStore.Load();
            var day = new RaceEvent { Name = "Tuesday", ClassNames = new List<string> { "Stock" } };
            events.Upsert(day);
            events.SetActive(day.Id);

            var window = new MainForm { LayoutCheckMode = true, StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) };

            try
            {
                window.Show();
                StaThread.Settle();
                window.SizeContentForLayoutCheck(new Size(1280, 800));
                StaThread.Settle();
                typeof(MainForm).GetMethod("GoToPage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { "Race Day" });
                StaThread.Settle();

                var today = (TodayControl)typeof(MainForm).GetField("_todayControl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                var held = new ResultsFinal.Held("Stock", new ProtestWindow.RoundWindow("Q2", DateTime.UtcNow.AddMinutes(-2), RoundKind.Qualifier, false, "QQ2"),
                    ResultsFinal.Hold.Query, 1);

                today.HeldResults = () => new[] { held };
                today.RefreshAll();
                StaThread.Settle();

                var button = today.MakeFinalButton;
                var strip = button.Parent!;
                var caption = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, TextFormatFlags.SingleLine).Width;

                return (text: button.Text, width: button.Width, caption, inside: strip.ClientRectangle.Contains(button.Bounds), shown: today.HeldStripText.Length > 0);
            }
            finally
            {
                window.Close();
                window.Dispose();
            }
        }, TimeSpan.FromMinutes(3), () => "Next Steps with results held");

        Assert.True(seen.shown, "the strip shows");
        Assert.Equal("Make Results Final", seen.text);
        Assert.True(seen.width > seen.caption, $"the button ({seen.width} px) is wider than its caption ({seen.caption} px)");
        Assert.True(seen.inside, "the button sits wholly inside the strip");
    }
}
