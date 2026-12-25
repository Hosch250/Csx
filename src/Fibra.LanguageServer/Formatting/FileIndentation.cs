using System;
using System.Collections.Generic;
using System.Linq;

namespace Fibra.LanguageServer;

/// <summary>
/// How a file is indented, for Visual Studio, which doesn't find out by itself. The extension for it compiles this file
/// too, so that it and the server agree.
/// </summary>
internal static class FileIndentation
{
    /// <summary>What new apps use.</summary>
    private const int DefaultSize = 2;
    /// <summary>Enough to tell, and quick in a long file.</summary>
    private const int LinesToRead = 1000;

    /// <summary>The number of spaces of one level, or null for tabs.</summary>
    public static int? SizeOf(IEnumerable<string> lines)
    {
        var indents = lines.Take(LinesToRead).Select(IndentOf).Where(indent => indent != "").ToList();
        if (indents.Count(indent => indent[0] == '\t') > indents.Count / 2) return null;
        // A single space is the continuation of a comment.
        return indents.Where(indent => indent[0] == ' ' && indent.Length > 1).Select(indent => indent.Length).DefaultIfEmpty(DefaultSize).Min();
    }

    /// <summary>The white space before the text of a line. Empty for a blank line, which says nothing.</summary>
    private static string IndentOf(string line)
    {
        var length = line.Length - line.TrimStart().Length;
        return length == line.Length ? "" : line.Substring(0, length);
    }
}
