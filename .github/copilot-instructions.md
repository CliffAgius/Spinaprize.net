# Copilot instructions

Follow the repo-level guidance in `AGENTS.md`.

Key context: this is a .NET 10 Blazor Web App with xUnit tests. Use `Spinaprize.slnx` as the solution entry point, keep MVP event data in memory unless persistence is requested, and preserve the accessibility-focused projection UI.

Preferred commands:

```bash
dotnet restore Spinaprize.slnx
dotnet build Spinaprize.slnx
dotnet test Spinaprize.slnx
dotnet run --project src/Spinaprize.Web
```

If `dotnet/skills` plugins are available, prefer the repo-relevant plugins documented in `AGENTS.md`: `dotnet`, `dotnet-msbuild`, `dotnet-nuget`, `dotnet-test`, `dotnet-aspnetcore`, and `dotnet-blazor`.
