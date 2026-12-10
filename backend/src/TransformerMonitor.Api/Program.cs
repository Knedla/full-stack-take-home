using TransformerMonitor.Api.Health;
using TransformerMonitor.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppDbContext(builder.Configuration);
builder.Services.AddVoltagePartitions(builder.Configuration);
builder.Services.AddHealthChecks().AddCheck<PartitionsHealthCheck>("partitions");

var app = builder.Build();

// The body is only the status: 200 for Healthy and Degraded, 503 for Unhealthy. What is wrong
// goes to the log, so the response never shows database errors.
app.MapHealthChecks("/health");

app.Run();
