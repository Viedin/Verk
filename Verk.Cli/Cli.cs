namespace Verk.Cli;

public static class Cli
{
    private const string Usage = """
        verk: test and deploy Verk jobs, widgets and apps

          verk login <url>          Sign in to a Verk host with an access token
          verk new <name>           Create a job in <name>.cs
          verk new <name> --widget  Create a snapshot with Run.cs and Widget.razor
          verk new <name> --app     Create a live app with Razor pages and SQLite
          verk run [name]           Test a job, widget or app and show its log
          verk deploy [name]        Deploy a tested job or widget, or launch a tested app
          verk start <name>         Start a deployed app
          verk stop <name>          Stop a deployed app
          verk jobs                 List the jobs, widgets and apps on the host
          verk guide                Print the host's guide to writing jobs, widgets and apps

        For run and deploy, pass a name, .cs file or folder. Leave it out inside a widget or app
        folder or when the workspace holds only one program. Use --name <name> to
        override the file or folder name on Verk. Start and stop use the deployed name.
        Set VERK_TOKEN when VERK_URL changes the saved destination.
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            return args switch
            {
                ["login", var url] => await LoginCommand.RunAsync(url),
                ["new", var name] => await NewCommand.RunAsync(name),
                ["new", var name, "--widget"] => await NewCommand.RunAsync(name, widget: true),
                ["new", "--widget", var name] => await NewCommand.RunAsync(name, widget: true),
                ["new", var name, "--app"] => await NewCommand.RunAsync(name, app: true),
                ["new", "--app", var name] => await NewCommand.RunAsync(name, app: true),
                ["run", .. var rest] => await RunCommand.RunAsync(JobFile.From(rest)),
                ["deploy", .. var rest] => await DeployCommand.RunAsync(JobFile.From(rest)),
                ["start", var name] => await AppCommand.RunAsync(name, start: true),
                ["stop", var name] => await AppCommand.RunAsync(name, start: false),
                ["jobs"] => await JobsCommand.RunAsync(),
                ["guide"] => await GuideCommand.RunAsync(),
                ["help" or "--help" or "-h"] => Help(0),
                _ => Help(1),
            };
        }
        catch (Exception exception) when (exception is CliException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            Console.Error.WriteLine($"Couldn't make a secure connection to Verk: {exception.GetBaseException().Message}");
            Console.Error.WriteLine("This machine doesn't trust the host's certificate. For the local dev setup, run 'dotnet dev-certs https --trust'.");
            return 1;
        }
        catch (HttpRequestException exception)
        {
            Console.Error.WriteLine($"Couldn't reach Verk: {exception.GetBaseException().Message}");
            return 1;
        }
        catch (OperationCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            Console.Error.WriteLine("The request timed out. Use 'verk jobs' to check the status on Verk.");
            return 1;
        }
    }

    private static int Help(int exitCode)
    {
        (exitCode == 0 ? Console.Out : Console.Error).WriteLine(Usage);
        return exitCode;
    }
}
