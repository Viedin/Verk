namespace Verk.Host.Features.Jobs;

public sealed record JobSummary(string Id, JobVersion? Deployed, JobVersion? Draft)
{
    public JobVersion Latest => Draft ?? Deployed!;

    public JobVersion Current => Deployed ?? Latest;

    public bool IsApp => Current.IsApp;

    public string ManageUrl => ManagePath(Id, IsApp);

    public static string ManagePath(string id, bool isApp)
    {
        var name = Uri.EscapeDataString(id);
        if (isApp)
        {
            return $"apps/{name}/manage";
        }
        return id.Equals("new", StringComparison.OrdinalIgnoreCase) ? $"jobs/{name}/manage" : $"jobs/{name}";
    }

    public IReadOnlyList<string> Credentials => Keys(version => version.Inputs.Credentials);

    public IReadOnlyList<string> Variables => Keys(version => version.Inputs.Variables);

    public bool UsesEmail => Versions.Any(version => version.Inputs.UsesEmail);

    private IEnumerable<JobVersion> Versions => new[] { Deployed, Draft }.OfType<JobVersion>();

    private IReadOnlyList<string> Keys(Func<JobVersion, List<string>> select) =>
        Versions.SelectMany(select).Distinct().Order(StringComparer.Ordinal).ToList();
}
