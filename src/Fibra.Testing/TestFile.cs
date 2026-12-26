using System.Text;
using Fibra.Testing.Pages;

namespace Fibra.Testing;

/// <summary>Creates files for <see cref="TestElement.Upload"/>.</summary>
public static class TestFile
{
    /// <summary>A file with these bytes.</summary>
    /// <param name="type">Such as "image/png".</param>
    public static Browser.File Create(string name, byte[] content, string type = "") =>
        new(new PageBlob(content, type) { ["name"] = name, ["lastModified"] = 0 });

    /// <summary>A text file in UTF-8.</summary>
    public static Browser.File Create(string name, string content, string type = "text/plain") => Create(name, Encoding.UTF8.GetBytes(content), type);
}
