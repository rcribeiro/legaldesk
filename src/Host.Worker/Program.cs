using LegalDesk.Host.Api;
using LegalDesk.Host.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddLegalDeskModules(builder.Configuration);
builder.Services.AddHostedService<Heartbeat>();

await builder.Build().RunAsync();
