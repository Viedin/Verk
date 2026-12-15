namespace Verk.Host.Features.Jobs;

public sealed class JobGuide
{
    public const string FileName = "AGENTS.md";

    private const string HostPlaceholder = "{host}";

    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "JobGuide.md");

    private readonly Lazy<string> text = new(() => File.ReadAllText(FilePath));

    public string For(HttpRequest request) => text.Value.Replace(HostPlaceholder, ApiLinks.To(request, "").TrimEnd('/'));
}
