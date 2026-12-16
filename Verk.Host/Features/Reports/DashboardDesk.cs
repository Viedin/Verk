using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

[PrimaryKey(nameof(BrowserId), nameof(Id))]
public sealed record DashboardDesk(string BrowserId, string Id, string Name)
{
    public const string Home = "0";
    public const int MaxNameLength = 32;

    public string Url => $"./?desk={Id}";
}
