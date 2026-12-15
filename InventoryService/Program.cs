using SCM_4107.InventoryService;
using SCM_4107.InventoryService.Data;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);
if (Enum.TryParse(
    builder.Configuration["Kestrel:EndpointDefaults:Protocols"],
    ignoreCase: true,
    out HttpProtocols grpcProtocols))
{
    builder.WebHost.ConfigureKestrel(options =>
        options.ConfigureEndpointDefaults(listenOptions => listenOptions.Protocols = grpcProtocols));
}

builder.Configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "assignment-config.json"),
    optional: false,
    reloadOnChange: false);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddGrpc();
builder.Services.AddSingleton(_ =>
{
    var initialQuantities = builder.Configuration
        .GetSection("Assignment:InitialQuantities")
        .GetChildren()
        .ToDictionary(section => section.Key, section => section.Get<int>());
    var minimumQuantities = builder.Configuration
        .GetSection("Assignment:MinimumQuantities")
        .GetChildren()
        .ToDictionary(section => section.Key, section => section.Get<int>());

    return new InventoryStore(initialQuantities, minimumQuantities);
});

var app = builder.Build();

app.MapGrpcService<InventoryGrpcService>();
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast =  Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast");

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
