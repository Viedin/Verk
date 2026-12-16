using Verk.Host.Features.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

public sealed partial class DashboardStore(IDbContextFactory<VerkDbContext> databases)
{
    private const string Cookie = "verk-dashboard";

    private static IQueryable<JobVersion> DeskVersions(VerkDbContext database)
    {
        var deployed = database.JobVersions.Where(version => version.DeployedAt != null)
            .GroupBy(version => version.JobId).Select(group => group.Max(version => version.Id));
        return database.JobVersions.Where(version => deployed.Contains(version.Id) &&
            (version.PagesJson != null || version.WidgetSource != null));
    }

    private static IQueryable<DashboardPin> OrderedPins(VerkDbContext database, string browser, string deskId)
    {
        var eligible = DeskVersions(database).Select(version => version.JobId);
        return database.DashboardPins.Where(pin => pin.BrowserId == browser && pin.DeskId == deskId && eligible.Contains(pin.JobId))
            .OrderBy(pin => pin.Position).ThenBy(pin => pin.JobId);
    }

    public string[] Order(HttpContext context, string deskId = DashboardDesk.Home)
    {
        if (BrowserId(context) is not { } browser)
        {
            return [];
        }

        using var database = databases.CreateDbContext();
        return OrderedPins(database, browser, deskId).Select(pin => pin.JobId).ToArray();
    }

    public DashboardTile[] Layout(HttpContext context, string deskId = DashboardDesk.Home)
    {
        if (BrowserId(context) is not { } browser)
        {
            return [];
        }

        using var database = databases.CreateDbContext();
        return OrderedPins(database, browser, deskId)
            .Select(pin => new DashboardTile(pin.JobId, pin.Width, pin.Height, false, pin.Column, pin.Row))
            .ToArray();
    }

    public bool SaveLayout(HttpContext context, IReadOnlyList<DashboardTile> layout, string deskId = DashboardDesk.Home)
    {
        if (layout is not { Count: > 0 } || BrowserId(context) is not { } browser)
        {
            return false;
        }

        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        var pins = OrderedPins(database, browser, deskId).ToDictionary(pin => pin.JobId);
        if (pins.Count != layout.Count)
        {
            return false;
        }

        var occupied = new HashSet<(int Column, int Row)>();
        var position = 0;
        foreach (var tile in layout)
        {
            if (tile?.JobId is not { } id || !KeyName.IsValid(id) ||
                tile.Width is not (0 or 3 or 4 or 6 or 8 or 9 or 12) ||
                tile.Height is < 0 or > DashboardTile.MaxRows ||
                !TryReserveCells(tile, occupied) ||
                !pins.Remove(id, out var pin))
            {
                return false;
            }

            if (tile.Removed)
            {
                database.DashboardPins.Remove(pin);
                continue;
            }

            pin.Position = position++;
            pin.Width = tile.Width;
            pin.Height = tile.Height;
            pin.Column = tile.Column;
            pin.Row = tile.Row;
        }

        database.SaveChanges();
        transaction.Commit();
        return true;
    }

    private static bool TryReserveCells(DashboardTile tile, HashSet<(int Column, int Row)> occupied)
    {
        if (tile is { Column: 0, Row: 0 })
        {
            return true;
        }

        var width = tile.Width == 0 ? 6 : tile.Width;
        if (tile.Row is < 1 or > DashboardTile.MaxRow || tile.Column < 1 || tile.Column > 12 - width + 1)
        {
            return false;
        }
        if (tile.Removed)
        {
            return true;
        }

        var height = Math.Max(1, tile.Height);
        for (var row = tile.Row; row < tile.Row + height; row++)
        {
            for (var column = tile.Column; column < tile.Column + width; column++)
            {
                if (!occupied.Add((column, row)))
                {
                    return false;
                }
            }
        }
        return true;
    }

