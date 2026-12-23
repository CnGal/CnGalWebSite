# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

CnGal 资料站 — a non-profit, wiki-style Chinese Galgame/AVG encyclopedia website. This is the second-generation full rewrite, organized as a .NET monorepo with ~62 projects targeting net10.0 (migrating from net7.0/net8.0). The main site is at `https://www.cngal.org/`.

## Build, run and test

Run the commands below from the repository root with the .NET 10 SDK. For local service configuration, MySQL migrations and the login-free sample API, see [the local development guide](Docs/development/HowToRun.md).

```bash
# Build the API Server (REST backend)
dotnet build ./CnGalWebSite/CnGalWebSite.APIServer

# Build the new MainSite (Blazor Server, InteractiveServer mode)
dotnet build ./CnGalWebSite/CnGalWebSite.MainSite

# Run MainSite after setting its local endpoints (see HowToRun.md)
dotnet run --project ./CnGalWebSite/CnGalWebSite.MainSite --no-launch-profile

# NUnit tests without the browser suite; or run just one SQLite regression
dotnet test ./CnGalWebSite/CnGalWebSite.UnitTest --filter 'TestCategory!=Browser&FullyQualifiedName!~ExamineBrowserTests'
dotnet test ./CnGalWebSite/CnGalWebSite.UnitTest --filter 'Name=RecordWithoutObjectIsRejectedWithoutThrowing'

# Check formatting without rewriting the repository
dotnet format CnGalWebSite.sln --verify-no-changes

# Docker build (each deployable service has its own Dockerfile)
docker build -f ./CnGalWebSite/CnGalWebSite.APIServer/Dockerfile .
```

- Browser tests are separate: `CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md` gives the local fixture, host settings and Edge test command.
- The legacy `.github/workflows/dotnet.yml` is manually disabled on GitHub. It requests .NET 7, builds APIServer and the old Server host, and targets the hosts instead of the NUnit test project. Use the .NET 10 build and test commands above to verify MainSite changes.
- **No dedicated linter** — code style is enforced by `.editorconfig` at the solution level

## Architecture

The solution (`CnGalWebSite.sln`) is organized into solution folders grouping projects by subsystem:

### Subsystems (independently deployable)

| Subsystem | Description |
|---|---|
| **Main Site** (主站) | The primary CnGal encyclopedia, comprising an API backend, multiple Blazor frontend hosts, and shared component libraries |
| **Project Site** (企划站) | Project/planning showcase — own API + SSR + WASM |
| **Game Site** (游戏站) | Gaming community site — own API + SSR + WASM |
| **IdentityServer** (开放平台) | Centralized OpenID Connect auth provider, issues JWT tokens with `CnGalAPI`, `FileAPI`, `TaskAPI` scopes |
| **DrawingBed** (图床) | Dedicated image/file hosting service |
| **ExamineService** (审核) | Content review/audit service |
| **TimedTask** (定时任务) | Scheduled background job runner |
| **Expo** (展会) | Convention/event management platform |
| **Kanban / RobotClient** (看板娘) | QQ chatbot with ChatGPT integration |
| **Maui** | Mobile app (MAUI) |

**Unmaintained** (regardless of recent commits; leave alone unless asked): `Server`, `BlazorWeb`, `BlazorWebAuto*`, `ProjectSite.*`, `GameSite.*`, `RobotClient*`, `Maui`, `IdentityServer.Admin.WASM`, `HistoryData`, `PostTools`. The legacy `WebAssembly` host is still maintained.

### Main Site Architecture (two generations coexist)

**Legacy generation** (still used in production):
- `CnGalWebSite.APIServer` — REST API (traditional `Startup.cs` pattern, controllers with `[Route("api/entries/[action]")]` attribute routing)
- `CnGalWebSite.Server` + `CnGalWebSite.Shared` + `CnGalWebSite.WebAssembly` — Blazor UI with three hosting models (Server, WASM, Auto)

**New refactored generation** (active development target) runs on .NET 10 Blazor Web with static SSR and InteractiveServer rendering.

- `CnGalWebSite.MainSite` — Blazor Web host (`Program.cs` top-level statements)
- `CnGalWebSite.MainSite.Shared` — pages, layouts, services, and the in-house `Cg*` design system components
- `CnGalWebSite.SDK.MainSite` — query and command services for the main API, image API and task API
- `CnGalWebSite.Components` — new reusable component library (DataTables, Cards, Buttons, Inputs, etc.)

**Prefer working in the new `MainSite` / `MainSite.Shared` / `SDK.MainSite` stack unless the task explicitly targets the legacy system.**

### Data Layer

