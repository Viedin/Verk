using Verk.Api;
using Verk.Host;

namespace Verk.Cli;

public sealed record JobFile(string Entry, string Name, string? Pages, bool IsWidget = false)
{
    public const string ProjectEntry = "Run.cs";
    public const string PagesFolder = "Pages";
    public const string WidgetPage = "Widget.razor";
    public const string HomePage = "Home.razor";
    private const string Extension = ".cs";

    public static JobFile From(string[] args)
    {
        string? job = null;
        string? name = null;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--name" when index + 1 < args.Length:
                    name = args[++index];
                    break;
                case var value when !value.StartsWith('-') && job is null:
                    job = value;
                    break;
                default:
                    throw new CliException($"Unexpected argument '{args[index]}'. Run 'verk help' for usage.");
            }
        }

        var entry = job is null ? OnlyJobHere() : Find(job);
        var folder = Path.GetDirectoryName(entry)!;
        var project = Path.GetFileName(entry).Equals(ProjectEntry, StringComparison.OrdinalIgnoreCase) && IsProject(folder);
        var widget = project && File.Exists(Path.Combine(folder, WidgetPage));
        if (widget && Directory.Exists(Path.Combine(folder, PagesFolder)))
        {
            throw new CliException("Use Widget.razor beside Run.cs for a snapshot or Pages/ for a live app. Remove the other one.");
        }
        name ??= project ? Path.GetFileName(folder) : Path.GetFileNameWithoutExtension(entry);

        return KeyName.IsValid(name)
            ? new JobFile(entry, name, project && !widget ? Path.Combine(folder, PagesFolder) : null, widget)
            : throw new CliException($"'{name}' can't be a job name. {KeyName.Rule} Rename the file or folder, or pass --name <name>.");
    }

    public static string FileName(string name) =>
        name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;

    public JobSourceRequest Read()
    {
        RejectLink(Entry);
        if (IsWidget)
        {
            var folder = Path.GetDirectoryName(Entry)!;
            RejectLink(folder);
            var file = Path.Combine(folder, WidgetPage);
            RejectLink(file);
            if (new FileInfo(file).Length > JobSourceRequest.MaxPageBytes)
            {
                throw new CliException($"Limit {WidgetPage} to {JobSourceRequest.MaxPageBytes / 1024} KB.");
            }

            return new JobSourceRequest(File.ReadAllText(Entry), new() { [WidgetPage] = File.ReadAllText(file) });
        }

        if (Pages is null)
        {
            return new JobSourceRequest(File.ReadAllText(Entry));
        }

        RejectLink(Path.GetDirectoryName(Entry)!);
        RejectLink(Pages);
        Dictionary<string, string> pages = [];
        long bytes = 0;
        foreach (var file in new DirectoryInfo(Pages).EnumerateFiles("*.razor"))
        {
            RejectLink(file.FullName);
            bytes += file.Length;
            if (pages.Count >= JobSourceRequest.MaxPages || bytes > JobSourceRequest.MaxPageBytes)
            {
                throw new CliException($"An app can have up to {JobSourceRequest.MaxPages} pages totaling {JobSourceRequest.MaxPageBytes / 1024} KB.");
            }

            pages.Add(file.Name, File.ReadAllText(file.FullName));
        }

        return pages.ContainsKey(HomePage)
            ? new JobSourceRequest(File.ReadAllText(Entry), pages)
            : throw new CliException($"Add {Path.Combine(Pages, HomePage)} to your app.");
    }

    private static void RejectLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new CliException($"Verk can't upload a symbolic link. Replace {path} with a regular file or folder.");
        }
    }

    private static string Find(string job)
    {
        var path = Path.GetFullPath(FileName(job));
        if (IsProject(job))
        {
            if (File.Exists(path) && !Path.EndsInDirectorySeparator(job))
            {
                throw new CliException($"Both jobs exist. Pass '{path}' or '{job}/' to choose one.");
            }

            return Path.GetFullPath(Path.Combine(job, ProjectEntry));
        }

        if (Directory.Exists(job) && !File.Exists(path))
        {
            throw new CliException($"Include {ProjectEntry} and either {WidgetPage} for a widget or {PagesFolder}/{HomePage} for an app.");
        }

        return File.Exists(path)
            ? path
            : throw new CliException($"There is no job '{job}'. {JobsHere()}");
    }

    public static bool IsProject(string folder) =>
        File.Exists(Path.Combine(folder, ProjectEntry)) &&
        (File.Exists(Path.Combine(folder, WidgetPage)) || Directory.Exists(Path.Combine(folder, PagesFolder)));

    private static string OnlyJobHere() => JobsIn(Environment.CurrentDirectory) switch
    {
        [var only] => only,
        [] => throw new CliException("There's no job here. Create one with 'verk new <name>', or pass the job, like 'verk run invoice-sync'."),
        _ => throw new CliException($"Say which job, like 'verk run <name>'. {JobsHere()}"),
    };

    private static string JobsHere() => JobsIn(Environment.CurrentDirectory) switch
    {
        [] => "There are no jobs in this folder.",
        var jobs => $"Jobs in this folder: {string.Join(", ", jobs.Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path)))}.",
    };

    private static string[] JobsIn(string folder) =>
        IsProject(folder) ? [Path.Combine(folder, ProjectEntry)] :
        [.. Directory.EnumerateFiles(folder, "*" + Extension)
            .Concat(Directory.EnumerateDirectories(folder).Where(IsProject).Select(app => Path.Combine(app, ProjectEntry)))
            .Order(StringComparer.OrdinalIgnoreCase)];
}
