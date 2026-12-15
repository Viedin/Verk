# <img src="Verk.Host/wwwroot/verk.svg" width="36" alt=""> Verk

**Run C# jobs, Razor widgets, and small web apps on your own machine.** Verk gives you a dashboard for testing, scheduling, and deploying them. Each program runs in its own Docker container.

Start with [a single C# file](#publish-your-first-report) or build a dashboard of your own. In this example, **My desk** brings together five scheduled Razor widgets and a live coffee counter that saves each cup in SQLite.

![My desk with Stockholm weather, today’s agenda, an interactive coffee counter, site traffic, time tracking, and service health](docs/my-desk.png)

## What can you build?

| Start with | Files you write | Example |
| --- | --- | --- |
| [Job](docs/guide.md#writing-a-job) | `WeeklyOrders.cs` | Send a Monday digest or publish a report when a task finishes. |
| [Widget](docs/guide.md#razor-widgets) | `Run.cs` and `Widget.razor` | Refresh a status tile every 15 minutes. The worker exits after rendering it. |
| [App](docs/guide.md#apps-with-custom-pages) | `Run.cs` and `Pages/*.razor` | Run an internal tool with forms and its own SQLite database. |

Verk keeps drafts separate from deployed versions and checks that the exact source passed a test before deployment. Open **Library** to preview apps and widgets and pin them to **My desk**. In **Runs**, select a day and filter by **Issues** to investigate failures.

<p align="center">
  <a href="docs/library.png"><img src="docs/library.png" width="49%" alt="Library showing a running app and the next refresh time for each widget"></a>
  <a href="docs/run-history.png"><img src="docs/run-history.png" width="49%" alt="Seven days of sample run history filtered to three failed runs on Monday"></a>
</p>

## Quick start

Install the **.NET 11 SDK** specified in [global.json](global.json) and start **Docker** with Linux containers enabled.

```sh
git clone https://github.com/Viedin/Verk.git
cd Verk
dotnet run --project Verk.Host
```

Open [the dashboard](http://127.0.0.1:5080). The first test builds the worker image, so it takes longer than subsequent runs.

> [!IMPORTANT]
> Keep the dashboard on loopback. It has no built-in sign-in, and anyone with access can run code that uses stored credentials. Tests can also call external services. Read the [hosting guide](docs/guide.md#hosting-for-your-team) before sharing access.

### Publish your first report

Open [Jobs → New job](http://127.0.0.1:5080/jobs/new), name the job `WeeklyOrders`, and paste this code. It uses sample data and needs no credentials.

```csharp
#:package Verk.Client@1.*

using Verk.Client;

var job = await Job.StartAsync();
(string Day, double Orders)[] week = [
    ("Mon", 18), ("Tue", 32), ("Wed", 24), ("Thu", 46),
    ("Fri", 39), ("Sat", 58), ("Sun", 42)
];

await job.Report("Weekly orders")
    .Metric("Total orders", week.Sum(d => d.Orders))
    .Metric("Daily average", week.Average(d => d.Orders))
    .Metric("Best day", week.MaxBy(d => d.Orders).Day)
    .Chart("Orders per day", week)
    .PublishAsync();
```

1. Choose **Upload draft**, then **Test run**. Check the report preview.
2. Return to the job, choose **Deploy**, then **Run now**.
3. Open [the published report](http://127.0.0.1:5080/reports/WeeklyOrders). Each successful run updates that URL and keeps the previous edition.

![Verk showing the weekly orders report with 259 orders, a daily average of 37, and a chart peaking on Saturday](docs/weekly-orders.png)

To schedule a job for Mondays at 08:00 in the host’s time zone, add `// verk: schedule 0 8 * * 1` below the package line before uploading. The schedule starts after deployment.

## Work from the terminal

The host build produces the CLI package locally. In a second terminal at the repository root, install it and sign in with a token from **Settings → Access tokens**.

```sh
dotnet tool install --global Verk.Cli --source ./artifacts/packages
verk login http://127.0.0.1:5080
```

Create a workspace outside the checkout and try the generated SQLite counter.

```sh
mkdir ../verk-workspace
cd ../verk-workspace
verk new SharedCounter --app
dotnet build SharedCounter/Run.cs
verk run SharedCounter
```

`dotnet build` checks the C# and Razor files locally. `verk run` tests the app in a temporary container. Once the test passes, run `verk deploy SharedCounter` to start the server and open it from **Library**.

## Documentation

- [User guide](docs/guide.md) covers schedules, reports, widgets, apps, and the C# client.
- [HTTP API and MCP](docs/guide.md#access-tokens-the-api-and-mcp) explains how to work with Verk from other tools.
- [Configuration](docs/guide.md#configuration) covers storage, time zones, and worker limits. [Back up the master key](docs/guide.md#the-master-key) separately from the database.
- [Development guide](dev/README.md) covers local builds, tests, and the HTTPS setup.

## Contributing

Issues and pull requests are welcome. For bugs, include the steps to reproduce, your .NET SDK version, and relevant logs with secrets removed. Run these checks from the repository root before submitting a change. The test suite runs without Docker.

```sh
dotnet build Verk.slnx
dotnet build dev/fixture/Example.cs
dotnet test Verk.slnx
```

### Project layout

[Verk.Host](Verk.Host) serves the dashboard, schedules work, and runs containers. [Verk.Client](Verk.Client) supplies the C# API and Razor build support. [Verk.Cli](Verk.Cli) talks to the host over HTTP. [Verk.Host.Tests](Verk.Host.Tests) exercises the host with temporary databases and simulated workers.

### Database and migrations

The host applies migrations on startup. If you change the data model, [add and verify an EF Core migration](docs/guide.md#database-and-migrations).

## License

Verk is available under the [MIT License](LICENSE). The bundled [Remix icons](Verk.Host/wwwroot/desk-icons.svg) retain their [own license](Verk.Host/wwwroot/remix-icon-license.txt).