- **Database**: MySQL 8.0 via EF Core 10 (`Microting.EntityFrameworkCore.MySql` / Pomelo)
- **DbContext**: `AppDbContext` in APIServer, extends `IdentityDbContext<ApplicationUser>` with ~60+ `DbSet<T>` properties
- **Repository pattern**: `IRepository<TEntity, TPrimaryKey>` / `RepositoryBase<TEntity, TPrimaryKey>` wraps `DbSet<T>` with CRUD + LINQ query methods. Controllers use repositories directly — there is no service layer for basic CRUD.
- **All FK relationships** use `DeleteBehavior.Restrict` (no cascading deletes)
- **DateTime values** are automatically converted to/from UTC (±8 hours for China timezone)
- **Search**: Meilisearch

### Editing and review

The new `EntryCommandService` submits to the same `api/entries` create or section-edit actions as the older clients. Controllers resolve submitted names to entities; `EntryService.ExaminesCompletion` computes the differences and `IEditRecordService.SaveAndApplyEditRecord` handles the resulting review record. Normalize or validate input before these steps; historical replay in `RecordHistoryService` must still interpret older records as written.

### Authentication

- IdentityServer4 (forked `Cnblogs.IdentityServer4.*` packages) issues JWT tokens
- **API Server** validates JWT Bearer tokens with `ApiScope` policy requiring `CnGalAPI` scope
- **MainSite** uses cookie + OIDC hybrid with `CookieOidcRefresher` for silent token refresh
- Roles: `Admin`, `SuperAdmin`, `Editor`, `User`

### DI Conventions

- **Legacy APIServer**: Automated registration — any class ending in `Service` or `Provider` registers as its public interfaces (scoped). Repositories register as transient.
- **New MainSite**: `AddMainSiteSdk()` wires the SDK to the host. See the [frontend standard](Docs/development/frontend-standards.md) for named HTTP clients and the authenticated host adapter.

### Key Middleware (MainSite, in order)

1. Scheme override (forces HTTPS in non-dev)
2. Content-Type guard — rejects POSTs with empty Content-Type (prevents antiforgery crashes)
3. Forwarded headers (reverse proxy)
4. Cache-Control — different strategies: unauthenticated HTML caches 5min on CDN; authenticated/mini-mode uses `private, no-cache, no-store`

### Shared Libraries

| Library | Purpose |
|---|---|
| `CnGalWebSite.DataModel` | Domain entities, ViewModels/DTOs |
| `CnGalWebSite.Core` | Core abstractions and interfaces |
| `CnGalWebSite.Extensions` | C# extension methods |
| `CnGalWebSite.Helper` | Utility/helper classes |
| `CnGalWebSite.EventBus` | RabbitMQ messaging wrapper |
| `CnGalWebSite.HealthCheck` | Health check endpoint models |

## Code Conventions

From `.editorconfig` (in `CnGalWebSite/` subdirectory):
- 4-space indent for C#/VB; 2-space for JSON/XML/YAML/config
- UTF-8 with BOM for `.cs`, `.css`, `.js`, `.json`, `.html`, `.razor` files
- `var` preferred when type is apparent; expression-bodied properties/indexers/accessors
- Braces always required; Allman style (newline before open brace)
- `readonly` fields suggested; PascalCase for const fields
- `public`/`private` before `static`/`virtual`/`override`/`async` in modifier order

## Browser Support Policy (new MainSite)

This policy applies to front-end code in `CnGalWebSite.MainSite` and `CnGalWebSite.MainSite.Shared`.

| Support level | Chrome / Edge | Firefox | Safari / iOS Safari | Expected behavior |
|---|---|---|---|---|
| Target | ≥ 114 | ≥ 125 | ≥ 17.0 | Full experience, including native `popover` top-layer UI. |
| Minimum | ≥ 111 | ≥ 121 | ≥ 16.4 | Core functionality and styles must work. This floor reflects the existing use of `color-mix()`, `:has()`, and import maps. |

1. Use [Baseline Widely available](https://web.dev/baseline) features directly, including `color-mix()`, `:has()`, `<dialog>`, `popover`, `dvh`/`svh`, `inert`, and `color-scheme`.
2. For Newly available or Limited availability features, use CSS-only progressive enhancement or lightweight, feature-detected fallbacks without introducing third-party polyfills. Examples include `scrollbar-color`, `<dialog closedby>`, `@starting-style` with `transition-behavior: allow-discrete`, `position-area`, `field-sizing`, `content-visibility`, `text-wrap: balance` / `text-wrap: pretty`, and `hidden="until-found"`.
3. Ensure interactive components work on both static SSR and InteractiveServer pages.

## Key NuGet Dependencies

- **UI**: Masa.Blazor 1.11 (Material Design 3), Blazored.LocalStorage/SessionStorage
- **Auth**: IdentityServer4 (forked), JWT Bearer, OpenIdConnect
- **Data**: EF Core 10, Pomelo MySQL provider, Meilisearch
- **Logging**: NLog (legacy Server), Serilog (IdentityServer), Application Insights (APIServer)
- **Messaging**: MailKit (email), RabbitMQ via EventBus
