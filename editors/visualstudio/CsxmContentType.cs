using System.ComponentModel.Composition;
using Microsoft.VisualStudio.LanguageServer.Client;
using Microsoft.VisualStudio.Utilities;

namespace Fibra.VisualStudio;

/// <summary>Tells Visual Studio that .csxm files are a language of their own, with a language server.</summary>
internal static class CsxmContentType
{
    public const string Name = "csxm";

    /// <summary>The last two bases turn on the indentation rules and closing brackets of language-configuration.json.</summary>
    [Export, Name(Name), BaseDefinition(CodeRemoteContentDefinition.CodeRemoteContentTypeName)]
    [BaseDefinition("code-textmate-ontypeindentation"), BaseDefinition("code-languageserver-textmate-brace")]
    internal static ContentTypeDefinition? Definition = null;

    [Export, FileExtension(".csxm"), ContentType(Name)]
    internal static FileExtensionToContentTypeDefinition? Extension = null;
}
