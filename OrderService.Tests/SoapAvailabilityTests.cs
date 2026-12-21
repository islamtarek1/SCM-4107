using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SCM_4107.OrderService.Services;

namespace OrderService.Tests;

public class SoapAvailabilityTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string SoapNamespace = "http://schemas.xmlsoap.org/soap/envelope/";
    private const string ContractNamespace = "urn:scm-4107:inventory";
    private readonly WebApplicationFactory<Program> _factory;

    public SoapAvailabilityTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("Jwt__SigningKey", JwtTestConstants.SigningKey);
        Environment.SetEnvironmentVariable("Jwt__Issuer", JwtTestConstants.Issuer);
        Environment.SetEnvironmentVariable("Jwt__Audience", JwtTestConstants.Audience);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IInventoryClient>();
                services.AddSingleton<IInventoryClient, FakeInventoryClient>();
            });
        });
    }

    [Fact]
    public async Task AvailabilityReturnsInventoryWithoutJwt()
    {
        using var client = _factory.CreateClient();
        using var request = new StringContent(
            CreateRequest("4107-R1"),
            Encoding.UTF8,
            "text/xml");
        request.Headers.Add("SOAPAction", "\"urn:scm-4107:inventory:GetAvailability\"");

        var response = await client.PostAsync("/soap/availability", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/xml", response.Content.Headers.ContentType!.ToString());
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync());
        XNamespace soap = SoapNamespace;
        XNamespace contract = ContractNamespace;
        Assert.Equal("4107-R1", document.Root!
            .Element(soap + "Body")!
            .Element(contract + "GetAvailabilityResponse")!
            .Element(contract + "ResourceId")!.Value);
        Assert.Equal("4127", document.Root!
            .Element(soap + "Body")!
            .Element(contract + "GetAvailabilityResponse")!
            .Element(contract + "AvailableQuantity")!.Value);
    }

    [Fact]
    public async Task InvalidResourceReturnsSoapClientFault()
    {
        using var client = _factory.CreateClient();
        using var request = new StringContent(
            CreateRequest("invalid"),
            Encoding.UTF8,
            "text/xml");

        var response = await client.PostAsync("/soap/availability", request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync());
        XNamespace soap = SoapNamespace;
        var fault = document.Root!.Element(soap + "Body")!.Element(soap + "Fault");
        Assert.NotNull(fault);
        Assert.Equal("soap:Client", fault!.Element("faultcode")!.Value);
        Assert.Equal("Resource not found", fault.Element("faultstring")!.Value);
    }

    [Fact]
    public async Task WsdlIsServedAsXml()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/soap/availability?wsdl");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync());
        XNamespace wsdl = "http://schemas.xmlsoap.org/wsdl/";
        Assert.NotNull(document.Root!.Element(wsdl + "binding"));
        Assert.NotNull(document.Root.Element(wsdl + "service"));
    }

    [Fact]
    public async Task OpenApiMarksAnonymousSoapOperationsAsPublic()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var soapPath = document.RootElement
            .GetProperty("paths")
            .GetProperty("/soap/availability");

        foreach (string method in new[] { "get", "post" })
        {
            var operation = soapPath.GetProperty(method);
            Assert.True(operation.TryGetProperty("security", out var security));
            Assert.Equal(JsonValueKind.Array, security.ValueKind);
            Assert.Empty(security.EnumerateArray());
        }

        Assert.True(soapPath.GetProperty("post")
            .GetProperty("responses")
            .TryGetProperty("500", out _));

        var transactionCreate = document.RootElement
            .GetProperty("paths")
            .GetProperty("/api/transactions")
            .GetProperty("post");
        Assert.False(transactionCreate.TryGetProperty("security", out _));
        Assert.NotEmpty(document.RootElement.GetProperty("security").EnumerateArray());
    }

    private static string CreateRequest(string resourceId) =>
        $"""
         <soap:Envelope xmlns:soap="{SoapNamespace}" xmlns:inv="{ContractNamespace}">
           <soap:Body>
             <inv:GetAvailability>
               <inv:ResourceId>{resourceId}</inv:ResourceId>
             </inv:GetAvailability>
           </soap:Body>
         </soap:Envelope>
         """;
}
