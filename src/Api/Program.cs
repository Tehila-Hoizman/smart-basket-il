using Serilog;
using SmartBasket.Infrastructure;
using SmartBasket.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Serilog replaces the default logging providers. Levels come from the "Serilog" section
// of appsettings.json; output goes to the console (structured, one event per line).
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(
    builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName));

// GET /health runs a trivial query through the DbContext: 200 if the database answers, 503 if not.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<SmartBasketDbContext>("database");

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapHealthChecks("/health");

app.Run();
