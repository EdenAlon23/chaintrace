using ChainTrace.Api.Infrastructure;
using ChainTrace.Data;
using ChainTrace.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Do not advertise the server stack (information disclosure).
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Composition root: the only place that knows about every layer.
builder.Services
    .AddDataLayer(builder.Configuration)
    .AddServicesLayer();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<ChainTraceDbContext>("postgres", tags: ["ready"]);

var app = builder.Build();

// Local Compose and tests migrate on startup; production runs migrations as a separate deployment step.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseMigrator.MigrateAsync(app.Services);
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthorization();

// Liveness: the process is up. Readiness: dependencies (Postgres) are reachable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapControllers();

await app.RunAsync();
