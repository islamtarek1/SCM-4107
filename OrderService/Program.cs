using Grpc.Net.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Text;
using SCM_4107.InventoryService;
using SCM_4107.OrderService.Models;
using SCM_4107.OrderService.Services;
using SCM_4107.OrderService.Soap;
using SCM_4107.OrderService.WebSockets;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "assignment-config.json"),
    optional: false,
    reloadOnChange: false);

var validResourceIds = builder.Configuration
    .GetSection("Assignment:InitialQuantities")
    .GetChildren()
    .Select(section => section.Key)
    .ToHashSet(StringComparer.Ordinal);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "JWT Bearer token",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecuritySchemeReference("Bearer", document, null),
            new List<string>()
        }
    });
    options.OperationFilter<AnonymousEndpointSecurityFilter>();
});
builder.Services.AddSingleton<TransactionStore>();
builder.Services.AddSingleton(serviceProvider =>
    new WebSocketHub(validResourceIds, serviceProvider.GetRequiredService<ILogger<WebSocketHub>>()));

var jwtSigningKey = builder.Configuration["Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(jwtSigningKey))
    throw new InvalidOperationException("Jwt:SigningKey must be supplied through configuration or environment variables.");
if (Encoding.UTF8.GetByteCount(jwtSigningKey) < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 UTF-8 bytes.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "scm-4107-order-service";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "scm-4107-clients";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdministratorOnly", policy =>
        policy.RequireRole("Administrator"));
});

var inventoryAddress = builder.Configuration["InventoryGrpc:Address"] ?? "http://localhost:5118";
builder.Services.AddSingleton(_ =>
{
    var channel = GrpcChannel.ForAddress(inventoryAddress);
    return new Inventory.InventoryClient(channel);
});
builder.Services.AddSingleton<IInventoryClient, GrpcInventoryClient>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseWebSockets();
app.UseAuthentication();
app.UseAuthorization();
app.MapSoapAvailability();
app.MapTransactionWebSocket();

IResult ValidationError(string message) =>
    Results.BadRequest(new ApiError("validation_error", message));

IResult InventoryError(InventoryOperationResult result) =>
    result.Message.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        ? Results.Json(
            new ApiError("inventory_unavailable", result.Message),
            statusCode: StatusCodes.Status502BadGateway)
        : Results.Json(
            new ApiError("inventory_error", result.Message),
            statusCode: StatusCodes.Status409Conflict);

app.MapPost("/api/transactions", async (
    CreateTransactionRequest request,
    TransactionStore transactions,
    IInventoryClient inventory,
    WebSocketHub notifications,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.ResourceId))
        return ValidationError("ResourceId is required.");

    if (!validResourceIds.Contains(request.ResourceId))
        return ValidationError("Invalid resource ID.");

    if (request.Quantity <= 0)
        return ValidationError("Quantity must be greater than zero.");

    var reserve = await inventory.ReserveAsync(
        request.ResourceId,
        request.Quantity,
        cancellationToken);
    if (!reserve.Success)
        return InventoryError(reserve);

    var transaction = transactions.Create(request.ResourceId, request.Quantity);
    await notifications.PublishAsync(
        new TransactionNotification(
            transaction.Id,
            transaction.ResourceId,
            "created",
            reserve.Quantity),
        cancellationToken);
    return Results.Created($"/api/transactions/{transaction.Id}", transaction);
})
.WithName("CreateTransaction")
.WithSummary("Creates a transaction and reserves inventory")
.Produces<Transaction>(StatusCodes.Status201Created)
.Produces<ApiError>(StatusCodes.Status400BadRequest)
.Produces<ApiError>(StatusCodes.Status409Conflict)
.Produces<ApiError>(StatusCodes.Status502BadGateway)
.Produces(StatusCodes.Status401Unauthorized)
.RequireAuthorization();

