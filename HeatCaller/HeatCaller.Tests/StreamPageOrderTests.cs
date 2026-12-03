using System.Reflection;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's order (2 Dec 2026, Asher: "The setup bar should be
/// above the what people see window"): Set up streaming, the guide, sits
/// under the header's buttons and above What people see, Graphics and
/// Camera. It used to be under them, a scroll away from Go live.
/// </summary>
public sealed class StreamPageOrderTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void The_setup_guide_is_above_what_people_see_and_under_the_buttons()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var page = new StreamPageControl();

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                page.Finish();

                var guide = Field<Control>(page, "_guide");
                var top = Field<Control>(page, "_top");
                var buttons = Field<Control>(page, "_main").Parent!;

                var column = Assert.IsAssignableFrom<TableLayoutPanel>(guide.Parent);
                Assert.Same(column, top.Parent);
                Assert.Same(column, buttons.Parent);

                Assert.True(column.GetRow(buttons) < column.GetRow(guide), "The guide should be under the header's buttons.");
                Assert.True(column.GetRow(guide) < column.GetRow(top), "The guide should be above What people see.");
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failed is not null)
        {
            throw new Xunit.Sdk.XunitException(failed.ToString());
        }
    }

    private static T Field<T>(StreamPageControl page, string name) =>
        (T)typeof(StreamPageControl).GetField(name, Private)!.GetValue(page)!;
}
