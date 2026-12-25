using System.Text;

namespace Fibra.Compiler.Tests;

/// <summary>Prints a syntax tree and its errors, for the corpus.</summary>
internal static class TreeDump
{
    public static string Dump(string source)
    {
        var (code, diagnostics) = Parser.Parse(source);
        var output = new StringBuilder();
        WriteCode(output, code, source, "");
        foreach (var error in diagnostics)
        {
            var before = source[..error.Span.Start];
            var line = before.Count(c => c == '\n') + 1;
            output.Append($"! {line},{before.Length - before.LastIndexOf('\n')} {error.Id} {error.Message}\n");
        }
        return output.ToString();
    }

    private static void WriteCode(StringBuilder output, CodeSyntax code, string source, string indent)
    {
        foreach (var part in code.Parts)
        {
            if (part is MarkupElement element) WriteElement(output, element, source, indent);
            else output.Append($"{indent}C# {OneLine(source.Substring(part.Span.Start, part.Span.Length))}\n");
        }
    }

    private static void WriteElement(StringBuilder output, MarkupElement element, string source, string indent)
    {
        var types = element.TypeArguments is { } span ? source.Substring(span.Start, span.Length) : "";
        output.Append($"{indent}<{element.Name}{types}>\n");
        indent += "  ";
        foreach (var attribute in element.Attributes)
        {
            output.Append($"{indent}@{(attribute.IsSpread ? "..." : attribute.Name)}\n");
            if (attribute.Value is { } value) WriteChild(output, value, source, indent + "  ");
        }
        foreach (var child in element.Children) WriteChild(output, child, source, indent);
    }

    private static void WriteChild(StringBuilder output, IMarkupChild child, string source, string indent)
    {
        switch (child)
        {
            case MarkupText text: output.Append($"{indent}\"{text.Text.Replace("\n", "\\n")}\"\n"); break;
            case MarkupElement element: WriteElement(output, element, source, indent); break;
            case MarkupHole hole:
                output.Append($"{indent}{{}}\n");
                WriteCode(output, hole.Code, source, indent + "  ");
                break;
        }
    }

    private static string OneLine(string code) => string.Join(" ", code.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
