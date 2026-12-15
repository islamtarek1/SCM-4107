using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SCM_4107.OrderService.Models;
using SCM_4107.OrderService.Services;

namespace OrderService.Tests;

public class JwtAuthorizationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public JwtAuthorizationTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("Jwt__SigningKey", JwtTestConstants.SigningKey);
        Environment.SetEnvironmentVariable("Jwt__Issuer", JwtTestConstants.Issuer);
        Environment.SetEnvironmentVariable("Jwt__Audience", JwtTestConstants.Audience);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = JwtTestConstants.SigningKey,
                    ["Jwt:Issuer"] = JwtTestConstants.Issuer,
                    ["Jwt:Audience"] = JwtTestConstants.Audience
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IInventoryClient>();
                services.AddSingleton<IInventoryClient, FakeInventoryClient>();
            });
        });
    }

    [Fact]
    public async Task MissingTokenReturnsUnauthorized()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/transactions/missing");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("invalid-token")]
    [InlineData("__INVALID_SIGNATURE__")]
    public async Task InvalidTokenReturnsUnauthorized(string token)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/transactions/missing");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiredTokenReturnsUnauthorized()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateExpiredToken());

        var response = await client.GetAsync("/api/transactions/missing");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task WrongSignatureIssuerOrAudienceReturnsUnauthorized()
    {
        string[] invalidTokens =
        [
            JwtTestTokenFactory.CreateInvalidSignatureToken(),
            JwtTestTokenFactory.CreateInvalidIssuerToken(),
            JwtTestTokenFactory.CreateInvalidAudienceToken()
        ];

        foreach (string token in invalidTokens)
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            var response = await client.GetAsync("/api/transactions/missing");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task UserCanCreateAndReadButCannotPutOrDelete()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateUserToken());

        var create = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R2", Quantity = 5 });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var transaction = await create.Content.ReadFromJsonAsync<Transaction>();

        var read = await client.GetAsync($"/api/transactions/{transaction!.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var put = await client.PutAsJsonAsync(
            $"/api/transactions/{transaction.Id}",
            new UpdateTransactionRequest { Quantity = 6 });
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);

        var delete = await client.DeleteAsync($"/api/transactions/{transaction.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task AdministratorCanPutAndDelete()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateAdministratorToken());

        var create = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R2", Quantity = 5 });
        var transaction = await create.Content.ReadFromJsonAsync<Transaction>();

        var put = await client.PutAsJsonAsync(
            $"/api/transactions/{transaction!.Id}",
            new UpdateTransactionRequest { Quantity = 6 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var delete = await client.DeleteAsync($"/api/transactions/{transaction.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }
}