app.MapGet("/api/transactions/{id}", (
    string id,
    TransactionStore transactions) =>
{
    if (string.IsNullOrWhiteSpace(id))
        return Results.BadRequest(new ApiError("validation_error", "Transaction ID is required."));

    return transactions.TryGet(id, out Transaction? transaction)
        ? Results.Ok(transaction)
        : Results.NotFound(new ApiError("not_found", "Transaction not found."));
})
.WithName("GetTransaction")
.Produces<Transaction>(StatusCodes.Status200OK)
.Produces<ApiError>(StatusCodes.Status404NotFound)
.Produces(StatusCodes.Status401Unauthorized)
.RequireAuthorization();

app.MapPut("/api/transactions/{id}", async (
    string id,
    UpdateTransactionRequest request,
    TransactionStore transactions,
    IInventoryClient inventory,
    WebSocketHub notifications,
    CancellationToken cancellationToken) =>
{
    if (request.Quantity <= 0)
        return ValidationError("Quantity must be greater than zero.");

    if (!transactions.TryGet(id, out Transaction? existing) || existing is null)
        return Results.NotFound(new ApiError("not_found", "Transaction not found."));

    InventoryOperationResult inventoryResult;
    if (request.Quantity == existing.Quantity)
    {
        inventoryResult = await inventory.GetStockAsync(
            existing.ResourceId,
            cancellationToken);
    }
    else if (request.Quantity > existing.Quantity)
    {
        inventoryResult = await inventory.ReserveAsync(
            existing.ResourceId,
            request.Quantity - existing.Quantity,
            cancellationToken);
    }
    else
    {
        inventoryResult = await inventory.AdjustAsync(
            existing.ResourceId,
            request.Quantity - existing.Quantity,
            cancellationToken);
    }

    if (!inventoryResult.Success)
        return InventoryError(inventoryResult);

    if (!transactions.TryUpdate(id, request.Quantity, out Transaction? updated) || updated is null)
        return Results.NotFound(new ApiError("not_found", "Transaction not found."));

    await notifications.PublishAsync(
        new TransactionNotification(
            updated.Id,
            updated.ResourceId,
            "updated",
            inventoryResult.Quantity),
        cancellationToken);
    return Results.Ok(updated);
})
.WithName("UpdateTransaction")
.Produces<Transaction>(StatusCodes.Status200OK)
.Produces<ApiError>(StatusCodes.Status400BadRequest)
.Produces<ApiError>(StatusCodes.Status404NotFound)
.Produces<ApiError>(StatusCodes.Status409Conflict)
.Produces<ApiError>(StatusCodes.Status502BadGateway)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status403Forbidden)
.RequireAuthorization("AdministratorOnly");

app.MapDelete("/api/transactions/{id}", async (
    string id,
    TransactionStore transactions,
    IInventoryClient inventory,
    WebSocketHub notifications,
    CancellationToken cancellationToken) =>
{
    if (!transactions.TryGet(id, out Transaction? existing) || existing is null)
        return Results.NotFound(new ApiError("not_found", "Transaction not found."));

    var release = await inventory.ReleaseAsync(
        existing.ResourceId,
        existing.Quantity,
        existing.Id,
        cancellationToken);
    if (!release.Success)
        return InventoryError(release);

    if (!transactions.TryDelete(id))
        return Results.NotFound(new ApiError("not_found", "Transaction not found."));

    await notifications.PublishAsync(
        new TransactionNotification(
            existing.Id,
            existing.ResourceId,
            "cancelled",
            release.Quantity),
        cancellationToken);
    return Results.NoContent();
})
.WithName("DeleteTransaction")
.Produces(StatusCodes.Status204NoContent)
.Produces<ApiError>(StatusCodes.Status404NotFound)
.Produces<ApiError>(StatusCodes.Status409Conflict)
.Produces<ApiError>(StatusCodes.Status502BadGateway)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status403Forbidden)
.RequireAuthorization("AdministratorOnly");

app.Run();

public partial class Program;

public sealed class AnonymousEndpointSecurityFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.ActionDescriptor.EndpointMetadata?
            .OfType<IAllowAnonymous>()
            .Any() == true)
        {
            operation.Security = new List<OpenApiSecurityRequirement>();
        }
    }
}
