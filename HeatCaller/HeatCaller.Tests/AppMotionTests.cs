using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>D5 (30 Nov 2026): Focus follows the same Windows switch as the Stream page.</summary>
public sealed class AppMotionTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void Focus_moves_only_with_both_windows_switches_on(bool uiEffects, bool animations, bool moves) =>
        Assert.Equal(moves, AppMotion.FocusMoves(uiEffects, animations));

    [Fact]
    public void Focus_reads_the_switch_the_stream_page_reads()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HeatCaller", "MainForm.Focus.cs")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var focus = File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "MainForm.Focus.cs"));
        Assert.Equal(2, focus.Split("AppMotion.FocusMoves(SystemInformation.UIEffectsEnabled, AppMotion.On)").Length - 1);
    }
}
