using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

[PrimaryKey(nameof(RunId))]
public sealed record RunReport(string RunId, string Title, string Json);
