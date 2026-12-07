using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Venly.Auth.Helper;
using Venly.Backend.Common;
using Venly.Backend.Common.Authentication;

namespace Venly.Backend.Utilities.Tests.Auth;

/// <summary>Eventspaces staff are their own principal type: neither SendGram staff nor Eventspaces users.</summary>
public class EventspacesStaffAuthTests
{
    private static async Task<bool> Authorize(string principalType, string policy)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authorization:Issuer"] = "http://auth/",
            ["Authorization:MetadataAddress"] = "http://auth/.well-known/openid-configuration",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddSendGramJwtAuthentication(config);
        await using var provider = services.BuildServiceProvider();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(SendGramAuth.PrincipalTypeClaim, principalType), new Claim("sub", "STF1")], "test"));
        var result = await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, policy);
        return result.Succeeded;
    }

    [Theory]
    [InlineData(SendGramAuth.StaffOnlyPolicy, false)]
    [InlineData(SendGramAuth.CustomerOnlyPolicy, false)]
    [InlineData(SendGramAuth.EventspacesUserOnlyPolicy, false)]
    [InlineData(SendGramAuth.EventspacesStaffOnlyPolicy, true)]
    public async Task An_eventspaces_staff_token_satisfies_only_the_eventspaces_staff_policy(string policy, bool expected) =>
        Assert.Equal(expected, await Authorize(SendGramAuth.EventspacesStaffPrincipal, policy));

    [Fact]
    public async Task A_SendGram_staff_token_fails_the_eventspaces_staff_policy() =>
        Assert.False(await Authorize(SendGramAuth.StaffPrincipal, SendGramAuth.EventspacesStaffOnlyPolicy));

    [Fact]
    public void The_principal_literal_is_eventspaces_staff() =>
        Assert.Equal("eventspaces_staff", SendGramAuth.EventspacesStaffPrincipal);

    [Fact]
    public void The_controller_base_requires_the_eventspaces_staff_policy()
    {
        var policies = typeof(EventspacesStaffController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().Select(a => a.Policy).Where(p => p is not null);
        Assert.Equal([SendGramAuth.EventspacesStaffOnlyPolicy], policies);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body;
        public HttpRequestMessage? Request;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":900}", Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task The_staff_assertion_posts_the_eventspaces_staff_grant_with_staff_id_and_comma_roles()
    {
        var handler = new CapturingHandler();
        var client = new AuthClient(
            new HttpClient(handler) { BaseAddress = new Uri("http://auth") },
            Options.Create(new AuthClientOptions { HmacSecret = "s" }));

        var pair = await client.IssueEventspacesStaffTokensAsync("STF1", ["administrator", "finance"], CancellationToken.None);

        Assert.NotNull(pair);
        Assert.Equal(
            "grant_type=urn%3Asendgram%3Agrant-type%3Averified-eventspaces-staff-assertion&staff_id=STF1&roles=administrator%2Cfinance",
            handler.Body);
        Assert.True(handler.Request!.Headers.Contains("X-Signature"));
    }

    [Fact]
    public async Task A_refresh_is_signed_so_AuthService_can_refuse_one_that_bypasses_the_owning_service()
    {
        var handler = new CapturingHandler();
        var client = new AuthClient(
            new HttpClient(handler) { BaseAddress = new Uri("http://auth") },
            Options.Create(new AuthClientOptions { HmacSecret = "s" }));

        await client.RefreshTokensAsync("r1", CancellationToken.None);

        Assert.Equal("grant_type=refresh_token&refresh_token=r1", handler.Body);
        Assert.True(handler.Request!.Headers.Contains("X-Signature"));
    }
}
