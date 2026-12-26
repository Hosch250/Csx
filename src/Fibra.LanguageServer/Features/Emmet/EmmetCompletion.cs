using Fibra.Compiler;
using Fibra.Compiler.Css;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Features.Emmet;

/// <summary>Offers to expand an Emmet abbreviation, where markup can be.</summary>
internal static class EmmetCompletion
{
    /// <summary>Stands in for the abbreviation, to see how the parser reads markup there.</summary>
    private const string Placeholder = "x_";

    /// <summary>Typing one of these can only complete an abbreviation. Letters ask for completion by themselves.</summary>
    public static bool IsTrigger(char typed) => typed is >= '0' and <= '9' or ']' or '}' or ')' or '$';

    public static async Task<CompletionItem?> GetAsync(Snapshot snapshot, CsxFile file, int position, CancellationToken cancel)
    {
        var start = FindStart(file, position);
        if (start == position || (position < file.Text.Length && IsNamePart(file.Text[position]))) return null;
        var span = TextSpan.FromBounds(start, position);
        var abbreviation = file.Text.ToString(span);
        if (EmmetParser.Parse(abbreviation) is not { } root) return null;

        if (!IsMarkup(snapshot, file, span, out var parent)) return null;
        var isExpression = parent is null;
        if (isExpression ? IsPlainName(root) : !IsAlone(file.Text, span)) return null;

        if (await snapshot.DocumentOf(file).GetSemanticModelAsync(cancel) is not { } model || CodeBefore(file, start) is not { } inCode) return null;
        // "a.Name>5" is C# when there's a variable "a".
        if (isExpression && root.Children[0].Name is { } first && !model.LookupSymbols(inCode, name: first).IsEmpty && char.IsLower(first[0])) return null;

        var html = TagSymbols.HtmlTags(model.Compilation).Select(tag => tag.Name).ToHashSet();
        var writer = new EmmetWriter(name => char.IsUpper(name[0]) ? IsComponent(model, inCode, name) : html.Contains(name), await StylesAsync(snapshot, file, model, inCode, cancel));
        if (writer.Write(root, parent?.Name, isExpression) is not var (snippet, preview)) return null;
        return new(abbreviation, CompletionItemKind.Snippet)
        {
            Detail = "Emmet",
            FilterText = abbreviation,
            SortText = "0",
            InsertTextFormat = InsertTextFormat.Snippet,
            TextEdit = new(file.Text.ToRange(span), snippet),
            Documentation = new($"```csxm\n{preview}\n```"),
        };
    }

    /// <summary>Goes back over what can be in an abbreviation. Spaces only can in brackets.</summary>
    private static int FindStart(CsxFile file, int position)
    {
        var text = file.Text;
        var bound = file.Elements.SelectMany(e => new[] { e.OpenTagEnd, e.Span.End }).Where(end => end <= position)
            .Append(text.Lines.GetLineFromPosition(position).Start).Max();
        var closers = new Stack<char>();
        var start = position;
        for (; start > bound; start--)
        {
            var c = text[start - 1];
            if (c is ']' or '}' or ')') closers.Push(c);
            else if (c is '[' or '{' or '(')
            {
                if (closers.Count == 0) break;
                if (closers.Pop() != (c == '(' ? ')' : (char)(c + 2))) return position;
            }
            else if (closers.All(closer => closer == ')') && (!IsAbbreviationPart(c) || (c == '>' && start >= 2 && text[start - 2] == '='))) break;
        }
        return closers.Count == 0 ? start : position;
    }

    private static bool IsAbbreviationPart(char c) => IsNamePart(c) || c is '.' or '#' or '>' or '+' or '^' or '*' or '@';
    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' or '$';

    /// <summary>Whether a tag could be in place of the span.</summary>
    /// <param name="parent">The element or fragment that it would be in, or null if it would be in C#.</param>
    private static bool IsMarkup(Snapshot snapshot, CsxFile file, TextSpan span, out MarkupElement? parent)
    {
        var probe = file.WithText(file.Text.Replace(span, $"<{Placeholder}/>"), snapshot.ProjectOf(file).OptionsFor(file.Path));
        var elements = probe.Elements.ToList();
        parent = elements.FirstOrDefault(e => e.Children.Any(IsPlaceholder));
        return elements.Any(IsPlaceholder);

        bool IsPlaceholder(object child) => child is MarkupElement { Name: Placeholder } element && element.Span.Start == span.Start;
    }

    /// <summary>In C#, a word is much more likely to be the start of a name.</summary>
    private static bool IsPlainName(EmmetNode root) =>
        root.Children is [{ IsGroup: false, Repeat: null, Text: null, Children: [], Classes: [], Attributes: [], Name: not null }];

    /// <summary>Not part of a sentence: only tags are on the same line.</summary>
    private static bool IsAlone(SourceText text, TextSpan span)
    {
        var line = text.Lines.GetLineFromPosition(span.Start);
        var before = text.ToString(TextSpan.FromBounds(line.Start, span.Start)).TrimEnd();
        var after = text.ToString(TextSpan.FromBounds(span.End, line.End)).TrimStart();
        return before is "" or [.., '>'] && after is "" or ['<', ..];
    }

    /// <summary>The nearest place before it that the C# code has too, for what's in scope.</summary>
    private static int? CodeBefore(CsxFile file, int position)
    {
        for (; position >= 0; position--)
            if (file.ToCode(position) is { } inCode) return inCode;
        return null;
    }

    private static bool IsComponent(SemanticModel model, int position, string name) =>
        model.LookupNamespacesAndTypes(position, name: name).OfType<INamedTypeSymbol>().Any(type => TagSymbols.CreateOf(type) is not null);

    /// <summary>The constants of the CSS file next to this one (spec 5.12), by class name.</summary>
    private static async Task<Func<string, string?>> StylesAsync(Snapshot snapshot, CsxFile file, SemanticModel model, int position, CancellationToken cancel)
    {
        var path = Path.ChangeExtension(file.Path, CssFiles.ModuleExtension);
        var document = snapshot.DocumentOf(file).Project.AdditionalDocuments.FirstOrDefault(d => Snapshot.PathComparer.Equals(d.FilePath, path));
        var type = StylesWriter.ClassName(path);
        if (document is null || model.LookupNamespacesAndTypes(position, name: type).IsEmpty) return _ => null;
        var classes = new CssModule((await document.GetTextAsync(cancel)).ToString()).Classes.DistinctBy(c => c.Name).ToDictionary(c => c.Name, StylesWriter.ConstantName);
        return name => classes.TryGetValue(name, out var constant) ? $"{type}.{constant}" : null;
    }
}
