---
applyTo: "**/*.{cs,csproj,razor,sln,slnx,props,targets,json,css,js}"
---

# .NET agent skills for Spinaprize

Use `dotnet/skills` plugins when available:

- Use `dotnet/setup-local-sdk` if SDK setup does not match `global.json`.
- Use `dotnet-blazor` skills for Razor component authoring, UI planning, form/input handling, component coordination, prerendering, and JS interop.
- Use `dotnet-test` skills for xUnit test execution, focused filters, test gap analysis, assertion quality, and coverage analysis.
- Use `dotnet-msbuild` skills for solution/project changes, binlog generation, build failure analysis, project references, and MSBuild modernization.
- Use `dotnet-nuget/convert-to-cpm` only when central package management is explicitly desired.
- Use `dotnet-aspnetcore` skills for host, middleware, endpoint, and observability work.

Default validation for code changes is `dotnet test Spinaprize.slnx`.
