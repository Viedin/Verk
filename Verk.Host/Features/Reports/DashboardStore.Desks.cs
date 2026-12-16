using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

public sealed partial class DashboardStore
{
    private const string Selection = "verk-desk";

    public DashboardDesk[] Desks(HttpContext context)
    {
        if (context.Items[typeof(DashboardDesk)] is DashboardDesk[] cached)
        {
            return cached;
        }

        using var database = databases.CreateDbContext();
        var browser = BrowserId(context);
        var desks = ReadDesks(database, browser);
        context.Items[typeof(DashboardDesk)] = desks;
        return desks;
    }

    private static DashboardDesk[] ReadDesks(VerkDbContext database, string? browser)
    {
        // The original desk needs no metadata until its owner renames it.
        List<DashboardDesk> desks = browser is null ? [] : database.DashboardDesks
            .Where(desk => desk.BrowserId == browser).OrderBy(desk => desk.Id).ToList();
        if (desks.Count == 0 || desks[0].Id != DashboardDesk.Home)
        {
            desks.Insert(0, new(browser ?? "", DashboardDesk.Home, "My desk"));
        }
        return [.. desks];
    }

    public DashboardDesk CurrentDesk(HttpContext context)
    {
        var desks = Desks(context);
        var id = context.Items[Selection] as string ?? context.Request.Cookies[Selection];
        return desks.FirstOrDefault(desk => desk.Id == id) ?? desks[0];
    }

    public DashboardDesk OpenDesk(HttpContext context, string? id)
    {
        if (id is null)
        {
            return CurrentDesk(context);
        }

        var desks = Desks(context);
        var desk = desks.FirstOrDefault(desk => desk.Id == id) ?? desks[0];
        context.Items[Selection] = desk.Id;
        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Cookies[Selection] != desk.Id)
        {
            SetCookie(context, Selection, desk.Id);
        }
        return desk;
    }

    public DashboardDesk SaveDesk(HttpContext context, string? name, string? renameId, string? copyId)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > DashboardDesk.MaxNameLength || name.Any(char.IsControl))
        {
            throw new ApiProblem(400, $"Enter a desk name of 1 to {DashboardDesk.MaxNameLength} characters.");
        }

        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        var browser = EnsureBrowserId(context);
        var desks = ReadDesks(database, browser);
        if (desks.Any(desk => desk.Id != renameId && desk.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ApiProblem(409, "A desk already uses that name. Choose another.");
        }

        if ((renameId ?? copyId) is { } sourceId && !desks.Any(desk => desk.Id == sourceId))
        {
            throw new ApiProblem(404, "That desk is no longer available. Reload the page and try again.");
        }

        var desk = new DashboardDesk(browser, renameId ?? Guid.CreateVersion7().ToString("N"), name);
        if (renameId is not null && database.DashboardDesks.Find(browser, renameId) is { } existing)
        {
            database.Entry(existing).CurrentValues.SetValues(desk);
        }
        else
        {
            database.DashboardDesks.Add(desk);
        }
        if (renameId is null && copyId is not null)
        {
            var pins = OrderedPins(database, browser, copyId).AsNoTracking().ToArray();
            database.DashboardPins.AddRange(pins.Select(pin => pin with { DeskId = desk.Id }));
        }
        database.SaveChanges();
        transaction.Commit();
        context.Items.Remove(typeof(DashboardDesk));
        return desk;
    }
}
