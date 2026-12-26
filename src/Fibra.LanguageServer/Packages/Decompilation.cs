using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Packages;

/// <summary>Turns a type in a DLL back into C#.</summary>
internal static class Decompilation
{
    /// <summary>Writes a file with the type, or with the outermost one that it's in. Null when that fails.</summary>
    public static (string Path, SourceText Text)? Open(string assemblyPath, string typeName, CancellationToken cancel)
    {
        var outermost = typeName.Split('+')[0];
        var path = SourceFiles.CopyPath(ModuleId(assemblyPath), outermost.Replace('`', '-') + ".cs");
        try
        {
            var decompiler = new CSharpDecompiler(assemblyPath, new DecompilerSettings { ThrowOnAssemblyResolveErrors = false }) { CancellationToken = cancel };
            var code = $"// Decompiled from {Path.GetFileName(assemblyPath)}, because its original source isn't available.\n"
                + decompiler.DecompileTypeAsString(new FullTypeName(outermost));
            SourceFiles.Write(path, Encoding.UTF8.GetBytes(code));
            return (path, SourceText.From(code, Encoding.UTF8));
        }
        catch (Exception error) when (error is DecompilerException or BadImageFormatException or IOException) { return null; }
    }

    /// <summary>Different for every build of the DLL.</summary>
    private static string ModuleId(string assemblyPath)
    {
        using var assembly = new PEReader(File.OpenRead(assemblyPath));
        var metadata = assembly.GetMetadataReader();
        return metadata.GetGuid(metadata.GetModuleDefinition().Mvid).ToString("N");
    }
}
