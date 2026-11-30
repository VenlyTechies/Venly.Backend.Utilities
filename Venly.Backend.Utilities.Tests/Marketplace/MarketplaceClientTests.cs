using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Venly.Backend.Utilities.Tests.Notification;
using Venly.Marketplace.Helper;
namespace Venly.Backend.Utilities.Tests.Marketplace;
public class MarketplaceClientTests
{
    private static MarketplaceClient NewClient(HttpStatusCode code, string json, Action<HttpRequestMessage>? capture = null) =>
        new(new HttpClient(new FakeHttpMessageHandler((request, _) =>
            {
                capture?.Invoke(request);
                return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json) });
            }))
            { BaseAddress = new Uri("http://marketplaceservice:8080") },
            Options.Create(new MarketplaceClientOptions { HmacSecret = "mk-secret" }), NullLogger<MarketplaceClient>.Instance);

    [Fact]
    public async Task Commitments_are_read_from_the_signed_internal_route()
    {
        HttpRequestMessage? sent = null;
        var client = NewClient(HttpStatusCode.OK, """{"responseCode":200,"responseData":{"openBookingIds":["BKG1","BKG2"]}}""", r => sent = r);
        var c = await client.GetCommitmentsAsync("USR 1", CancellationToken.None);
        Assert.Equal(["BKG1", "BKG2"], c!.OpenBookingIds);
        Assert.Equal("/internal/users/USR%201/commitments", sent!.RequestUri!.AbsolutePath);
        Assert.NotEmpty(sent.Headers.GetValues("X-Signature").Single());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, """{"responseData":null}""")]
    public async Task Anything_unexpected_is_null_so_the_caller_never_acts_blind(HttpStatusCode code, string json)
    {
        Assert.Null(await NewClient(code, json).GetCommitmentsAsync("U", CancellationToken.None));
    }
}
