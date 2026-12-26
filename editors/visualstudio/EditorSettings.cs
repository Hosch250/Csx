using System.ComponentModel.Composition;
using Fibra.LanguageServer;
using Fibra.LanguageServer.Formatting;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace Fibra.VisualStudio;

/// <summary>
/// The settings that Visual Studio has for each language, and that .csxm files would otherwise get no good ones for. They
/// indent like the rest of the file, as in VS Code: Visual Studio would use tabs, also when formatting. An .editorconfig
/// wins, because Visual Studio applies it after this.
/// </summary>
[Export(typeof(IWpfTextViewCreationListener)), ContentType(CsxmContentType.Name), TextViewRole(PredefinedTextViewRoles.Editable)]
[method: ImportingConstructor]
internal sealed class EditorSettings(IEditorOptionsFactoryService options) : IWpfTextViewCreationListener
{
    public void TextViewCreated(IWpfTextView textView)
    {
        var size = FileIndentation.SizeOf(textView.TextSnapshot.Lines.Select(line => line.GetText()));
        textView.Options.SetOptionValue(DefaultTextViewOptions.BraceCompletionEnabledOptionId, true);
        // Typing uses the view's options, and formatting the document's.
        Apply(size, textView.Options);
        Apply(size, DocumentOptions(textView.TextBuffer));
    }

    private static void Apply(int? size, IEditorOptions options)
    {
        // Without this, the indentation rules in language-configuration.json do nothing.
        options.SetOptionValue(DefaultOptions.IndentStyleId, IndentingStyle.Smart);
        options.SetOptionValue(DefaultOptions.ConvertTabsToSpacesOptionId, size is not null);
        if (size is not { } spaces) return;
        options.SetOptionValue(DefaultOptions.TabSizeOptionId, spaces);
        options.SetOptionValue(DefaultOptions.IndentSizeOptionId, spaces);
    }

    /// <summary>
    /// Where Visual Studio puts what the .editorconfig says: in the parent of the buffer's options. Options on the buffer
    /// itself would win from it.
    /// </summary>
    private IEditorOptions DocumentOptions(ITextBuffer buffer)
    {
        var ofBuffer = options.GetOptions(buffer);
        return ofBuffer.Parent is { } parent && parent != options.GlobalOptions ? parent : ofBuffer;
    }
}
