using System.Net;
using System.Text;
using WuberHelper.Core;
using Xunit;

namespace WuberHelper.Core.Tests;

public sealed class LinuxReleaseNoticeTests
{
    [Fact]
    public void Parse_AcceptsALinuxReleaseTagAndGitHubUrl()
    {
        HelperRelease? release = LinuxReleaseNotice.Parse(
            """{"tag_name":"linux-1.1.7-cfadedc","html_url":"https://github.com/uncleLukie/wuber-helper-linux/releases/tag/linux-1.1.7-cfadedc"}""");
        Assert.NotNull(release);
        Assert.Equal("linux-1.1.7-cfadedc", release!.Latest);
    }

    [Theory]
    [InlineData("""{"tag_name":"v1.1.7","html_url":"https://github.com/uncleLukie/wuber-helper-linux/releases/tag/v1.1.7"}""")]
    [InlineData("""{"tag_name":"linux-1.1.7-cfadedc","html_url":"https://example.com/releases"}""")]
    [InlineData("""{"tag_name":"linux-1.1.7-cfadedc","html_url":"http://github.com/uncleLukie/wuber-helper-linux/releases/tag/linux-1.1.7-cfadedc"}""")]
    public void Parse_RejectsOtherTagsAndUrls(string json) => Assert.Null(LinuxReleaseNotice.Parse(json));

    [Fact]
    public void IsNewer_WhenTheReleaseTagDiffers()
    {
        Assert.True(LinuxReleaseNotice.IsNewer("linux-1.1.7-bbbbbbb", "linux-1.1.7-aaaaaaa"));
        Assert.False(LinuxReleaseNotice.IsNewer("linux-1.1.7-aaaaaaa", "linux-1.1.7-aaaaaaa"));
        Assert.False(LinuxReleaseNotice.IsNewer("1.1.8", "linux-1.1.7-aaaaaaa"));
    }

    [Fact]
    public async Task CheckIfDue_ShowsADifferentRelease()
    {
        using var http = new HttpClient(new Handler("""{"tag_name":"linux-1.1.7-bbbbbbb","html_url":"https://github.com/uncleLukie/wuber-helper-linux/releases/tag/linux-1.1.7-bbbbbbb"}"""));
        var notice = new LinuxReleaseNotice(http, new HelperSettings(), () => { }, "linux-1.1.7-aaaaaaa");
        Assert.True(await notice.CheckIfDueAsync(DateTimeOffset.UtcNow));
        Assert.Equal("linux-1.1.7-bbbbbbb", notice.Visible?.Latest);
    }

    private sealed class Handler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
