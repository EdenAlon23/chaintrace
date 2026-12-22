using System.Text.Json.Serialization;
using ChainTrace.Api.Auth;
using ChainTrace.Api.Infrastructure;
using ChainTrace.Api.Workers;
using ChainTrace.Data;
using ChainTrace.Services;
using ChainTrace.Services.Users;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Do not advertise the server stack (information disclosure).
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Composition root: the only place that knows about every layer.
builder.Services
    .AddDataLayer(builder.Configuration)
    .AddServicesLayer()
    .AddChainTraceAuth(builder.Configuration)
    .AddTrustedReverseProxy(builder.Configuration);

builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
    policy.WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        .WithMethods("GET", "POST", "PATCH", "DELETE")
        .WithHeaders("Authorization", "Content-Type", AuthConstants.CsrfHeaderName, "If-Match")
        .AllowCredentials()));

if (builder.Configuration.GetValue("Tracing:WorkerEnabled", true))
{
    builder.Services.AddHostedService<TraceWorker>();
}

builder.Services.AddControllers(mvc => mvc.Filters.Add<ChainTrace.Api.Infrastructure.DomainExceptionFilter>())
    .AddJsonOptions(json =>
    {
        json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        // Numbers are numbers: "12" is refused where an integer is expected. This also keeps the
        // OpenAPI document (and so the generated TypeScript types) from saying "integer or string".
        json.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    });
// The OpenAPI generator reads these (minimal-API) options, not the MVC ones above, so both must
// match: before enums were added here, the document said "integer" while the API sent "Open".
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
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

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<UserService>().EnsureBootstrapAdminAsync(
        app.Configuration["Bootstrap:AdminEmail"], app.Configuration["Bootstrap:AdminPassword"]);
}

app.UseForwardedHeaders();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

// The OpenAPI document is served outside production only. Tests read it to catch contract drift
// against the copy the web client's types are generated from.
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapOpenApi().AllowAnonymous();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Liveness: the process is up. Readiness: dependencies (Postgres) are reachable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.MapControllers();

await app.RunAsync();
