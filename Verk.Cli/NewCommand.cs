using Verk.Host;

namespace Verk.Cli;

public static class NewCommand
{
    private const string Template = """
        #:package Verk.Client@1.*

        using Verk.Client;

        var job = await Job.StartAsync();

        Console.WriteLine($"Hello from run {job.RunId}");

        await job.SetResultAsync(new { Message = "Hello from Verk", At = DateTimeOffset.UtcNow });

        """;

    private const string WidgetTemplate = """
        #:package Verk.Client@1.*
        // verk: schedule 0 8 * * *

        using Verk.Client;

        var job = await Job.StartAsync();
        var summary = new Summary(64, DateTimeOffset.UtcNow);
        var html = await Widget.RenderAsync(summary);
        await job.Widget("Daily orders", html).PublishAsync();

        public sealed record Summary(int Orders, DateTimeOffset Updated);

        """;

    private const string Widget = """
        <style>
            body { background: #e7f4ed; color: #173c34; padding: 1.5rem; }
            h1 { margin: 0; font-size: 1rem; }
            strong { display: block; font-size: 4rem; letter-spacing: -.05em; }
        </style>

        <h1>Daily orders</h1>
        <strong>@Model.Orders</strong>
        <small>Updated @Model.Updated.ToString("MMM d, HH:mm 'UTC'")</small>

        @code {
            [Parameter, EditorRequired]
            public Summary Model { get; set; } = null!;
        }

        """;

    private const string AppTemplate = """
        #:package Verk.Client@1.*
        #:package Microsoft.Data.Sqlite@11.0.1

        using Verk.Client;
        using Microsoft.Data.Sqlite;

        var job = await Job.StartAsync();
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton(job);
        builder.Services.AddSingleton<Counter>();
        builder.Services.AddRazorComponents();

        var app = builder.Build();
        app.UseAntiforgery();
        app.MapRazorComponents<App>();
        await app.RunAsync();

        public sealed class Counter
        {
            private readonly string connectionString;

            public Counter(Job job)
            {
                connectionString = new SqliteConnectionStringBuilder { DataSource = job.DatabasePath, Pooling = false }.ToString();
                Execute("CREATE TABLE IF NOT EXISTS Counter (Id INTEGER PRIMARY KEY, Value INTEGER NOT NULL)");
                Execute("INSERT OR IGNORE INTO Counter VALUES (1, 0)");
            }

            public long Value => (long)Execute("SELECT Value FROM Counter WHERE Id = 1")!;

            public void Increment() => Execute("UPDATE Counter SET Value = Value + 1 WHERE Id = 1");

            private object? Execute(string sql)
            {
                using var connection = new SqliteConnection(connectionString);
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                return command.ExecuteScalar();
            }
        }

        """;

    private const string Home = """
        @page "/"
        <PageTitle>Verk counter</PageTitle>

        <main>
            <h1>Shared counter</h1>
            <Widget />
            <p>Everyone sees the same count. SQLite keeps it across restarts.</p>
        </main>

        """;

    private const string AppWidget = """
        @page "/widget"
        @inject Counter Clicks
        @inject NavigationManager Navigation

        <style>
            body { margin: 0; background: #eff7f3; color: #173c34; font: 1rem/1.5 system-ui, sans-serif; }
            main { max-width: 32rem; margin: 10vh auto; padding: 2rem; }
            h1 { margin: 0; font-size: 1.5rem; }
            section { padding: 1rem; text-align: center; }
            output { display: block; font-size: 4rem; font-weight: 700; }
            button { background: #17614d; color: white; border: 0; border-radius: .5rem; padding: .75rem 1.5rem; font: inherit; cursor: pointer; }
        </style>

        <section>
            <output aria-label="Count">@Clicks.Value</output>
            <EditForm Model="Clicks" FormName="counter" OnSubmit="Increment">
                <button type="submit">Add one</button>
            </EditForm>
        </section>

        @code {
            private void Increment()
            {
                Clicks.Increment();
                Navigation.NavigateTo(Navigation.Uri, forceLoad: true);
            }
        }

        """;

