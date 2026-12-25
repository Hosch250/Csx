using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>
/// Writes generated text with C#'s enhanced #line directives, so that errors, breakpoints and stack traces point at the
/// .csxm file. Each mapped segment gets its own lines; the line breaks around it are harmless between C# tokens.
/// </summary>
internal static class LineDirectives
{
    public static string Write(MappedText text, SourceText source, string path)
    {
        var output = new StringBuilder();
        var position = 0;
        foreach (var segment in text.Segments)
        {
            if (segment.Kind == MappingKind.NameCopy) continue;
            output.Append(text.Text, position, segment.Span.Start - position);
            WriteSegment(output, text.Text.Substring(segment.Span.Start, segment.Span.Length), segment.Source, source, path);
            position = segment.Span.End;
        }
        return output.Append(text.Text, position, text.Text.Length - position).ToString();
    }

    private static void WriteSegment(StringBuilder output, string code, TextSpan span, SourceText source, string path)
    {
        var trimmed = code.TrimStart();
        if (trimmed.Length == 0)
        {
            output.Append(code);
            return;
        }

        var start = Math.Min(span.Start + code.Length - trimmed.Length, span.End);
        var lines = source.Lines.GetLinePositionSpan(TextSpan.FromBounds(start, Math.Max(span.End, start)));
        // The directive's columns are 1-based and its end is exclusive. An empty span isn't allowed.
        var endColumn = Math.Max(lines.End.Character, lines.End.Line == lines.Start.Line ? lines.Start.Character + 1 : 1) + 1;
        output.Append($"\n#line ({lines.Start.Line + 1},{lines.Start.Character + 1})-({lines.End.Line + 1},{endColumn}) \"{path}\"\n")
            .Append(trimmed)
            .Append("\n#line hidden\n");
    }
}
