# C# on .NET 10 for the backend, with free tooling only

The backend is C# on .NET 10 LTS (ASP.NET Core, EF Core + Npgsql, PostgreSQL) in Linux containers. We considered TypeScript end-to-end, which AI agents write equally well, but the platform is built by 3 engineers who mostly specify and review agent-written code. Reviewing a language they already master is the main limit on throughput and correctness. It also keeps LegalDesk 12's C# rules and tests directly usable as reference.

## Consequences

- No paid tooling or libraries. Development uses VS Code + the open-source C# extension + Claude Code; not Visual Studio or C# Dev Kit, which need paid licences above Visual Studio Community's revenue limit.
- Hangfire Pro, Kendo UI and Crystal Reports are replaced with free alternatives.
- **Telerik Reporting is kept** (it runs on .NET 8+ on Linux with its SkiaSharp engine). Existing LegalDesk 12 `.trdp` reports can be migrated by repointing their data sources, and Tenants keep the web report designer. QuestPDF was rejected: it adds a cost of about USD 4,999 (Enterprise tier, needed by publicly traded groups) for developer-written PDFs only.
