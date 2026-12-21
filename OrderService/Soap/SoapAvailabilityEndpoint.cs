using System.Xml;
using System.Xml.Linq;
using SCM_4107.OrderService.Services;

namespace SCM_4107.OrderService.Soap;

public static class SoapAvailabilityEndpoint
{
    private static readonly XNamespace SoapNamespace = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace ContractNamespace = "urn:scm-4107:inventory";

    public static IEndpointRouteBuilder MapSoapAvailability(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/soap/availability", (HttpContext context) =>
        {
            string wsdlPath = Path.Combine(AppContext.BaseDirectory, "Soap", "Availability.wsdl");
            context.Response.ContentType = "text/xml; charset=utf-8";
            return Results.File(wsdlPath, "text/xml; charset=utf-8");
        }).AllowAnonymous();

        endpoints.MapPost("/soap/availability", HandleAvailabilityAsync)
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK, contentType: "text/xml")
            .Produces(StatusCodes.Status500InternalServerError, contentType: "text/xml");

        return endpoints;
    }

    private static async Task HandleAvailabilityAsync(
        HttpContext context,
        IInventoryClient inventory)
    {
        XDocument request;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 1024 * 1024
            };

            using var bodyReader = new StreamReader(context.Request.Body);
            string bodyContent = await bodyReader.ReadToEndAsync(context.RequestAborted);
            if (bodyContent.Length > settings.MaxCharactersInDocument)
                throw new XmlException("SOAP request is too large.");

            using var textReader = new StringReader(bodyContent);
            using var reader = XmlReader.Create(textReader, settings);
            request = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            await WriteFaultAsync(context, "Client", "Malformed SOAP XML.", StatusCodes.Status500InternalServerError);
            return;
        }

        XElement? body = request.Root?.Element(SoapNamespace + "Body");
        XElement? operation = body?.Elements().FirstOrDefault();

        if (request.Root?.Name != SoapNamespace + "Envelope"
            || body?.Elements().Count() != 1
            || operation?.Name != ContractNamespace + "GetAvailability")
        {
            await WriteFaultAsync(context, "Client", "Unsupported SOAP request.", StatusCodes.Status500InternalServerError);
            return;
        }

        string? resourceId = operation.Element(ContractNamespace + "ResourceId")?.Value;
        if (string.IsNullOrWhiteSpace(resourceId))
        {
            await WriteFaultAsync(context, "Client", "ResourceId is required.", StatusCodes.Status500InternalServerError);
            return;
        }

        InventoryOperationResult stock = await inventory.GetStockAsync(
            resourceId,
            context.RequestAborted);

        if (!stock.Success)
        {
            bool invalidResource = stock.Message.Contains(
                "not found",
                StringComparison.OrdinalIgnoreCase);
            await WriteFaultAsync(
                context,
                invalidResource ? "Client" : "Server",
                stock.Message,
                StatusCodes.Status500InternalServerError);
            return;
        }

        var response = new XDocument(
            new XElement(SoapNamespace + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap", SoapNamespace),
                new XElement(SoapNamespace + "Body",
                    new XElement(ContractNamespace + "GetAvailabilityResponse",
                        new XAttribute(XNamespace.Xmlns + "inv", ContractNamespace),
                        new XElement(ContractNamespace + "ResourceId", resourceId),
                        new XElement(ContractNamespace + "AvailableQuantity", stock.Quantity)))));

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/xml; charset=utf-8";
        await response.SaveAsync(context.Response.Body, SaveOptions.DisableFormatting, context.RequestAborted);
    }

    private static async Task WriteFaultAsync(
        HttpContext context,
        string faultCode,
        string message,
        int statusCode)
    {
        var fault = new XDocument(
            new XElement(SoapNamespace + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap", SoapNamespace),
                new XElement(SoapNamespace + "Body",
                    new XElement(SoapNamespace + "Fault",
                        new XElement("faultcode", $"soap:{faultCode}"),
                        new XElement("faultstring", message)))));

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "text/xml; charset=utf-8";
        await fault.SaveAsync(context.Response.Body, SaveOptions.DisableFormatting, context.RequestAborted);
    }
}
