using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

[PrimaryKey(nameof(BrowserId), nameof(DeskId), nameof(JobId))]
public sealed record DashboardPin(string BrowserId, string DeskId, string JobId)
{
    public int Position { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public int Column { get; set; }

    public int Row { get; set; }
}

public sealed record DashboardTile(
    string JobId, int Width = 0, int Height = 0, bool Removed = false, int Column = 0, int Row = 0)
{
    public const int MaxRows = 7;
    public const int MaxRow = 1000;

    public static int RowsFor(int height)
    {
        const double row = 130, gap = 14;
        var rows = Math.Round((height + gap) / (row + gap), MidpointRounding.AwayFromZero);
        return Math.Clamp((int)rows, 1, MaxRows);
    }
}
