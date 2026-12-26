using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp.Formatting;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Options;

namespace Fibra.LanguageServer.Formatting;

/// <summary>
/// Whether "{" goes on a line of its own. The .editorconfig decides or, when it doesn't say, what the file does most.
/// </summary>
internal static partial class BraceStyle
{
    private static readonly Option<bool>[] Braces =
    [
        CSharpFormattingOptions.NewLinesForBracesInTypes, CSharpFormattingOptions.NewLinesForBracesInMethods,
        CSharpFormattingOptions.NewLinesForBracesInProperties, CSharpFormattingOptions.NewLinesForBracesInAccessors,
        CSharpFormattingOptions.NewLinesForBracesInAnonymousMethods, CSharpFormattingOptions.NewLinesForBracesInControlBlocks,
        CSharpFormattingOptions.NewLinesForBracesInAnonymousTypes, CSharpFormattingOptions.NewLinesForBracesInObjectCollectionArrayInitializers,
        CSharpFormattingOptions.NewLinesForBracesInLambdaExpressionBody,
    ];

    private static readonly (string Setting, Option<bool> Option)[] Keywords =
    [
        ("csharp_new_line_before_else", CSharpFormattingOptions.NewLineForElse),
        ("csharp_new_line_before_catch", CSharpFormattingOptions.NewLineForCatch),
        ("csharp_new_line_before_finally", CSharpFormattingOptions.NewLineForFinally),
    ];

    public static OptionSet Apply(OptionSet options, AnalyzerConfigOptions editorConfig, string source)
    {
        var onOwnLine = OnOwnLine().Count(source) > AtLineEnd().Count(source);
        if (!editorConfig.TryGetValue("csharp_new_line_before_open_brace", out _))
            foreach (var option in Braces) options = options.WithChangedOption(option, onOwnLine);
        foreach (var (setting, option) in Keywords)
            if (!editorConfig.TryGetValue(setting, out _)) options = options.WithChangedOption(option, onOwnLine);
        return options;
    }

    [GeneratedRegex(@"^[ \t]*\{[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex OnOwnLine();

    [GeneratedRegex(@"\S[ \t]*\{[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex AtLineEnd();
}