    private const string FullGuideHeading = "# Writing a Verk job";

    public static async Task<int> RunAsync(string name, bool app = false, bool widget = false)
    {
        if (!KeyName.IsValid(name))
        {
            throw new CliException($"'{name}' can't be a job, widget or app name. {KeyName.Rule}");
        }

        var config = CliConfig.Load();
        var folder = Environment.CurrentDirectory;
        var file = JobFile.FileName(name);

        if (Path.Exists(file) || JobFile.IsProject(Path.GetFileNameWithoutExtension(file)) || ((app || widget) && Path.Exists(name)))
        {
            throw new CliException($"{(Path.Exists(file) ? file : name)} already exists.");
        }

        List<string> created = [];
        if (widget)
        {
            Directory.CreateDirectory(name);
            await CreateIfMissing(folder, Path.Combine(name, JobFile.ProjectEntry), WidgetTemplate, created);
            await CreateIfMissing(folder, Path.Combine(name, JobFile.WidgetPage), Widget, created);
        }
        else if (app)
        {
            Directory.CreateDirectory(Path.Combine(name, JobFile.PagesFolder));
            await CreateIfMissing(folder, Path.Combine(name, JobFile.ProjectEntry), AppTemplate, created);
            await CreateIfMissing(folder, Path.Combine(name, JobFile.PagesFolder, JobFile.HomePage), Home, created);
            await CreateIfMissing(folder, Path.Combine(name, JobFile.PagesFolder, JobFile.WidgetPage), AppWidget, created);
        }
        else
        {
            await CreateIfMissing(folder, file, Template, created);
        }

        await CreateIfMissing(folder, "nuget.config", NuGetConfig(config.Url), created);
        await WriteAgentsFile(folder, config.Url, created);
        await CreateIfMissing(folder, "CLAUDE.md", "@AGENTS.md\n", created);

        var target = app || widget ? name : file;
        Console.WriteLine($"""
            Created {string.Join(", ", created)}.

            Next:
              verk run {target}       test it on Verk and see the log
              verk deploy {target}    make it live once a test passes
            """);
        return 0;
    }

    private static async Task WriteAgentsFile(string folder, string url, List<string> created)
    {
        var path = Path.Combine(folder, "AGENTS.md");

        if (File.Exists(path) && File.ResolveLinkTarget(path, false) is null && (await File.ReadAllTextAsync(path)).StartsWith(FullGuideHeading, StringComparison.Ordinal))
        {
            await File.WriteAllTextAsync(path, AgentsFile(url));
            created.Add("AGENTS.md (now points to 'verk guide')");
            return;
        }

        await CreateIfMissing(folder, "AGENTS.md", AgentsFile(url), created);
    }

    private static string AgentsFile(string url) => $"""
        # Verk jobs, widgets and apps

        This Verk workspace holds jobs (`<name>.cs`), widgets (`<name>/Run.cs` and `<name>/Widget.razor`) and apps (`<name>/Run.cs` and `<name>/Pages/*.razor`) for {url}.

        Before you write or change a job, widget or app, run `verk guide` and follow what it prints. It covers the templates, packages, APIs, schedules, state, credentials, variables, testing and deployment. Read the current guide at the start of each task.

        Without a terminal, read {url}/AGENTS.md instead.

        """;

    private static async Task CreateIfMissing(string folder, string fileName, string content, List<string> created)
    {
        var path = Path.Combine(folder, fileName);

        if (!Path.Exists(path))
        {
            await File.WriteAllTextAsync(path, content);
            created.Add(fileName);
        }
    }

    private static string NuGetConfig(string url) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="verk" value="{url}/nuget/v3/index.json"{(url.StartsWith("http:", StringComparison.OrdinalIgnoreCase) ? " allowInsecureConnections=\"true\"" : "")} />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
          </packageSources>
          <packageSourceMapping>
            <packageSource key="verk">
              <package pattern="Verk.*" />
              <package pattern="Kvarn.*" />
            </packageSource>
            <packageSource key="nuget.org">
              <package pattern="*" />
            </packageSource>
          </packageSourceMapping>
        </configuration>

        """;
}
