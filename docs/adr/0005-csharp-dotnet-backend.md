# C# on .NET 10 for the backend, with free tooling only

The backend is C# on .NET 10 LTS (ASP.NET Core, EF Core + Npgsql, PostgreSQL) in Linux containers. We considered TypeScript end-to-end, which AI agents write equally well, but the platform is built by 3 engineers who mostly specify and review agent-written code. Reviewing a language they already master is the main limit on throughput and correctness. It also keeps LegalDesk's C# rules and tests directly usable as reference.

## Consequences

- No paid tooling or libraries. Development uses VS Code + the open-source C# extension + Claude Code; not Visual Studio or C# Dev Kit, which need paid licences at a company of TOTVS's size.
- Hangfire Pro, Telerik/Kendo and Crystal Reports are replaced with free alternatives.
