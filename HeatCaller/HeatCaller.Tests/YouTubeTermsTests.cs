namespace HeatCaller.Tests;

/// <summary>
/// YouTube's own terms (5 Dec 2026, Asher, Google verification of the
/// YouTube sign-in). YouTube's developer policies (III.A.1) ask an app that
/// uses YouTube API Services to link YouTube's Terms of Service, and to
/// say in its own terms that users are bound by them. Before this the
/// Stream page linked nothing and the beta terms never named YouTube's.
/// </summary>
public sealed class YouTubeTermsTests
{
    [Fact]
    public void The_line_beside_the_sign_in_links_YouTubes_terms_and_our_privacy_wording()
    {
        var links = YouTubeWords.TermsLinks;

        Assert.Equal(2, links.Count);
        Assert.Equal(("https://www.youtube.com/t/terms", YouTubeWords.TermsLinkWords),
            (links[0].Url, YouTubeWords.TermsLine.Substring(links[0].Start, links[0].Length)));
        Assert.Equal(("https://heatcaller.com/privacy#youtube", YouTubeWords.PrivacyLinkWords),
            (links[1].Url, YouTubeWords.TermsLine.Substring(links[1].Start, links[1].Length)));
    }

    [Fact]
    public void The_two_links_do_not_overlap()
    {
        var links = YouTubeWords.TermsLinks;

        Assert.All(links, l => Assert.True(l.Start >= 0));
        Assert.True(links[0].Start + links[0].Length <= links[1].Start);
    }

    [Fact]
    public void The_beta_terms_bind_a_club_that_signs_in_to_YouTubes_terms()
    {
        Assert.Contains("you agree to be bound by the YouTube Terms of Service", Terms.Text, StringComparison.Ordinal);
        Assert.Contains("https://www.youtube.com/t/terms", Terms.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_privacy_notice_points_to_what_HeatCaller_does_with_a_YouTube_account()
    {
        Assert.Contains("https://heatcaller.com/privacy#youtube", Terms.Text, StringComparison.Ordinal);
        Assert.Contains("https://myaccount.google.com/permissions", Terms.Text, StringComparison.Ordinal);
    }
}
