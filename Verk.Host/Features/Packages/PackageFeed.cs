using System.IO.Compression;
using System.Xml.Linq;

namespace Verk.Host.Features.Packages;

public sealed class PackageFeed
{
    public const string ClientPackageId = "Verk.Client";

    public const string CliPackageId = "Verk.Cli";


    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "packages");

    private readonly Lazy<IReadOnlyList<Package>> packages = new(Load);

    public IReadOnlyList<Package> All => packages.Value;

    public IReadOnlyList<string> Versions(string id) =>
        All.Where(package => package.LowerId == id.ToLowerInvariant()).Select(package => package.LowerVersion).ToList();

    public Package? Latest(string id) =>
        All.Where(package => package.LowerId == id.ToLowerInvariant()).MaxBy(package => System.Version.TryParse(package.Version, out var number) ? number : new System.Version());

    public Package? Find(string id, string version) =>
        All.FirstOrDefault(package => package.LowerId == id.ToLowerInvariant() && package.LowerVersion == version.ToLowerInvariant());

    public IReadOnlyList<Package> Client =>
        All.Where(package => package.Id.Equals(ClientPackageId, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } client
            ? client
            : throw new InvalidOperationException($"The {ClientPackageId} package is missing from {Folder}. Build the host with 'dotnet build' so it packs the client.");

    private static IReadOnlyList<Package> Load() =>
        Directory.Exists(Folder)
            ? Directory.EnumerateFiles(Folder, "*.nupkg").Select(Read).ToList()
            : [];

    private static Package Read(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var nuspec = zip.Entries.Single(entry => !entry.FullName.Contains('/') && entry.Name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));

        using var stream = nuspec.Open();
        var metadata = XDocument.Load(stream).Root!.Elements().Single(element => element.Name.LocalName == "metadata");
        string Value(string name) => metadata.Elements().Single(element => element.Name.LocalName == name).Value;

        return new Package(Value("id"), Value("version"), path);
    }
}

public sealed record Package(string Id, string Version, string Path)
{
    public string LowerId => Id.ToLowerInvariant();

    public string LowerVersion => Version.ToLowerInvariant();

    public string FileName => $"{LowerId}.{LowerVersion}.nupkg";
}
