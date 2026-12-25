using System.Text.RegularExpressions;

namespace Fibra.Tests;

/// <summary>Builds with the Directory.Build.rsp of the templates (spec 9.4).</summary>
public sealed class LoggerTests : IDisposable
{
    private readonly TestProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task The_console_has_the_FIBRA_wording_and_only_that()
    {
        var rsp = System.IO.File.ReadAllText($"{TestProject.Source}/Fibra.Templates/content/app/Directory.Build.rsp");
        _project.Write("Directory.Build.rsp", rsp.Replace("%MSBuildThisFileDirectory%.fibra", $"{TestProject.Source}/Fibra.Logger/bin/{TestProject.Configuration}/netstandard2.0"));
        _project.Write("Card.csxm", "Node Card(string title) => <p>{title}</p>;\nNode Page() => <Card/>;\nNode Other() => <p>{nope}</p>;");
        _project.Write("Code.cs", "class Code { int X => nada; }");

        var (succeeded, output) = await _project.BuildAsync();

        Assert.False(succeeded);
        var errors = Regex.Matches(output, @"(\w+\.\w+\(\d+,\d+\)): error (.*?) \[").Select(m => m.Groups[1].Value + " " + m.Groups[2].Value).Distinct().Order();
        Assert.Equal([
            "Card.csxm(2,17) CS7036: <Card> is missing the required prop 'title'.",
            "Card.csxm(3,21) CS0103: The name 'nope' does not exist in the current context",
            "Code.cs(1,23) CS0103: The name 'nada' does not exist in the current context",
        ], errors);
    }
}
