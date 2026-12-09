using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;
using StatisticsAnalysisTool.Enumerations;
using System.Net;
using System.Net.Http;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpUploaderTests
{
    [TestCase(ServerLocation.America, 1, "https://pow.west.albion-online-data.com")]
    [TestCase(ServerLocation.Asia, 2, "https://pow.east.albion-online-data.com")]
    [TestCase(ServerLocation.Europe, 3, "https://pow.europe.albion-online-data.com")]
    public void FromLocation_MapsToAlbionDataProjectIngest(ServerLocation location, int expectedId, string expectedUrl)
    {
        var server = AodpServer.FromLocation(location);

        Assert.That(server.Id, Is.EqualTo(expectedId));
        Assert.That(server.IngestBaseUrl, Is.EqualTo(expectedUrl));
    }

    [Test]
    public void FromLocation_UnknownReturnsNull()
    {
        Assert.That(AodpServer.FromLocation(ServerLocation.Unknown), Is.Null);
    }

    [Test]
    public async Task UploadAsync_SolvesPowAndPostsForm()
    {
        var handler = new FakeHandler(HttpStatusCode.OK);
        var uploader = new AodpHttpUploader(handler);
        var job = new AodpUploadJob("marketorders.ingest", "{\"Orders\":[]}", AodpServer.FromLocation(ServerLocation.Europe), "id-1", 0);

        var result = await uploader.UploadAsync(job, CancellationToken.None);

        Assert.That(result.Success, Is.True);
        Assert.That(handler.Requests[0].Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(handler.Requests[0].Uri, Is.EqualTo("https://pow.europe.albion-online-data.com/pow"));
        Assert.That(handler.Requests[1].Method, Is.EqualTo(HttpMethod.Post));
        Assert.That(handler.Requests[1].Uri, Is.EqualTo("https://pow.europe.albion-online-data.com/pow/marketorders.ingest"));
        Assert.That(handler.Requests[1].UserAgent, Does.StartWith("StatisticsAnalysisTool/"));

        var form = ParseForm(handler.Requests[1].Body);
        Assert.That(form["key"], Is.EqualTo("powkey"));
        Assert.That(form["serverid"], Is.EqualTo("3"));
        Assert.That(form["natsmsg"], Is.EqualTo("{\"Orders\":[]}"));
        Assert.That(form["identifier"], Is.EqualTo("id-1"));
        Assert.That(AodpPow.IsSolution("powkey", "0110", form["solution"]), Is.True);
    }

    [Test]
    public async Task UploadAsync_ReportsHttpErrorStatus()
    {
        var uploader = new AodpHttpUploader(new FakeHandler(HttpStatusCode.InternalServerError));
        var job = new AodpUploadJob("goldprices.ingest", "{}", AodpServer.FromLocation(ServerLocation.America), "id-2", 1);

        var result = await uploader.UploadAsync(job, CancellationToken.None);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Does.Contain("500"));
    }

    [Test]
    public async Task UploadAsync_ReportsUnreachableServer()
    {
        var uploader = new AodpHttpUploader(new ThrowingHandler());
        var job = new AodpUploadJob("goldprices.ingest", "{}", AodpServer.FromLocation(ServerLocation.America), "id-3", 1);

        var result = await uploader.UploadAsync(job, CancellationToken.None);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Does.Contain("Error in Pow Get request"));
    }

    [Test]
    public async Task UploadAsync_TruncatesLongErrorBodies()
    {
        var uploader = new AodpHttpUploader(new FakeHandler(HttpStatusCode.BadGateway, errorBody: new string('x', 5000)));
        var job = new AodpUploadJob("goldprices.ingest", "{}", AodpServer.FromLocation(ServerLocation.America), "id-4", 1);

        var result = await uploader.UploadAsync(job, CancellationToken.None);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Does.Contain("502"));
        Assert.That(result.Error.Length, Is.LessThan(300));
    }

    [Test]
    public async Task UploadAsync_GivesUpOnUnsolvablePow()
    {
        // "0101" can never match, every hex character's ASCII code starts with 0011 or 0110.
        var uploader = new AodpHttpUploader(new FakeHandler(HttpStatusCode.OK, wanted: "0101"), TimeSpan.FromMilliseconds(200));
        var job = new AodpUploadJob("goldprices.ingest", "{}", AodpServer.FromLocation(ServerLocation.America), "id-5", 1);

        var result = await uploader.UploadAsync(job, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Does.Contain("timed out"));
    }

    private static Dictionary<string, string> ParseForm(string body)
    {
        return body.Split('&')
            .Select(x => x.Split('=', 2))
            .ToDictionary(x => WebUtility.UrlDecode(x[0]), x => WebUtility.UrlDecode(x[1]));
    }

    private sealed record RecordedRequest(HttpMethod Method, string Uri, string UserAgent, string Body);

    private sealed class FakeHandler(HttpStatusCode postStatus, string wanted = "0110", string errorBody = "boom") : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.ToString(), request.Headers.UserAgent.ToString(), body));

            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"key\":\"powkey\",\"wanted\":\"{wanted}\"}}") };
            }

            return new HttpResponseMessage(postStatus) { Content = new StringContent(postStatus == HttpStatusCode.OK ? "OK" : errorBody) };
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("connection refused");
        }
    }
}
