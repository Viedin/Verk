using Verk.Host.Features.Apps;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Packages;

namespace Verk.Host.Features.Runs;

public sealed class RunWorkspace : IDisposable
{
    public const string EntryFile = "run.cs";

    private const long MaxResultBytes = 5 * 1024 * 1024;

    private const long MaxStateBytes = 1024 * 1024;

    private const int MaxDatabaseBytes = 32 * 1024 * 1024;

    private const string PackagesFolder = "packages";

    private const UnixFileMode WritableByAll =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    private const string NuGetConfig = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="verk" value="{PackagesFolder}" />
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

    private RunWorkspace(string root) => Root = root;

    public string Root { get; }

    public string Work => Path.Combine(Root, "work");

    public bool UsesLegacyClient { get; private set; }

    public bool UsesProject { get; private set; }

    public string Output => Path.Combine(Root, "out");

    private string ResultFile => Path.Combine(Output, "result.json");

    private string StateFile => Path.Combine(Output, "state.json");

    private string DatabaseFile => Path.Combine(Output, "database.db");

    private bool hadDatabase;

    public static RunWorkspace Create(string workPath, string runId)
    {
        var workspace = new RunWorkspace(Path.Combine(workPath, runId));
        Directory.CreateDirectory(workspace.Work);
        Directory.CreateDirectory(workspace.Output);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(workspace.Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            // The job runs as a different user than the host and writes its result here.
            File.SetUnixFileMode(workspace.Output, WritableByAll);
        }

        return workspace;
    }

    public static RunWorkspace Existing(string workPath, string runId, bool hadDatabase = false) =>
        new(Path.Combine(workPath, runId)) { hadDatabase = hadDatabase };

    public void Stage(JobVersion version, IEnumerable<Package> packages)
    {
        UsesLegacyClient = JobSource.UsesLegacyClient(version.Source);
        if (UsesLegacyClient)
        {
            var client = new Package("Kvarn.Client", "1.7.0", Path.Combine(AppContext.BaseDirectory, "legacy", "Kvarn.Client.1.7.0.nupkg"));
            if (!File.Exists(client.Path))
            {
                throw new InvalidOperationException("This version needs Kvarn.Client. Restore the legacy package or test and deploy a new version using Verk.Client.");
            }
            packages = [client];
        }

        UsesProject = version.IsApp || version.IsWidget;
        if (UsesProject)
        {
            AppProject.Stage(Work, version, UsesLegacyClient);
        }
        else
        {
            File.WriteAllText(Path.Combine(Work, EntryFile), version.Source);
        }

        File.WriteAllText(Path.Combine(Work, "nuget.config"), NuGetConfig);

        var feed = Directory.CreateDirectory(Path.Combine(Work, PackagesFolder));

        foreach (var package in packages)
        {
            File.Copy(package.Path, Path.Combine(feed.FullName, package.FileName));
        }
    }

    public void StageDatabase(byte[]? database)
    {
        if (database is not null)
        {
            hadDatabase = true;
            File.WriteAllBytes(DatabaseFile, database);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(DatabaseFile, UnixFileMode.UserRead | UnixFileMode.UserWrite |
                    UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
            }
        }
    }

    public byte[]? ReadDatabase()
    {
        var file = OutputFile(DatabaseFile, "database", MaxDatabaseBytes);
        if (file is null && !hadDatabase)
        {
            return null;
        }

        if (file is null || file.Length < 100)
        {
            throw new InvalidOperationException("The app database is missing or incomplete. Create a SQLite database at job.DatabasePath.");
        }

        if (new FileInfo(DatabaseFile + "-wal") is { Exists: true, Length: > 0 } ||
            new FileInfo(DatabaseFile + "-journal") is { Exists: true, Length: > 0 })
        {
            throw new InvalidOperationException("The app database still has a journal. Commit transactions and close SQLite with Pooling=False before the server stops.");
        }

        var content = File.ReadAllBytes(file.FullName);
        return content.AsSpan().StartsWith("SQLite format 3\0"u8)
            ? content
            : throw new InvalidOperationException("The app database must be a SQLite file.");
    }

    public string? ReadResult() => ReadOutput(ResultFile, "result", MaxResultBytes);

    public string? ReadReport() =>
        OutputFile(Path.Combine(Output, "report.json"), "report", MaxResultBytes) is { } file
            ? File.ReadAllText(file.FullName)
            : null;

    public string? ReadState() => ReadOutput(StateFile, "state", MaxStateBytes);

    private static string? ReadOutput(string path, string noun, long maxBytes)
    {
        var file = OutputFile(path, noun, maxBytes);
        return file is { Length: > 0 } ? File.ReadAllText(file.FullName) : null;
    }

    private static FileInfo? OutputFile(string path, string noun, long maxBytes)
    {
        var file = new FileInfo(path);

        if (file.LinkTarget is not null)
        {
            throw new InvalidOperationException($"The {noun} must be a regular file.");
        }

        if (!file.Exists)
        {
            return null;
        }

        return file.Length <= maxBytes
            ? file
            : throw new InvalidOperationException($"The {noun} is larger than {maxBytes / 1024 / 1024} MB.");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
