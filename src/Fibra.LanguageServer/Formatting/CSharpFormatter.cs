using System.Text;
using Fibra.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Text;
using FormattingOptions = Fibra.LanguageServer.Protocol.FormattingOptions;
using RoslynOptions = Microsoft.CodeAnalysis.Formatting.FormattingOptions;

namespace Fibra.LanguageServer.Formatting;

/// <summary>Formats the C# around markup with Roslyn. A placeholder name stands for each element.</summary>
internal sealed class CSharpFormatter
{
    private const string HoleStart = "var _ = ";

    private readonly Workspace _workspace;
    private readonly OptionSet _options;
    private readonly CSharpParseOptions _parseOptions;
    private readonly string _newLine;
    private readonly string _indentUnit;
    private readonly CancellationToken _cancel;

    private CSharpFormatter(Document document, OptionSet options, string newLine, string indentUnit, CancellationToken cancel)
    {
        _workspace = document.Project.Solution.Workspace;
        _parseOptions = (CSharpParseOptions)document.Project.ParseOptions!;
        (_options, _newLine, _indentUnit, _cancel) = (options, newLine, indentUnit, cancel);
    }

    /// <param name="document">Its .editorconfig settings for C# apply.</param>
    public static async Task<CSharpFormatter> CreateAsync(Document document, string source, FormattingOptions options, CancellationToken cancel)
    {
        var newLine = source.Contains("\r\n") ? "\r\n" : "\n";
        var roslyn = (OptionSet)await document.GetOptionsAsync(cancel);
        roslyn = roslyn
            .WithChangedOption(RoslynOptions.NewLine, LanguageNames.CSharp, newLine)
            .WithChangedOption(RoslynOptions.UseTabs, LanguageNames.CSharp, !options.InsertSpaces)
            .WithChangedOption(RoslynOptions.TabSize, LanguageNames.CSharp, options.TabSize)
            .WithChangedOption(RoslynOptions.IndentationSize, LanguageNames.CSharp, options.TabSize);
        if (await document.GetSyntaxTreeAsync(cancel) is { } tree)
            roslyn = BraceStyle.Apply(roslyn, document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(tree), source);
        return new(document, roslyn, newLine, options.InsertSpaces ? new(' ', options.TabSize) : "\t", cancel);
    }

    public FormattedText CreateOutput() => new(_newLine, _indentUnit);

    public static string Placeholder(int index) => $"__csx{index}__";

    public string FormatFile(string source, CodeSyntax code)
    {
        var (root, declared) = TopLevelCode.Parse(WithPlaceholders(source, code), _parseOptions, _cancel);
        var text = Format(root).ToFullString();
        if (declared is null) return text;

        var standIn = TopLevelCode.StandInFor(declared);
        var line = Format(declared.WithMembers(default).WithUsings(default).WithExterns(default).WithoutTrivia()).ToFullString();
        var start = text.IndexOf(standIn, StringComparison.Ordinal);
        return text.Remove(start, standIn.Length).Insert(start, line.Trim());
    }

    /// <summary>Formats an expression.</summary>
    /// <param name="sourceIndent">Of the line that the hole starts on.</param>
    /// <param name="indent">Of the line that the code starts on in the output.</param>
    public string FormatHole(string source, CodeSyntax code, string sourceIndent, string indent)
    {
        // As a statement without indentation, so that Roslyn's idea of the right indentation doesn't depend on the markup.
        var expression = WithPlaceholders(source, code).Trim();
        if (expression.StartsWith("__csx", StringComparison.Ordinal) && expression == Placeholder(0)) return expression;
        var statement = HoleStart + expression + (EndsWithLineComment(expression) ? "\n;" : ";");
        var root = Format(MapIndents(Parse(statement), line => line.StartsWith(sourceIndent, StringComparison.Ordinal) ? line[sourceIndent.Length..] : line.TrimStart(' ', '\t')));

        var text = MapIndents(root, line => line.Trim() == "" ? line : indent + line);
        return text[(text.IndexOf('=') + 1)..text.LastIndexOf(';')].Trim();
    }

    public static bool EndsWithLineComment(string code) => SyntaxFactory.ParseTokens(code)
        .SelectMany(token => token.LeadingTrivia.Concat(token.TrailingTrivia))
        .Any(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && trivia.Span.End == code.Length);

    private static string WithPlaceholders(string source, CodeSyntax code)
    {
        var text = new StringBuilder();
        var index = 0;
        foreach (var part in code.Parts)
        {
            // "return<p/>" is fine, but "return__csx0__" would be one name.
            var next = part is MarkupElement ? Placeholder(index++) : source.Substring(part.Span.Start, part.Span.Length);
            if (text.Length > 0 && SyntaxFacts.IsIdentifierPartCharacter(text[^1]) && SyntaxFacts.IsIdentifierPartCharacter(next[0])) text.Append(' ');
            text.Append(next);
        }
        return text.ToString();
    }

    private SyntaxNode Parse(string code) => CSharpSyntaxTree.ParseText(code, _parseOptions, cancellationToken: _cancel).GetRoot(_cancel);
    private SyntaxNode Format(string code) => Format(Parse(code));
    private SyntaxNode Format(SyntaxNode root) => Formatter.Format(root, _workspace, _options, _cancel);

    /// <summary>Changes every line but the first, except for those that start inside a string, whose spaces matter.</summary>
    private static string MapIndents(SyntaxNode root, Func<string, string> map)
    {
        var strings = root.DescendantNodesAndTokens().Where(IsString).Select(s => s.Span).ToList();
        var text = SourceText.From(root.ToFullString());
        var output = new StringBuilder();
        foreach (var line in text.Lines)
        {
            var content = text.ToString(line.SpanIncludingLineBreak);
            var isInString = strings.Any(s => s.Start < line.Start && line.Start < s.End);
            output.Append(line.Start == 0 || isInString ? content : map(content));
        }
        return output.ToString();
    }

    private static bool IsString(SyntaxNodeOrToken syntax) => syntax.AsNode() is InterpolatedStringExpressionSyntax
        or LiteralExpressionSyntax { Token.Value: string };
}
