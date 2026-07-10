# Agent instructions

## Project overview

Spinaprize.net is a .NET 10 Blazor Web App for meetup prize draws. It lets organizers create an in-memory event, configure prizes and sponsors, share attendee entry links/codes, run a display-friendly draw wheel, reveal winners, export a manager report, and close the event.

## Repository layout

- `Spinaprize.slnx` is the solution entry point.
- `src/Spinaprize.Web` contains the Blazor Web App.
- `src/Spinaprize.Web/Components/Pages` contains routeable Razor pages for the organizer, attendee, wheel, winner, and report flows.
- `src/Spinaprize.Web/Services` contains app services. `SpinaprizeEventService` is the singleton in-memory event store for the MVP.
- `src/Spinaprize.Web/Models` contains request, event, prize, attendee, winner, and wheel display models.
- `tests/Spinaprize.Web.Tests` contains xUnit tests for core event behavior.
- `docs/screenshots` stores existing UI screenshots; do not regenerate or replace them unless the task asks for screenshot updates.

## Environment and commands

- Use the .NET SDK requested by `global.json` (`10.0.301`, `rollForward: latestFeature`).
- Restore/build the solution with `dotnet restore Spinaprize.slnx` and `dotnet build Spinaprize.slnx`.
- Run tests with `dotnet test Spinaprize.slnx`.
- Run the app locally with `dotnet run --project src/Spinaprize.Web`.

## Coding guidance

- Preserve nullable reference types and implicit usings.
- Follow the existing minimal-hosting Blazor pattern in `Program.cs`.
- Keep the MVP data model in memory unless the task explicitly asks for persistence.
- Keep organizer-only access flows tied to `ManagerAccessState` and manager-key validation.
- Maintain the projection-friendly, accessible UI: high contrast, large controls, keyboard focus states, and reduced-motion behavior.
- Prefer small, testable service/model changes over embedding business logic directly in Razor components.
- Add or update xUnit coverage in `tests/Spinaprize.Web.Tests` when changing event rules, attendee registration, prize drawing, reporting, or manager access behavior.

## Relevant dotnet/skills plugins

When the `dotnet/skills` marketplace is available, install the plugins that match this repo:

```text
/plugin marketplace add dotnet/skills
/plugin install dotnet@dotnet-agent-skills
/plugin install dotnet-msbuild@dotnet-agent-skills
/plugin install dotnet-nuget@dotnet-agent-skills
/plugin install dotnet-test@dotnet-agent-skills
/plugin install dotnet-aspnetcore@dotnet-agent-skills
/plugin install dotnet-blazor@dotnet-agent-skills
```

Use the relevant skills as follows:

- `dotnet/setup-local-sdk`: use when the local SDK is missing or does not satisfy `global.json`.
- `dotnet-blazor/plan-ui-change`, `author-component`, `coordinate-components`, `collect-user-input`, `support-prerendering`, and `use-js-interop`: use for Blazor UI, form, component coordination, prerendering, and JavaScript interop changes.
- `dotnet-test/run-tests`, `filter-syntax`, `test-gap-analysis`, `assertion-quality`, and `coverage-analysis`: use for test execution, focused filters, test quality review, and coverage/risk analysis.
- `dotnet-msbuild/binlog-generation`, `binlog-failure-analysis`, `resolve-project-references`, `directory-build-organization`, and `msbuild-modernization`: use for build failures or project-system changes.
- `dotnet-nuget/convert-to-cpm`: use only if dependency management grows enough to justify central package management.
- `dotnet-aspnetcore/configuring-opentelemetry-dotnet`: use when adding observability to the web host.

The `dotnet-data`, `dotnet-maui`, `dotnet-ai`, `dotnet-upgrade`, `dotnet-test-migration`, `dotnet-template-engine`, and `dotnet11` plugins are not part of the default workflow for this repo. Use them only when a task explicitly enters those areas.

## PR expectations

- Keep changes focused and avoid unrelated refactors.
- Do not commit build outputs, screenshots, coverage artifacts, `.binlog` files, secrets, or local environment files.
- Before handing off code changes, run the narrowest useful validation command. For most app changes, use `dotnet test Spinaprize.slnx`.
