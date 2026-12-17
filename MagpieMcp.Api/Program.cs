using MagpieMcp.Api;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.AddAppServices(builder.Configuration);

var app = builder.Build();

// IMPORTANT: This must be placed BEFORE MapMcp() and any other endpoints
app.UseCors();

// Stateless Streamable HTTP at "/": POST only (no standalone SSE GET/DELETE stream).
// GET "/" is the plain-text health response mapped below.
app.MapMcp();

app.MapGet("/", () => "Dynamic MCP Server Running");

app.Run();
