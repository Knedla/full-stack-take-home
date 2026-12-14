using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TransformerMonitor.Api;
using TransformerMonitor.Api.HealthChecks;
using TransformerMonitor.Api.Meta;
using TransformerMonitor.Api.Transformers;
using TransformerMonitor.Api.Voltage;
using TransformerMonitor.Data;

var builder = WebApplication.CreateBuilder(args);
// The Debug build runs this file through GetDocument.Insider to write the OpenAPI document (see the csproj). That run has
// no connection string and needs no database, so the database is left out of it.
if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
    builder.Services.AddAppDbContext(builder.Configuration);
builder.Services.AddVoltagePartitions(builder.Configuration);
builder.Services.AddHealthChecks()
    // Liveness: the process answers. No database, so a database outage takes the API out of traffic, but does not
    // get it restarted.
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    // Connects to the database (EF Core's CanConnectAsync).
    .AddDbContextCheck<AppDbContext>("database")
    .AddCheck<PartitionsHealthCheck>("partitions");

// Invalid limits stop the app when it starts.
builder.Services.AddOptions<LimitOptions>()
    .Bind(builder.Configuration.GetSection(LimitOptions.SectionName))
    .ValidateDataAnnotations()
    .Validate(limits => limits.DefaultPageSize <= limits.MaxPageSize,
        "Limits:DefaultPageSize must not be larger than Limits:MaxPageSize.")
    .ValidateOnStart();
builder.Services.AddSingleton(provider => provider.GetRequiredService<IOptions<LimitOptions>>().Value);

// The checks of the requests. They hold only the limits, so one instance serves all requests.
builder.Services.AddSingleton<TransformersRequestValidator>();
builder.Services.AddSingleton<VoltageRequestValidator>();

// The database queries of the endpoints, one class per feature, each with the request's AppDbContext.
builder.Services.AddScoped<TransformerQueries>();
builder.Services.AddScoped<VoltageQueries>();
builder.Services.AddScoped<MetaQueries>();

// Enums by name, e.g. "Good" and "Day", in responses and in the OpenAPI document. Numbers only as JSON numbers: the web
// default also reads "5" as a number, and the OpenAPI document then types every number as "integer or string".
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
// Errors as problem details (RFC 9457). An unhandled exception gives a 500 without its message.
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();
app.UseExceptionHandler();
// A request the endpoint cannot bind, e.g. a missing bucket or bucket=day instead of Day, gets an empty 400
// from ASP.NET Core; this gives it a problem details body. The log says which parameter, at Debug level.
app.UseStatusCodePages();

// Readiness, e.g. for a load balancer: every check. The body is only the status: 200 for Healthy and Degraded, 503
// for Unhealthy, e.g. while the database cannot be reached. What is wrong goes to the log, so the response never
// shows database errors.
app.MapHealthChecks("/health");
// Liveness, e.g. for restarts: only the checks tagged "live", so only an API that does not answer fails it.
app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = check => check.Tags.Contains("live") });

// The API description at /openapi/v1.json, in every environment: it is the API's documentation.
app.MapOpenApi();

var api = app.MapGroup("/api");
api.MapTransformers();
api.MapVoltage();
api.MapMeta();

app.Run();
