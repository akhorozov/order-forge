// ApiService Program.cs — stub; full implementation in DP-5
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var app = builder.Build();

app.MapDefaultEndpoints(); // /health/live, /health/ready

app.Run();
