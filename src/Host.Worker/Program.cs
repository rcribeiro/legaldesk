using LegalDesk.Host.Api;
using LegalDesk.Host.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddLegalDeskModules(builder.Configuration);
builder.Services.AddHostedService<Heartbeat>();
builder.Services.AddHostedService<CoverageCheckJob>();

await builder.Build().RunAsync();
