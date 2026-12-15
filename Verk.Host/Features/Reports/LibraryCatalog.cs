using Verk.Api;
using Verk.Client;
using Verk.Host.Features.Apps;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Runs;

namespace Verk.Host.Features.Reports;

public sealed record LibraryItem(JobSummary Job, AppInfo? App, PublicationStatus? Publication, ReportDocument? Preview)
{
    public ReportSummary? Report => Publication?.Report;
    public string Title => Report?.Title ?? Job.Id;
    public string ManageUrl => Job.ManageUrl;
    public string Url => Report is not null ? $"reports/{Uri.EscapeDataString(Job.Id)}"
        : App?.Url is not null ? $"apps/{Uri.EscapeDataString(Job.Id)}" : ManageUrl;

    public bool RefreshFailed => Publication?.LastRun is { IsFinished: true, Status: not RunStatus.Succeeded };
    public bool HasAppWidget => App?.Url is not null && Job.Deployed?.Pages?.ContainsKey("Widget.razor") == true;
}

public sealed record LibraryContents(IReadOnlyList<LibraryItem> Apps, IReadOnlyList<LibraryItem> Widgets);

public sealed class LibraryCatalog(JobStore jobs, AppManager apps, ReportStore reports)
{
    public LibraryContents Load(bool includePreviews)
    {
        var all = jobs.List();
        var programs = all.Where(job => job.IsApp)
            .Select(job => new LibraryItem(job, job.Deployed is null ? null : apps.Describe(job.Id), null, null))
            .ToArray();

        var published = reports.WidgetStatuses();
        var widgets = all.Where(job => job.Current.IsWidget)
            .Select(job => new LibraryItem(job, null, published.GetValueOrDefault(job.Id), null))
            .OrderBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (includePreviews)
        {
            var documents = reports.Previews(widgets.Select(item => item.Report?.Run.Id).OfType<string>().ToArray());
            widgets = widgets.Select(item => item.Report is { } report
                ? item with { Preview = documents.GetValueOrDefault(report.Run.Id) } : item).ToArray();
        }

        return new LibraryContents(programs, widgets);
    }
}
