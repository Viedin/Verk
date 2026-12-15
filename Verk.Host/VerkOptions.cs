namespace Verk.Host;

public sealed class VerkOptions
{
    public const string Section = "Verk";

    public string DataPath { get; set; } = "../data";

    public string WorkPath { get; set; } = Path.Combine(Path.GetTempPath(), "verk");

    public string MasterKeyPath { get; set; } = DefaultMasterKey();

    private static string DefaultMasterKey()
    {
        var config = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var key = Path.Combine(config, "verk", "master.key");
        var previous = Path.Combine(config, "kvarn", "master.key");
        return !File.Exists(key) && File.Exists(previous) ? previous : key;
    }

    public string? TimeZone { get; set; }

    public Uri DashboardOrigin { get; set; } = new("http://127.0.0.1:5080");

    public TimeSpan RunTimeout { get; set; } = TimeSpan.FromMinutes(5);

    public string WorkerMemory { get; set; } = "1g";

    public string WorkerCpus { get; set; } = "2";

    public bool CanEmbedApps(string baseUri) =>
        new Uri(baseUri).GetLeftPart(UriPartial.Authority) == DashboardOrigin.GetLeftPart(UriPartial.Authority);

    public void ResolvePathsAgainst(string root)
    {
        DataPath = Path.GetFullPath(DataPath, root);
        WorkPath = Path.GetFullPath(WorkPath, root);
        MasterKeyPath = Path.GetFullPath(MasterKeyPath, root);
    }
}
