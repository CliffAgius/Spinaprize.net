# Spinaprize.net
A tool to be used by Meet-ups for selecting recipients of giveaways from sponsors.

## Current MVP

Spinaprize.net is a Blazor Web App for meetup giveaway draws. It currently supports:

- Manager setup for meetup name, date, location, and logo branding.
- Prize and sponsor setup with optional sponsor logos and website links.
- Attendee entry through a QR-code link or manual six-digit code, with optional prize-winner photo permission and live attendee counts on the share screen.
- A wizard-style organizer flow from setup to prizes, draw settings, sharing, and the wheel.
- A screen-friendly draw wheel with organizer-selectable labels and repeat-winner eligibility settings on a separate settings screen.
- Private manager links for prize setup, winner reveals, and the manager-only report of winners, emails, prizes, sponsors, and photo permission status.
- Server-side active event persistence so organizers can refresh or restart the app and resume the draw with the private manager link.
- Organizer recovery from the overview if setup was interrupted before the private link was saved, plus an organizer-only recovery code shown on manager pages.
- Closing the active event, which deletes the saved active event data after confirmation.
- CSV export and a confirmation step before deleting event data.

The visual design uses bright .NET-inspired purples with high-contrast text, large controls, keyboard focus states, projection-focused presentation screens, and reduced-motion support for accessibility.

## Run locally

```bash
dotnet run --project src/Spinaprize.Web
```

## Test

```bash
dotnet test
```

## AI agent setup

This repo includes `AGENTS.md`, GitHub Copilot instructions, and VS Code plugin marketplace settings for the relevant [`dotnet/skills`](https://github.com/dotnet/skills) plugins.

For Copilot CLI or Claude Code, install the recommended .NET agent skills with:

```text
/plugin marketplace add dotnet/skills
/plugin install dotnet@dotnet-agent-skills
/plugin install dotnet-msbuild@dotnet-agent-skills
/plugin install dotnet-nuget@dotnet-agent-skills
/plugin install dotnet-test@dotnet-agent-skills
/plugin install dotnet-aspnetcore@dotnet-agent-skills
/plugin install dotnet-blazor@dotnet-agent-skills
```
