using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>D2 (30 Nov 2026, Asher: "All as suggested"): the sidebar's Stream shows a still dot while Go live works.</summary>
public sealed class SidebarWorkingDotTests
{
    [Fact]
    public void A_page_working_is_marked_until_it_is_done()
    {
        using var nav = new SidebarNavList();

        nav.SetWorking("Stream", true);
        Assert.True(nav.IsWorking("Stream"));
        Assert.True(nav.IsWorking("stream"));

        nav.SetWorking("Stream", false);
        Assert.False(nav.IsWorking("Stream"));
    }
}
