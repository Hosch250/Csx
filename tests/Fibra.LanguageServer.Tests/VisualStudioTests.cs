using System.Text.Json;
using Fibra.LanguageServer.Formatting;
using Fibra.LanguageServer.Protocol;
using StreamJsonRpc;

namespace Fibra.LanguageServer.Tests;

public class VisualStudioTests
{
    private static readonly JsonSerializerOptions Web = JsonSerializerOptions.Web;

    [Fact]
    public async Task A_close_tag_leaves_the_caret_in_front_of_it()
    {
        var workspace = await TestWorkspace.CreateAsync("Node A() => <div>$$;");
        var insertion = VisualStudio.CloseTagAt(workspace.File, new(0, workspace.Caret));
        Assert.Equal("""{"_vs_textEditFormat":2,"_vs_textEdit":{"range":{"start":{"line":0,"character":17},"end":{"line":0,"character":17}},"newText":"$0\u003C/div\u003E"}}""",
            JsonSerializer.Serialize(insertion, Web));
    }

    [Theory]
    [InlineData("Node A() => <br/>$$;")]
    [InlineData("Node A() => <div>$$</div>;")]
    [InlineData("static class B { static bool C(int a) => a >$$ 1; }")]
    public async Task Nothing_is_inserted_where_no_close_tag_is_missing(string code)
    {
        var workspace = await TestWorkspace.CreateAsync(code);
        Assert.Null(VisualStudio.CloseTagAt(workspace.File, new(0, workspace.Caret)));
    }

    [Theory]
    [InlineData("""{"_vs_supportsVisualStudioExtensions":true}""", true)]
    [InlineData("{}", false)]
    public void Only_Visual_Studio_is_told_about_its_own_requests(string capabilities, bool isVisualStudio)
    {
        var parameters = JsonSerializer.Deserialize<InitializeParams>($$"""{"rootUri":"file:///C:/app","capabilities":{{capabilities}}}""", Web)!;
        var result = JsonSerializer.SerializeToElement(new Server(new JsonRpc(new MemoryStream())).Initialize(parameters), Web);
        var provider = result.GetProperty("capabilities").GetProperty("_vs_onAutoInsertProvider");
        Assert.Equal(isVisualStudio, provider.ValueKind == JsonValueKind.Object);
        if (isVisualStudio) Assert.Equal(">", provider.GetProperty("_vs_triggerCharacters")[0].GetString());
    }

    [Theory]
    [InlineData("Node A() => (\n   <b/>\n);", "<ul>\n   <li>$1</li>\n</ul>")]
    [InlineData("Node A() => (\n\t<b/>\n);", "<ul>\n\t<li>$1</li>\n</ul>")]
    public async Task Snippets_are_indented_like_the_file(string code, string expected)
    {
        var workspace = await TestWorkspace.CreateAsync(code + "$$");
        var item = new CompletionItem("ul>li", CompletionItemKind.Snippet)
        {
            InsertTextFormat = InsertTextFormat.Snippet,
            TextEdit = new(new(new(0, 0), new(0, 0)), "<ul>\n\t<li>$1</li>\n</ul>"),
        };
        Assert.Equal(expected, VisualStudio.Indented(new(false, [item]), workspace.File)!.Items[0].TextEdit!.NewText);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("a\n    b\n        c", 4)]
    [InlineData("/**\n * a\n */\na\n   b", 3)]
    [InlineData("a\n\tb\n\t\tc\n  d", null)]
    [InlineData("a\n      \n  b", 2)]
    public void The_indentation_of_a_file_is_detected(string text, int? size) => Assert.Equal(size, FileIndentation.SizeOf(text.Split('\n')));
}
