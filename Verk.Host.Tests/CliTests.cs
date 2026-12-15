extern alias cli;
using cli::Verk.Cli;

namespace Verk.Host.Tests;

public sealed class CliTests
{
    private static readonly CliConfig Saved = new("https://a.invalid/base", "saved");

    [Theory]
    [InlineData("https://b.invalid/base")]
    [InlineData("http://a.invalid/base")]
    [InlineData("https://a.invalid:8443/base")]
    [InlineData("https://a.invalid/Base")]
    public void ChangingDestinationRequiresAnExplicitToken(string url)
    {
        Assert.Throws<CliException>(() => CliConfig.Resolve(Saved, url, null));
        Assert.Equal(new CliConfig(url, "another"), CliConfig.Resolve(Saved, url, "another"));
    }

    [Fact]
    public void SavedLoginAcceptsEquivalentTrailingSlashes()
    {
        Assert.Equal(Saved, CliConfig.Resolve(Saved, null, null));
        Assert.Equal(Saved, CliConfig.Resolve(Saved, Saved.Url + "/", ""));
    }

    [Theory]
    [InlineData("Notes", "Notes.cs", "Notes")]
    [InlineData("Notes.cs", "Notes.cs", "Notes")]
    [InlineData("Notes.Today", "Notes.Today.cs", "Notes.Today")]
    [InlineData("Notes.Today.CS", "Notes.Today.CS", "Notes.Today")]
    public void GeneratedJobResolvesByArgumentAndPrintedFile(string argument, string file, string name)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var entry = Path.Combine(directory.FullName, JobFile.FileName(argument));
            File.WriteAllText(entry, "Run();");
            Assert.Equal(file, Path.GetFileName(entry));
            var job = JobFile.From([Path.Combine(directory.FullName, argument)]);
            Assert.Equal(name, job.Name);
            Assert.Equal(job, JobFile.From([entry]));
            Assert.Equal("Run();", job.Read().Source);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FolderProjectsKeepTheirName(bool widget)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var folder = directory.CreateSubdirectory("Notes.cs");
            File.WriteAllText(Path.Combine(folder.FullName, "Run.cs"), "Run();");
            var page = widget ? Path.Combine(folder.FullName, "Widget.razor") :
                Path.Combine(folder.CreateSubdirectory("Pages").FullName, "Home.razor");
            File.WriteAllText(page, "<p/>");
            var job = JobFile.From([folder.FullName]);
            Assert.Equal("Notes.cs", job.Name);
            Assert.Equal(widget, job.IsWidget);
            Assert.Single(job.Read().Pages!);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
