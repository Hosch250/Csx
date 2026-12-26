using System.Text.Json;

namespace Fibra.LanguageServer.Tests;

/// <summary>The editor extensions bring the server's packages along, and must have their licenses.</summary>
public class NoticesTests
{
    [Fact]
    public void Every_package_of_the_server_is_in_the_notices()
    {
        var folder = AppContext.BaseDirectory;
        using var deps = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "Fibra.LanguageServer.deps.json")));
        var packages = deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Split('/')[0]).ToList();
        var noticed = File.ReadAllLines(Path.Combine(folder, "THIRD-PARTY-NOTICES.txt")).Select(line => line.Trim());

        Assert.NotEmpty(packages);
        Assert.Empty(packages.Except(noticed));
    }
}
