// WorkerService Program.cs — stub; full implementation in DP-6
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var host = builder.Build();
host.Run();
