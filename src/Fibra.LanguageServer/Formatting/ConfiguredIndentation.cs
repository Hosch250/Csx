using System.Globalization;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.LanguageServer.Formatting;

/// <summary>
/// The indentation from the .editorconfig, from a section for .csxm files. Not every editor applies that to a language
/// it doesn't know. Without one, the editor decides.
/// </summary>
internal static class ConfiguredIndentation
{
    public static FormattingOptions Apply(FormattingOptions fromEditor, Snapshot snapshot, CsxFile file)
    {
        var analyzers = snapshot.DocumentOf(file).Project.AnalyzerOptions;
        var text = analyzers.AdditionalFiles.FirstOrDefault(additional => Snapshot.PathComparer.Equals(additional.Path, file.Path));
        return text is null ? fromEditor : Apply(fromEditor, analyzers.AnalyzerConfigOptionsProvider.GetOptions(text));
    }

    private static FormattingOptions Apply(FormattingOptions fromEditor, AnalyzerConfigOptions config)
    {
        var style = config.TryGetValue("indent_style", out var name) ? name.ToLowerInvariant() : null;
        // "tab" as a size means the width of a tab.
        var size = SizeOf("indent_size") ?? SizeOf("tab_width") ?? fromEditor.TabSize;
        return new(size, style switch { "space" => true, "tab" => false, _ => fromEditor.InsertSpaces });

        int? SizeOf(string key) =>
            config.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
    }
}
