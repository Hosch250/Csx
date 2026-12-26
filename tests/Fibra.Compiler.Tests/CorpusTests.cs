using System.Runtime.CompilerServices;

namespace Fibra.Compiler.Tests;

/// <summary>
/// Each file in Corpus has cases: "=== name", the source, "---", and the expected tree. To accept new output after a
/// deliberate change, run the tests with FIBRA_UPDATE_CORPUS=1 and review the diff.
/// </summary>
public class CorpusTests
{
    private const string CaseMark = "=== ", TreeMark = "\n---\n";

    public static TheoryData<string> Files =>
        [.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Corpus")).Select(f => Path.GetFileName(f))];

    [Theory]
    [MemberData(nameof(Files))]
    public void Parses(string file)
    {
        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Corpus", file)).ReplaceLineEndings("\n");
        var actual = string.Concat(Cases(expected).Select(c => $"{CaseMark}{c.Name}\n{c.Source}{TreeMark}{TreeDump.Dump(c.Source)}\n"));
        if (Environment.GetEnvironmentVariable("FIBRA_UPDATE_CORPUS") == "1")
            File.WriteAllText(Path.Combine(SourceDirectory(), "Corpus", file), actual);
        else
            Assert.Equal(expected, actual);
    }

    /// <summary>Half-typed code of every length must still give a tree, and lowered C#.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Every_prefix_can_be_lowered(string file)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Corpus", file)).ReplaceLineEndings("\n");
        foreach (var (name, source) in Cases(text))
            for (var length = 0; length <= source.Length; length++)
            {
                var error = Record.Exception(() => Lowering.Lower(
                    "Node Test() {\n" + source[..length], new("Test.csxm", "Tests", ComponentIndex.Empty, Bodies.All)));
                Assert.True(error is null, $"{name}, first {length} characters: {error}");
            }
    }

    private static IEnumerable<(string Name, string Source)> Cases(string text) =>
        ("\n" + text).Split("\n" + CaseMark, StringSplitOptions.RemoveEmptyEntries).Select(c =>
        {
            var (name, rest) = (c[..c.IndexOf('\n')], c[(c.IndexOf('\n') + 1)..]);
            var end = rest.IndexOf(TreeMark, StringComparison.Ordinal);
            return (name, end < 0 ? rest.TrimEnd('\n') : rest[..end]);
        });

    private static string SourceDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
