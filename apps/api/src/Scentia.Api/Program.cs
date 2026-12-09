using Scentia.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();

// Errors go to clients as RFC 9457 problem details, never as stack traces.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();

app.MapHealthChecks("/health");

app.Run();

// Makes the entry point visible to the integration tests.
public partial class Program;
