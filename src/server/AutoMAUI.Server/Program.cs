using AutoMAUI.Server.Host;

var builder = WebApplication.CreateBuilder(args);

builder.AddAutoMauiServerHost();

var app = builder.Build();

await app.InitializeAutoMauiDatabaseAsync();

app.UseAutoMauiServerHost();

await app.RunAsync();

/// <summary>
/// Exposes the server entry point type for ASP.NET Core integration testing.
/// </summary>
public partial class Program;
