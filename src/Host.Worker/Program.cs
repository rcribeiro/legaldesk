using LegalDesk.Host.Api;
using LegalDesk.Platform.Jobs;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddLegalDeskModules(builder.Configuration);
builder.Services.AddJobsWorker(); // the job runner (ADR-0047 §4): Exports, notification e-mails, clean-up

await builder.Build().RunAsync();
