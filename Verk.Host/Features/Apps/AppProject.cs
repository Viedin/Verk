using System.Text.RegularExpressions;
using System.Xml.Linq;
using Verk.Host.Features.Jobs;

namespace Verk.Host.Features.Apps;

public static partial class AppProject
{
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk.Web">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <BlazorDisableThrowNavigationException>true</BlazorDisableThrowNavigationException>
          </PropertyGroup>
          <ItemGroup>
            <Using Include="VerkApp" />
          </ItemGroup>
        </Project>
        """;

    private static readonly string App = ReadTemplate("App.razor");
    private static readonly string Imports = ReadTemplate("_Imports.razor");
    private static readonly string WidgetRenderer = ReadTemplate("Widget.razor.cs");

    private static string ReadTemplate(string name)
    {
        using var reader = new StreamReader(typeof(AppProject).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    // Apply the policy to the entire worker, including form posts and redirects, without editing Run.cs.
    private const string FrameHosting = """
        using Microsoft.AspNetCore.Antiforgery;
        using Microsoft.Extensions.Options;

        [assembly: HostingStartup(typeof(VerkApp.FrameHosting))]

        namespace VerkApp;

        public sealed class FrameHosting : IHostingStartup, IStartupFilter
        {
            public void Configure(IWebHostBuilder builder) =>
                builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(this));

            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                var origin = Environment.GetEnvironmentVariable("VERK_DASHBOARD_ORIGIN") ?? "'none'";
                var antiforgeryCookie = app.ApplicationServices.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.Name;
                app.Use((context, run) =>
                {
                    var forms = IsFrame(context) ? "; form-action 'self'" : "";
                    context.Response.Headers.Append("Content-Security-Policy", $"frame-ancestors {origin}{forms}");
                    return run(context);
                });
                app.UseCookiePolicy(new CookiePolicyOptions
                {
                    OnAppendCookie = cookie =>
                    {
                        if (cookie.CookieName == antiforgeryCookie && IsFrame(cookie.Context))
                        {
                            // Keep the embedded app's antiforgery cookie separate from its full-page cookie.
                            cookie.CookieOptions.SameSite = SameSiteMode.None;
                            cookie.CookieOptions.Secure = true;
                            cookie.CookieOptions.Extensions.Add("Partitioned");
                        }
                    }
                });
                next(app);
            };

            private static bool IsFrame(HttpContext context) => context.Request.Headers["Sec-Fetch-Dest"] == "iframe";
        }
        """;

    public static void Stage(string work, JobVersion version, bool legacy)
    {
        // Only adapt host-generated files. Run.cs and the uploaded Razor pages stay unchanged.
        string Template(string text) => legacy ? text.Replace("VerkApp", "KvarnApp").Replace("Verk.Client", "Kvarn.Client") : text;

        var folder = Directory.CreateDirectory(Path.Combine(work, "app"));
        var project = XElement.Parse(Template(Project));
        var packages = new XElement("ItemGroup");
        var source = version.Source.Split('\n');
        for (var index = 0; index < source.Length; index++)
        {
            var line = source[index].Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (!line.StartsWith("#:package", StringComparison.Ordinal))
            {
                break;
            }

            var match = PackageDirective().Match(line);
            if (!match.Success)
            {
                throw new InvalidOperationException($"Use #:package Name@version on line {index + 1} of Run.cs.");
            }

            packages.Add(new XElement("PackageReference",
                new XAttribute("Include", match.Groups[1].Value),
                new XAttribute("Version", match.Groups[2].Value)));
            source[index] = "";
        }

        project.Add(packages);
        project.Save(Path.Combine(folder.FullName, Template("VerkApp.csproj")));
        File.WriteAllText(Path.Combine(folder.FullName, "Run.cs"), string.Join('\n', source));
        File.WriteAllText(Path.Combine(folder.FullName, "_Imports.razor"), Template(Imports));
        if (version.WidgetSource is { } widget)
        {
            File.WriteAllText(Path.Combine(folder.FullName, "Widget.razor"), widget);
            File.WriteAllText(Path.Combine(folder.FullName, "Widget.razor.cs"), Template(WidgetRenderer));
            return;
        }

        var pages = version.Pages ?? throw new InvalidOperationException("The app has no pages.");
        File.WriteAllText(Path.Combine(folder.FullName, "FrameHosting.cs"), Template(FrameHosting));
        File.WriteAllText(Path.Combine(folder.FullName, "App.razor"), App);

        var components = folder.CreateSubdirectory("Pages");
        foreach (var (name, code) in pages)
        {
            File.WriteAllText(Path.Combine(components.FullName, Path.GetFileName(name)), code);
        }
    }

    [GeneratedRegex(@"^#:package[ \t]+([A-Za-z0-9._-]+)@([A-Za-z0-9.*_+-]+)$")]
    private static partial Regex PackageDirective();
}
