# Verk guide

[Quick start](../README.md#quick-start) · [CLI](#from-a-terminal) · [Jobs](#writing-a-job) · [Widgets](#razor-widgets) · [Apps](#apps-with-custom-pages) · [API and MCP](#access-tokens-the-api-and-mcp) · [Configuration](#configuration) · [Troubleshooting](#troubleshooting)

## Dashboard

**Desks** (`/`) opens the last desk you selected in this browser. You start with **My desk**. Choose **New desk** to start empty or copy another desk’s pins, order and tile sizes. Switch desks using the tabs. Each desk keeps its own layout, while the widgets and apps share their underlying data. To rename a desk, choose **Edit** then **Rename**, or **Rename** directly on an empty desk.

Use **Add** or pin deployed apps and widgets from the **Library** (`/library`) to the selected desk. **Jobs** (`/jobs`) lists single-file jobs and links to their reports, including any inline HTML widgets. Select a job to inspect its versions, schedule and required settings. Check logs in **Runs** and manage credentials, variables and access tokens under **Settings**.

**Runs** lists the latest 50 matching jobs, tests and app sessions below a chart of activity by UTC hour or day. Choose a bar to narrow the list, **Issues** to find failures, or **All dates** to include older runs. Select a name to open the log. **Settings** shows missing credentials and variables, active token counts, worker limits and email setup.

The dashboard’s **Get started** page (`/start`) walks you through building the same shared counter app two ways. It uses this host’s addresses for setup.

- **[Write C# with the CLI](#from-a-terminal)**. Create a job with `verk new <name>`, a widget with `verk new DailyOrders --widget` or an app with `verk new SharedCounter --app`. Edit the files, test with `verk run` and deploy the tested version with `verk deploy`.
- **[Work with an agent over MCP](#access-tokens-the-api-and-mcp)**. Connect the agent with an access token. Ask it to read the guide, build the app or job, test it on Verk and show you the log before you approve deployment.

For a new single-file job, you can also paste or upload C# in **Jobs → New job**. Choose **Test run**, check the log and select **Deploy** once the test passes. Use the CLI or MCP to update existing code.

## Requirements

- For the [Compose quick start](../README.md#quick-start), use a local Docker engine with Linux containers, Docker Compose and a socket at `/var/run/docker.sock`. Run Compose from the directory containing `compose.yaml`. Verk shares `$PWD/work` with Docker so both see each run at the same absolute path.
- Install the .NET 11 SDK (pinned in `global.json`) to use the CLI, build jobs locally or run the host with `dotnet run`. The host still needs Docker to run jobs.

## Moving from Kvarn

1. Stop the old host cleanly so live apps save their databases. Back up the data directory and master key. Verk keeps the `kvarn.db` filename, existing access tokens and browser pins. It reads the old host settings first, then applies `Verk__` overrides. It uses the old default key if the new one does not exist.
2. **For Docker Compose**, use `docker compose -p kvarn-dev -f dev/compose.yaml up --build` to reuse the original development volumes after stopping the old stack. Keep using the same project name for subsequent commands. A fresh `verk-dev` stack has separate volumes.
3. **For existing deployments**, keep the trusted `artifacts/packages/Kvarn.Client.1.7.0.nupkg` from the previous host build in place when building Verk. The host copies it privately for workers. Without it, versions that reference the old client need to be updated, tested and deployed again. Verk never rewrites saved code.
4. Install [Verk.Cli](#from-a-terminal) and sign in with `verk login`. The new CLI has a separate login file and uses `VERK_URL` and `VERK_TOKEN`. In existing workspaces, map `Verk.*` to the host alongside `Kvarn.*` in `nuget.config` and point agent instructions at `verk guide`.
5. When updating a program, use `#:package Verk.Client@1.*`, `using Verk.Client;`, `// verk: schedule` and `verk.data`. Change local environment variable prefixes to `VERK_`. Run `verk run` before `verk deploy` and keep the original job name to retain its history and state.

## From a terminal

1. Install the `verk` command. For Compose, [copy the packages from the running container](../README.md#work-from-the-terminal). If you started Verk with `dotnet run --project Verk.Host`, install from the package directory created by the build at the repository root.

   ```bash
   dotnet tool install --global Verk.Cli --source ./artifacts/packages
   ```

   If you use an existing HTTPS host, use its NuGet feed instead. The **Get started** page shows the command for your host.

2. Create a token under **Settings → Access tokens**, then sign in and paste it:

   ```bash
   verk login http://127.0.0.1:5080
   ```

3. Make a folder for your jobs, create one, test it on the host, and deploy it:

   ```bash
   mkdir verk-jobs && cd verk-jobs
   ```

   ```bash
   verk new weekly-report
   ```

   ```bash
   verk run weekly-report
   ```

   ```bash
   verk deploy weekly-report
   ```

The folder is a **workspace** with one `.cs` file per job and one subfolder per widget or app. The first `verk new` adds `nuget.config`, `AGENTS.md` and `CLAUDE.md`. The workspace's `AGENTS.md` directs coding agents to `verk guide` for current instructions. The command replaces an older `AGENTS.md` that contained the whole guide.

The CLI uses the job's filename without `.cs` or the widget or app folder name on the host. Renaming it creates a new entry unless you pass `--name` to keep the old name. For `run` and `deploy`, pass the name, file or folder, or omit it inside a widget or app folder or a workspace with just one program.

`verk run` prints the test log and exits with 1 on failure. `verk jobs` lists job schedules and app status. `verk guide` prints the host's current guide. `VERK_URL` and `VERK_TOKEN` override the saved login, which lives in `~/.config/verk-cli/config.json` (`%APPDATA%\verk-cli` on Windows). If you change the host, scheme, port or base path with `VERK_URL`, also set `VERK_TOKEN` for that destination.

## Reports and dashboard

A job can publish metrics, charts, lists, tables and Markdown. Each successful run creates an edition you can open later. Tests show a preview. Anyone who can reach the dashboard can read the reports.

To try a dashboard tile, create the [Razor widget](#razor-widgets) below.

1. Run `verk new DailyOrders --widget`, then `verk run DailyOrders`. Check the preview on the test run page.
2. Run `verk deploy DailyOrders` and choose **Run now** from its menu in **Library** to publish the first snapshot. Bookmark `/reports/DailyOrders` to see the latest edition.
3. Select a tab in **Desks** (`/`) and choose **Add**, or pin the widget from the Library. A widget can be pinned before its first successful run. Its tile shows a waiting message until it publishes a snapshot.
4. Choose **Edit** in the navigation bar to show each tile’s name, link and settings. The title opens the app or report. The settings icon opens its management page. Controls inside tiles are inactive while you edit. Drag a widget anywhere on the 12-column grid, including into an empty row. You can also select **Move** and click an empty cell, use the arrow keys, or select **Swap here** on another widget. The grid grows as you drag down. **Auto-fit** returns widgets to automatic placement.
5. Drag the bottom-right corner to resize, or pick a width and number of rows. Wide screens fit up to four widgets across. You can also **Reset size** or **Unpin** a widget.
6. Choose **Save** to keep positions, sizes and gaps in this browser or **Cancel** to discard changes. Phones stack widgets in a single column.

The bookmark opens the latest report from a successful scheduled or manual run. You can browse earlier editions. For a standalone widget, choose **Compare** to see a snapshot alongside the previous published edition. If a newer run fails, Verk shows a warning and keeps the last good report. Tests only preview the report.

With Verk.Client 1.8.0 or later, this is a complete job that publishes a chart from sample data.

```csharp
#:package Verk.Client@1.*
using Verk.Client;

var job = await Job.StartAsync();
await job.Report("Weekly orders")
    .Metric("Orders", 64)
    .Chart("Orders per day", [
        ("Mon", 12d), ("Tue", 15d), ("Wed", 14d), ("Thu", 8d),
        ("Fri", 11d), ("Sat", 3d), ("Sun", 1d)])
    .PublishAsync();
```

Add blocks in reading order. Keep credentials out of reports, results and state.

| Block | How to use it |
|---|---|
| `Markdown(text)` | Summarize the main finding with headings, emphasis, lists and links. |
| `Metric(label, value, detail?)` | Put related numbers together. Consecutive metrics share a row when space allows. |
| `List(items, title?)` or `List(items, select, title?)` | Pass `ReportItem` values directly or map each item to one. The list is numbered in input order. |
| `Table(rows, title?)` | Compare flat objects side by side. Property names become columns. |
| `Chart(title, points)` | Draw a line through ordered `(string Label, double Value)` pairs, e.g. `[("Mon", 12d), ("Tue", 15d), ("Wed", 14d)]`. |

`new ReportItem(Title, Description, Url, Value, Link, LinkLabel, Badge)` takes strings. Only `Title` is required. `Url` links the title, `Link` adds a second link and `Badge` highlights a short label such as “New”. Use absolute HTTP or HTTPS links. For forms or server-side actions, build an app.

Publish one report per run (up to 100 blocks, 5 MB total). Include at least one block or a widget. Use at most 65,536 characters per Markdown block, 1,000 rows per list or table, 32 columns per table and 365 points per chart.

### Razor widgets

Use Verk.Cli 1.8.0 or later and an updated host. The starter publishes sample orders daily at 08:00 in the host's time zone.

```bash
verk new DailyOrders --widget
verk run DailyOrders
verk deploy DailyOrders
```

- **`DailyOrders/Run.cs`** loads data, defines a record and calls `await Widget.RenderAsync(summary)`. Publish the HTML through `job.Widget` or attach it to a report. Remove the schedule line for manual refreshes.
- **`DailyOrders/Widget.razor`** holds the markup and typed `Model` parameter. Edit it in a Razor-aware editor for syntax highlighting. Verk builds both files together in the worker. See the [complete example](../Verk.Host/Features/Jobs/JobGuide.md#razor-widget-template).

With the .NET 11 SDK and Verk.Client 1.9.0 or later, the existing `#:package Verk.Client@1.*` line also enables local widget builds. Open the folder in Zed with the C# extension. The package makes `Widget.RenderAsync` available to Roslyn and compiles the sibling `Widget.razor` with `Run.cs`. Keep editing just those two files.

Run `dotnet build DailyOrders/Run.cs` to check both files locally.

If NuGet still selects a client older than 1.9.0 after a host upgrade, run `dotnet build DailyOrders/Run.cs -p:RestoreNoHttpCache=true` to refresh that widget. Restart Zed’s C# language server if it still shows the old diagnostic.

Open the test preview before deploying. After deployment, pin the widget from **Library**. Choose **Run now** in its menu or wait for the schedule to publish the first snapshot. The worker exits after rendering. The Library and desk link to the latest attempt if the first snapshot fails. After a successful publication, the last good snapshot stays available during refreshes and after failures. Converting a job or app to a widget starts a new snapshot history on the desk. Earlier editions remain accessible from their run links. Widgets can keep JSON job state and use the same sandbox and size limits as inline HTML widgets. Use a [live app](#apps-with-custom-pages) for server-side form submissions and SQLite storage.

### Dashboard widgets

Only deployed apps and Razor widgets appear on My desk. Single-file jobs can still publish HTML for their report and run preview. For a custom tile, ask your assistant to make a Razor widget. For example, “Show the top projects as a leaderboard. Let me select a project to read its description.”

With Verk.Client 1.8.0 or later, add `.Widget(html, data, height: 274)` before `.PublishAsync()` on a report, or publish a widget on its own with `await job.Widget(title, html, data).PublishAsync();`. Both accept optional data and a height of 100–1,000 pixels (default 274). My desk rounds this to the nearest grid height. The caption appears only while editing. Each row is 130 pixels tall with 14 pixels between rows. Only compact widgets that start at one row can be sized that small.

Write a self-contained HTML fragment with inline styles and scripts, up to 262,144 characters. Fetch data in C# and pass it separately. The widget reads it as `verk.data` with camelCase property names. The sandbox blocks `fetch`, remote assets, form submissions and browser storage. Use data URLs for images and fonts. See the [job guide example](../Verk.Host/Features/Jobs/JobGuide.md#dashboard-widgets).

To open an article in a new tab, use a link with `target="_blank"` and `rel="noopener noreferrer"` in the widget. Include the same HTTP or HTTPS address in the report as a list item's `Url` or `Link`.

## Apps with custom pages

Create apps and update their source through the [CLI](#from-a-terminal) or [MCP](#access-tokens-the-api-and-mcp). Choose **New → App setup** in a populated **Library** for instructions (`/start#apps`). From the Library you can test and deploy an uploaded draft, open a running app, stop or start its server and pin a deployed app to **My desk**.

Try the SQLite counter in your workspace with Verk.Cli 1.8.0 or later. Upgrade the host first because older hosts can ignore page sources.

```bash
verk new SharedCounter --app
verk run SharedCounter
verk deploy SharedCounter
```

```text
SharedCounter/
  Run.cs
  Pages/
    Home.razor
    Widget.razor
```

`verk run` starts a temporary server, checks that `GET /` returns HTTP 2xx inside the container and shuts it down without publishing a port. A test uses real credentials and variables. Keep the home page safe to request repeatedly. Test again after any change to the program or pages.

`verk deploy` starts the tested version, waits for an HTTP response and prints the app URL. Open it and click **Add one**. Refresh in another browser tab to see the shared count. The starter saves its count in SQLite across restarts.

Pin the counter from **Library** to **My desk** to click **Add one** inside its tile. If your browser blocks cookies in embedded apps, choose **Edit** and select the tile’s name to open the full app.

Use `verk stop SharedCounter` and `verk start SharedCounter` from any folder. Stopping a deployed app also cancels any pending starts. Verk starts running apps again when the host restarts. An app you stopped stays stopped until you start or deploy it. Apps have no cron schedule or **Run now** action.

Bookmark `/apps/SharedCounter`. It redirects to the current app address, `http://verk-{run-id}.localhost:{port}/`, which changes on restart. When the app is stopped, the same bookmark opens `/apps/SharedCounter/manage`. In **Library**, select the app’s title to open it or choose **Manage app** from its menu.

**App access is local to the Docker host.** Each server runs on its own Docker network with a port published on loopback. Verk does not authenticate requests to the app. For a remote host, arrange access on that machine through a separate authenticated reverse proxy or private tunnel. Use the app's current hostname for the upstream `Host` header. The dashboard's reverse proxy covers only Verk itself.

### Writing the app

With the .NET 11 SDK and Verk.Client 1.10.0 or later, open the app folder in Zed with the C# extension. The existing `#:package Verk.Client@1.*` line lets Roslyn resolve `WebApplication`, `App` and the page components. When `Pages/Home.razor` is present, the package includes every `.razor` file directly under `Pages/` and supplies the same router and imports as the host.

Run `dotnet build SharedCounter/Run.cs` to check the app locally. If NuGet cached an older version after a host upgrade, add `-p:RestoreNoHttpCache=true` to the build command. Use `verk run SharedCounter` to test the complete folder in an isolated worker before deploying.

- Keep the ASP.NET Core entry point and services in `Run.cs`. Start with `#:package Verk.Client@1.*` and add packages on separate `#:package Name@version` lines. Call `await Job.StartAsync()` once. Verk scans only this file for `job.Credential("key")`, `job.Variable("key")` and email usage.
- Put `@page "/"` in `Pages/Home.razor`. Add routes such as `@page "/history"` in `Pages/History.razor`, or share components between pages. Use `@inject` for services and named `EditForm` forms for server-side actions. The starter maps `app.MapRazorComponents<App>()` and waits in `await app.RunAsync()`. Leave port selection to Verk.
- **Library** and **My desk** show the app’s home page (`/`) unless the deployed app includes `Pages/Widget.razor` with `@page "/widget"`. In that case, both show the compact view. Selecting a Library preview opens the full app. On My desk, you can use links and forms inside the tile. The sandbox blocks pop-ups and navigation of the dashboard itself. See the [widget example](../Verk.Host/Features/Jobs/JobGuide.md#app-widget).
- Include up to 16 files directly under `Pages/`, including `Home.razor`. Use distinct names beginning with an uppercase ASCII letter, with up to 64 ASCII letters, digits or underscores before `.razor`. The combined source limit for the pages is 256 KiB.
- For an update, reuse the app name and send `Run.cs` and the complete set of Razor pages. The CLI does this automatically when you run `verk run SharedCounter`. With MCP, pass all the files to `test_job`. Deploy only the exact files that passed.

### Keeping a SQLite database

Apps use `job.DatabasePath` for persistent data. JSON state belongs to jobs. See the [SQLite connection example](../Verk.Host/Features/Jobs/JobGuide.md#optional-sqlite-storage) for `Run.cs`. Open connections with `Pooling=False`, avoid WAL mode, commit transactions and dispose each connection after use. The CLI uploads only `Run.cs` and the page sources. Verk supplies a working copy of the app's database at `/out/database.db`.

Verk saves the database (up to 32 MB per app) into `kvarn.db` when you stop or replace the app or shut down the host gracefully. Tests use disposable copies of the last saved database, so changes made by a running app may be absent from a test. Deleting the app deletes its database. Keep credentials out of the database and pages.

## Run it in Docker with HTTPS (development)

`dev/compose.yaml` runs the host in a container behind Caddy at https://localhost:8443, with the .NET development certificate. It's the same shape as a team setup: the host speaks plain HTTP inside, and the proxy handles HTTPS. Use it to try the `verk` command, MCP and the NuGet feed over HTTPS.

1. Trust the .NET development certificate (once per machine; macOS asks for your password), and export it for Caddy:

   ```bash
   dotnet dev-certs https --trust
   ```

   ```bash
   mkdir -p dev/certs
   dotnet dev-certs https --export-path dev/certs/localhost.pem --format PEM --no-password
   ```

2. Start it:

   ```bash
   docker compose -f dev/compose.yaml up --build
   ```

3. Open https://localhost:8443. **Get started** now shows the one-line `dotnet tool install` command, because the feed is on HTTPS.

What's different from `dotnet run`:

- **The host starts job and app containers through your Docker socket**, just like the [Compose quick start](../README.md#quick-start). That gives the host full control of Docker. Use only a trusted host image. Job and app containers never get the socket.
- **Run workspaces live in `/tmp/verk-dev/work`**, mounted at the same path inside the host's container, because Docker mounts a run's workspace by its path on your machine.
- **Data, the master key and tokens live in Docker volumes** (`verk-dev_data` and `verk-dev_keys`), apart from `data/kvarn.db`. `docker compose -f dev/compose.yaml down -v` deletes them.
- **Schedules use UTC** unless you set `VERK_TIME_ZONE`, for example `VERK_TIME_ZONE=Europe/Stockholm docker compose -f dev/compose.yaml up`.
- `dev/certs/` holds your development certificate's private key and is git-ignored.
- **The host trusts forwarded headers from any address** (`ASPNETCORE_FORWARDEDHEADERS_ENABLED`), which is safe only because nothing but the proxy can reach its container.

## Project layout

The [development guide](../dev/README.md) covers building and testing Verk, how the projects work together and how to run manual checks on a temporary host.

```text
Verk.Client/                    the library jobs and apps use, served as the Verk.Client package
Verk.Cli/                       the verk command, served as the Verk.Cli tool package
Verk.Host.Tests/                xUnit tests for app lifecycle, data recovery, uploads and client compatibility
Verk.Host/                      dashboard, API, MCP server, run queue and Docker runner
  Features/Apps/                ASP.NET Core project generation and live app management
  Features/Jobs/                job versions, schedules, upload/test/deploy pages and API, the job guide
  Features/Reports/             Library, My desk, job reports and edition history
  Features/Runs/                queue, scheduler, Docker execution, run pages, worker image
  Features/Tokens/              access tokens for the API and MCP
  Features/Packages/            the NuGet feed for Verk.Client and Verk.Cli
  Features/Assistants/          the MCP server
  Features/Credentials/         encrypted secrets, Credentials page
  Features/Variables/           plain settings, Variables page
  Features/Settings/            host-wide settings such as the mail server, Settings page
  Migrations/                   EF Core migrations for kvarn.db
Dockerfile                      the host's image with the published host and Docker CLI
compose.yaml                    local self-hosting with the published image
dev/                            development notes and the HTTPS setup with Docker Compose and Caddy
artifacts/packages/             git-ignored; the packages the host build makes
data/                           git-ignored
  kvarn.db                      SQLite: everything Verk stores, jobs included
```

## Writing a job

The job guide (`Verk.Host/Features/Jobs/JobGuide.md`, served at `/AGENTS.md` and `/api/guide`, and printed by `verk guide`) is written for AI assistants and covers the same ground in more detail. Give it to Claude or ChatGPT before asking for a job.

### The file

```csharp
#:package Verk.Client@1.*
// verk: schedule 0 8 * * 1-5

using Verk.Client;

var job = await Job.StartAsync();

var rows = new[]
{
    new { Name = "Verk", Stars = 1 },
    new { Name = "Mill", Stars = 2 },
};

await job.SetResultAsync(rows);
```

- **`#:package Verk.Client@1.*`** brings in the client. If uploaded code lacks the line, Verk adds it. The package also turns off Native AOT, so `SetResultAsync` and reflection-based `System.Text.Json` work. Its one dependency, AngleSharp (for `WebPage`), restores from nuget.org.
- **`// verk: schedule <cron>`** is optional. Five fields: minute, hour, day of month, month, day of week, in the host's time zone (`Verk:TimeZone`). Only the deployed version's schedule counts. A file with an invalid schedule is refused at upload.

### Credentials and variables

```csharp
var token = job.Credential("github");
var repository = job.Variable("github.repository");
```

Write the name as text inside the call. When a job is uploaded, Verk reads those calls to learn which credentials and variables the job uses, and the job receives only those. A name kept in a constant or built at runtime isn't found, and reading it fails with an error that says so. A run can't start until every key the job uses has a value. Click a key marked *missing* to set it.

### Web pages as Markdown

`Verk.Client` fetches a web page and turns it, or the parts a CSS selector picks, into Markdown:

```csharp
var page = await WebPage.LoadAsync("https://example.com/news");
var main = page.ToMarkdown();                      // <main>, else <article>, else the body without nav, header, footer, aside
var story = page.ToMarkdown("article.story");      // the first match; throws if nothing matches
var items = page.ToMarkdownAll(".news-list > li"); // one Markdown string per match
```

`WebPage.Parse(html, url)` and `Html.ToMarkdown(html, baseUrl)` convert HTML you already have. Links and images become absolute URLs, and scripts, styles, forms and hidden elements are dropped. It doesn't run JavaScript, so a page that builds its content in the browser converts to little. The client parses HTML with AngleSharp, which restores from nuget.org. `Verk.*` still comes only from the host.

### Sending email

Under **Settings → Email**, enter the server, port, username, password and sender address. Any job can then use that server to send email.

```csharp
await job.SendEmailAsync(job.Variable("report.email"), "Daily report", html);
```

`to` is one address or several separated by commas, and the body is HTML; the client adds a plain-text version made with `Html.ToMarkdown`. Verk connects with STARTTLS, usually on port 587; port 465 (implicit TLS) isn't supported. Leave the username empty for a server that doesn't sign in. The password is encrypted with the master key, like credentials.

Enter a new password if you change the SMTP server, port or username. Clear the username to disable sign-in and remove the saved password.

Only a job whose code calls `SendEmailAsync` receives the mail server, and it can't start until email is set up. A test run sends real email. To send from a job run on your own machine, set `VERK_SMTP_HOST`, `VERK_SMTP_PORT`, `VERK_SMTP_FROM`, and if the server signs in, `VERK_SMTP_USERNAME` and `VERK_SMTP_PASSWORD`.

### State between runs

A job can keep data for its next run, such as the newest item it has already reported:

```csharp
var seen = job.GetState<Seen>() ?? new Seen([]);
// ... find what's new ...
await job.SetStateAsync(new Seen(latestTags));

record Seen(string[] Tags);
```

State is one JSON value per job, at most 1 MB. Verk keeps it only when a run that isn't a test succeeds; after a failed run, the next one gets the state from before. A test run receives the real state but doesn't change it. The job's page shows the current state and has a **Clear state** button, and each run's page shows the state it set. Wait for active scheduled and manual runs to finish before clearing state. Deleting the job deletes its state. Don't put credentials in state: it's stored and shown as plain text.

### Run it on your own machine (optional)

The workspace's `nuget.config` finds `Verk.Client` on the host, so `dotnet build weekly-report.cs` checks that it compiles. Each file builds on its own; the other jobs in the folder don't get in the way. `dotnet run weekly-report.cs` runs it on your machine without the host or Docker. Pass values as environment variables: `VERK_CREDENTIAL_` or `VERK_VARIABLE_` followed by the key in upper case, with anything other than letters and digits replaced by `_`:

```bash
VERK_VARIABLE_GITHUB_REPOSITORY=dotnet/runtime dotnet run weekly-report.cs
```

A missing value's error message names the exact environment variable to set. When a job runs this way, `SetResultAsync` and `report.PublishAsync()` print their JSON to the console. `GetState` reads the state from `VERK_STATE` (JSON) if it's set, and `SetStateAsync` prints the state instead of keeping it.

The [development guide](../dev/README.md#build-and-test) explains how to build and check the client package from source.

### Test, then deploy

1. **Test.** Use **Test run** on an uploaded draft. The CLI's `verk run` and MCP's `test_job` upload changed files before testing. The run uses real credentials and variables and is marked *test*.
2. **Deploy.** Deploying needs a successful test run of exactly that code. **Run now** and the schedule then use the deployed version. Uploading new code doesn't change what's deployed until you deploy it.

The version number goes up only when a draft follows a deployed version: while you test and fix a draft, new code keeps its number (v1 stays v1 until it's deployed; the next upload is v2). Verk still keeps every upload, and each run records the exact code it ran and whether it was a test, a scheduled run or a manual one.

## The `Verk.Client` API

| Member | What it does |
|---|---|
| `Job.StartAsync()` | Connects the script to the host. When run locally, it reads `VERK_CREDENTIAL_*` and `VERK_VARIABLE_*` instead. |
| `job.Credential("key")` | Returns a credential (a secret), or throws if the job's code didn't name it when uploaded. |
| `job.Variable("key")` | Returns a variable (a plain setting), or throws if the job's code didn't name it when uploaded. |
| `job.SetResultAsync(value)` | Saves a job result. A list of flat objects shows as a table. Other results appear as formatted JSON. |
| `job.Report(title)` | Starts a [report](#reports-and-dashboard). Add blocks and an optional [widget](#dashboard-widgets), then call `await report.PublishAsync()` once. The result and report are independent. |
| `job.Widget(title, html, data?, height?)` | Starts a [widget](#dashboard-widgets) that can be published without report blocks. Call `.PublishAsync()` once. |
| `job.GetState<T>()` | Returns the job's saved state, or `default` when there is none. |
| `job.SetStateAsync(value)` | Sets state for the next job run if this run succeeds and isn't a test. |
| `job.DatabasePath` | Path for an app's optional SQLite database. Hosted apps get `/out/database.db`. Locally it resolves to `database.db` in the current directory. |
| `WebPage.LoadAsync(url)` | Fetches a web page; `page.ToMarkdown()`, `ToMarkdown("selector")` and `ToMarkdownAll("selector")` turn it, or parts of it, into Markdown. |
| `Html.ToMarkdown(html, baseUrl)` | Turns HTML you already have into Markdown. |
| `job.SendEmailAsync(to, subject, html)` | Sends an HTML email through the mail server set up on the **Settings** page. |
| `job.RunId` | The run's id (`"local"` when run outside the host). |
| `job.IsLocal` | `true` when the script runs outside the host. |

Anything a job writes to the console goes into the run's logs. Credential values are replaced with `***` before the logs are saved.

A job fails if it exits with a non-zero code or leaves an exception unhandled. A successful job can omit either or both outputs.

## Credentials and variables

Both are named values managed in the dashboard. Jobs pick up changes on the next run. Stop and start an app to refresh its settings. Names use letters, digits, `.`, `-` and `_`. A prefix such as `github.` keeps related keys together.

| | Credentials | Variables |
|---|---|---|
| For | Tokens, passwords, API keys | Repositories, URLs, limits, any plain setting |
| Stored in | `data/kvarn.db`, encrypted with the master key | `data/kvarn.db`, as plain text |
| Shown in the dashboard | Never; you can only replace or remove a value | Yes, and editable |
| Hidden in run logs | Yes, replaced by `***` | No |

Both pages list all declared keys, including keys without a value, and show which jobs and apps use each key.

### The master key

Credential values are encrypted with AES-GCM before they're saved. The key is 32 random bytes, base64-encoded, in one file:

- **Default location:** `~/.config/verk/master.key`. The host creates it on first start. Restrict access to the account running Verk.
- **Keep it outside `data/`.** The key protects stored credentials and the SMTP password. The database also contains source code, variables, results and reports, so protect the backup itself.
- **Back it up separately.** Without it, the stored credentials can't be decrypted and have to be entered again.
- **Elsewhere,** for example in Docker: point `Verk__MasterKeyPath` at the file, such as a Docker secret at `/run/secrets/verk_master_key`. To make a key yourself: `openssl rand -base64 32`.

The host checks the key at startup. If credentials are stored but the key is missing or different, the host refuses to start and says why. It never quietly creates a new key, which would make the stored credentials unreadable.

## Access tokens, the API and MCP

The **Tokens** page creates access tokens for the `verk` command and AI assistants. A token is shown once. Verk stores only its SHA-256 hash and the time it was last used. Revoke a token to cut it off.

Every request to `/api/` and `/mcp` needs `Authorization: Bearer <token>`.

| Endpoint | Does |
|---|---|
| `GET /api/jobs` | Lists jobs, widgets and apps with `isWidget`, `isApp`, `appStatus`, versions, schedule, next run and last run |
| `GET /api/jobs/{name}/source` | Reads the deployed C# and Razor sources. Use `?version=draft` or `?version=latest` to select pending work |
| `POST /api/jobs/{name}/test` | Uploads changed code and pages, then starts a test run (202) |
| `POST /api/jobs/{name}/deploy` | Deploys the exact code and pages that passed a test. Returns `appUrl` for apps |
| `POST /api/jobs/{name}/run` | Runs a deployed job now (202) |
| `GET /api/apps/{name}` | Returns the app's `name`, `status`, `url` and `error` |
| `POST /api/apps/{name}/start` | Starts a deployed app and returns its status and URL |
| `POST /api/apps/{name}/stop` | Stops a deployed app and returns its status |
| `GET /api/runs/{id}?logsFrom=N` | A run's status, the log text after character `N`, and optional `result` and `report` JSON strings once finished |
| `GET /api/guide` | The job guide |

For both test and deploy, send `{"source":"..."}` for a job. For a widget, send `Run.cs` in `source` and only `{"Widget.razor":"..."}` in `pages`. For an app, send the contents of `Run.cs` in `source` and every page keyed by filename in `pages`, for example `{"source":"...","pages":{"Home.razor":"@page \"/\"\n<h1>Report</h1>"}}`. MCP tools `test_job` and `deploy_job` take the same fields plus `name`. Never send the database.

To update existing code over MCP, call `get_job_source` with the name from `list_jobs`. It returns the deployed version by default, including `source`, `pages`, `kind`, `version`, `isDeployed` and `draftVersion`. If a draft exists, read it with `version: "draft"` before editing. Use `version: "latest"` for the draft when present or the deployment otherwise. Pass the edited files to `test_job` under the same name. To guard against concurrent edits, send the latest `revision` as `expectedRevision` with `test_job` or the HTTP test request. If the revision changed, read the latest files, merge and retry. This check is optional for older clients. The read operation excludes stored settings, run outputs and database contents. Anyone with an access token can read the code, so keep secrets out of source files.

Errors come back as problem details where `title` says what's wrong and `detail` what to do.

`/mcp` is a Streamable HTTP MCP server with the tools `get_job_guide`, `list_jobs`, `get_job_source`, `test_job`, `get_run`, `deploy_job`, `run_job`, `start_app` and `stop_app`. `test_job` waits up to 50 seconds for the test and returns its log. Use `get_run` to follow a longer test.

In an MCP client that supports Streamable HTTP, use the host URL followed by `/mcp` and configure the bearer token in the client’s secret settings. The client must be able to reach the host. Start with `get_job_guide` to see examples for that host.

## Hosting for your team

The default development profile binds to `127.0.0.1`. Verk has no dashboard accounts. If you share a host, keep it on loopback and use an authenticating reverse proxy on the same machine.

- **Dashboard (`/`):** behind your SSO, for example nginx with `auth_request` and oauth2-proxy. Without it, anyone who can reach the address can upload and run code with your credentials.
- **`/api/` and `/mcp`:** without SSO. They're protected by access tokens, and the `verk` command and MCP clients can't do a browser sign-in.
- **`/nuget/`:** without SSO. It serves only `Verk.Client` and `Verk.Cli`, read-only, to anyone.
- **Live apps** have their own loopback ports on the Docker host. The `/apps/{name}` dashboard link redirects the browser. To share an app, configure its own proxy with authentication and update the upstream when its port changes.

```nginx
server {
    listen 443 ssl;
    server_name verk.example.com;

    location / {
        # Replace this deny rule with your authentication policy.
        deny all;
        proxy_pass http://127.0.0.1:5080;
        proxy_set_header X-Forwarded-Host $host;
        proxy_set_header X-Forwarded-Proto $scheme;
    }

    location ~ ^/(api|mcp|nuget)(/|$) {
        proxy_pass http://127.0.0.1:5080;
        proxy_set_header X-Forwarded-Host $host;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_buffering off;
    }
}
```

Verk trusts `X-Forwarded-Host` and `X-Forwarded-Proto` from loopback, so the links it writes (in the API, the guide and **Get started**) use the public address. Leave the `Host` header as nginx sends it (`127.0.0.1:5080`), or add your public name to `AllowedHosts`.

## Database and migrations

Verk uses EF Core with SQLite. The host applies pending migrations at startup, so a normal `dotnet run` keeps the database up to date. `dotnet-ef` is installed as a local tool; run `dotnet tool restore` once after cloning.

After changing an entity, add a migration:

```bash
dotnet ef migrations add <Name> --project Verk.Host
```

To check that the model and the migrations agree:

```bash
dotnet ef migrations has-pending-model-changes --project Verk.Host
```

## How a job run works

1. A test, **Run now** or the schedule adds the run to an in-memory queue. Runs execute one at a time. The scheduler checks every 15 seconds. It skips a job whose previous run hasn't finished, and doesn't catch up on runs missed while the host was down.
2. The host writes the version's code to `run.cs`, a `nuget.config` and the `Verk.Client` package into a temporary workspace (`WorkPath/<run id>/work`). The `nuget.config` maps `Verk.*` to that local package only, so a package with the same name on nuget.org can't be pulled in instead. Other packages come from nuget.org.
3. The job starts in a new container: `dotnet run --file /work/run.cs`. The container has no Linux capabilities, runs as a non-root user and has limits on memory, CPU and processes. Only the run's workspace is mounted.
4. The job's credentials and variables, and the mail server if the job sends email, reach the container through its standard input. They aren't written to disk or passed as environment variables.
5. Log lines are saved to the database about once a second, so the run page and `verk run` show them while the job runs. Logs are capped at 1,000,000 characters.
6. The job's current state reaches the container with the credentials and variables. When the container exits, Verk saves the result and report (up to 5 MB each) and the state the job set (up to 1 MB) in the database, then deletes the workspace. Only successful runs outside tests update the job's state and published report.

Verk stores app source files and saved app databases in `data/kvarn.db`. The master key lives separately. A [live app](#apps-with-custom-pages) keeps its temporary workspace for the life of its server.

On shutdown, Verk marks unfinished jobs **Interrupted** and stops the running apps. After a crash it cleans up containers and networks for its unfinished runs and tries to recover each deployed app's database from its workspace. Changes since the last save can be lost if the temporary workspace is gone. Stop apps before backing up `kvarn.db` to include their latest changes.

## Configuration

These settings go in the `Verk` section of `appsettings.json`, or in environment variables such as `Verk__RunTimeout=00:00:30`.

| Setting | Default | Meaning |
|---|---|---|
| `DataPath` | `../data` | Where `kvarn.db` lives. Relative paths start from `Verk.Host/`. |
| `WorkPath` | system temp folder + `/verk` | Temporary workspaces for active jobs and apps. Docker must be able to mount it |
| `MasterKeyPath` | `~/.config/verk/master.key` | The key that encrypts credential values; keep it outside `DataPath` |
| `TimeZone` | the server's | The time zone schedules run in, such as `Europe/Stockholm` |
| `DashboardOrigin` | `http://127.0.0.1:5080` | The dashboard origin allowed to embed app home pages and widgets. Compose uses `https://localhost:8443`. Set `Verk__DashboardOrigin` to match the dashboard's scheme, host and port. Other origins see an app shortcut on My desk. |
| `RunTimeout` | `00:05:00` | Time limit for a job run or app startup, starting once the worker image is ready. Live apps keep serving requests after startup |
| `WorkerMemory` | `1g` | Docker `--memory` |
| `WorkerCpus` | `2` | Docker `--cpus` |

## Good to know

- **Containers have internet access.** A job or app can read every credential its code names. Anyone who can reach the dashboard or holds a token can upload code, so use scoped, read-only credentials whenever possible.
- **The packages are built with the host.** `dotnet build` and `dotnet publish` of `Verk.Host` pack `Verk.Client` and `Verk.Cli` into `artifacts/packages` and copy them next to the host. Bump `<Version>` in a project when you change it, or machines that already have that version keep their cached copy. Run containers always restore it fresh.
- **The worker image rebuilds itself** when `Verk.Host/Features/Runs/Worker.Dockerfile` changes; its tag includes a hash of the file.
- **To start over**, stop the host and delete `data/kvarn.db`. This removes jobs, apps, their saved databases, runs, credentials, variables and tokens. The host recreates the database on the next start.

## Troubleshooting

| Symptom | Fix |
|---|---|
| An app shows **Save failed** | Keep the workspace. Check the run log and repair the database at `WorkPath/<run id>/out/database.db` before retrying **Start** or **Stop**. Verk keeps the last saved copy until recovery succeeds. |
| A run shows **Cleanup failed** | Check Docker and restart Verk. The host retries removing the worker and its network before restoring apps. |
| A run fails right away with a Docker error | Start Docker. Check that `docker ps` works in your terminal. |
| A run fails with `The Verk.Client package is missing` | Build the host with `dotnet build` or `dotnet publish`, which packs the client. |
| **Run now** is greyed out | Read the hint under the job name: the job isn't deployed yet, or a credential or variable has no value. |
| An app fails its startup test | Check the log. Make sure `Home.razor` has `@page "/"`, the app maps `App`, and `await app.RunAsync()` uses Verk's port binding. |
| An app was running but its URL no longer works | Check `verk jobs`. Use the dashboard's **Open app** link on the Docker host to get the current loopback URL. |
| **Deploy** is greyed out, or `verk deploy` says to test first | Deploy needs a successful test run of exactly that code. Test it again after any change. |
| `... wasn't found in the job's code when it was uploaded` | Write the name as text in the call, `job.Credential("name")`, and test the updated job with the CLI or MCP. |
| `isn't a valid cron expression` | The `// verk: schedule` line needs five fields, like `0 8 * * 1-5`. |
| `verk` says `A valid access token is required` | The token was revoked or mistyped. Make a new one on **Tokens** and run `verk login` again. |
| `dotnet tool install` says `NuGet requires HTTPS sources` | The host is on plain http. Download the package from **Get started** and install from its folder, or use the HTTPS dev setup. |
| The browser or `dotnet` doesn't trust https://localhost:8443 | Run `dotnet dev-certs https --trust`, export the certificate again, and restart the proxy. |
| GitHub returns 401 | The token is wrong or has expired. Replace it on the **Credentials** page. |
| The host won't start: `The master key ... is missing` | Restore the key file, or set `Verk__MasterKeyPath` to where it is. If it's lost for good, delete `data/kvarn.db` (variables go too) or remove the stored credentials, then enter them again. |
| The host won't start: `the master key is not the one it was saved with` | `MasterKeyPath` points at a different key than the one the credentials were saved with. Point it at the original key. |
| The page has no styling | Start the host with `dotnet run --project Verk.Host`, which uses the Development profile. |