    public void Swap(HttpContext context, string first, string second, string deskId = DashboardDesk.Home)
    {
        if (first == second || BrowserId(context) is not { } browser)
        {
            return;
        }

        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        var pins = OrderedPins(database, browser, deskId).ToList();
        var a = pins.FindIndex(pin => pin.JobId == first);
        var b = pins.FindIndex(pin => pin.JobId == second);
        if (a < 0 || b < 0)
        {
            return;
        }

        if (pins[a].Width == pins[b].Width && pins[a].Height == pins[b].Height)
        {
            (pins[a].Column, pins[b].Column) = (pins[b].Column, pins[a].Column);
            (pins[a].Row, pins[b].Row) = (pins[b].Row, pins[a].Row);
        }
        else
        {
            // Either tile could overlap another pin at its new position. Let the grid place both.
            pins[a].Column = pins[a].Row = 0;
            pins[b].Column = pins[b].Row = 0;
        }

        // Pins created before ordering was introduced all start at position zero.
        (pins[a], pins[b]) = (pins[b], pins[a]);
        for (var index = 0; index < pins.Count; index++)
        {
            pins[index].Position = index;
        }
        database.SaveChanges();
        transaction.Commit();
    }

    public string[] DeployedApps() => DeployedItems(apps: true);

    public string[] DeployedWidgets() => DeployedItems(apps: false);

    private string[] DeployedItems(bool apps)
    {
        using var database = databases.CreateDbContext();
        return DeskVersions(database).Where(version => (version.PagesJson != null) == apps)
            .Select(version => version.JobId).Order().ToArray();
    }

    public bool CanPinWidget(string id)
    {
        using var database = databases.CreateDbContext();
        return DeskVersions(database).Any(version => version.JobId == id && version.WidgetSource != null);
    }

    public IReadOnlySet<string> AppWidgets(string[] pinnedApps)
    {
        if (pinnedApps.Length == 0)
        {
            return new HashSet<string>();
        }

        using var database = databases.CreateDbContext();
        return database.JobVersions.AsNoTracking()
            .Where(version => pinnedApps.Contains(version.JobId) && version.DeployedAt != null)
            .GroupBy(version => version.JobId)
            .Select(group => group.OrderByDescending(version => version.Id).First())
            .AsEnumerable()
            .Where(version => version.IsApp && version.Pages?.ContainsKey("Widget.razor") == true)
            .Select(version => version.JobId).ToHashSet();
    }

    public IReadOnlySet<string> Pins(HttpContext context) => Order(context, CurrentDesk(context).Id).ToHashSet();

    public void SetPinned(HttpContext context, string jobId, bool pinned, string deskId = DashboardDesk.Home)
    {
        KeyName.Require(jobId);
        using var database = databases.CreateDbContext();
        if (!pinned)
        {
            var owner = BrowserId(context);
            database.DashboardPins.Where(pin => pin.BrowserId == owner && pin.DeskId == deskId && pin.JobId == jobId).ExecuteDelete();
            return;
        }

        using var transaction = database.Database.BeginTransaction();
        if (!DeskVersions(database).Any(version => version.JobId == jobId))
        {
            return;
        }

        var browser = EnsureBrowserId(context);
        if (deskId != DashboardDesk.Home && database.DashboardDesks.Find(browser, deskId) is null)
        {
            return;
        }

        var pins = database.DashboardPins.Where(pin => pin.BrowserId == browser && pin.DeskId == deskId);
        if (!pins.Any(pin => pin.JobId == jobId))
        {
            var last = pins.Max(pin => (int?)pin.Position);
            database.DashboardPins.Add(new DashboardPin(browser, deskId, jobId) { Position = (last ?? -1) + 1 });
            database.SaveChanges();
        }
        transaction.Commit();
    }

    private static string EnsureBrowserId(HttpContext context)
    {
        if (BrowserId(context) is { } browser)
        {
            return browser;
        }

        var id = Guid.NewGuid().ToString("N");
        context.Items[Cookie] = id;
        SetCookie(context, Cookie, id);
        return id;
    }

    private static void SetCookie(HttpContext context, string name, string value) =>
        context.Response.Cookies.Append(name, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(365),
        });

    private static string? BrowserId(HttpContext context) =>
        context.Items[Cookie] as string ??
        (Guid.TryParseExact(context.Request.Cookies[Cookie] ?? context.Request.Cookies["kvarn-dashboard"], "N", out var id) ? id.ToString("N") : null);
}
