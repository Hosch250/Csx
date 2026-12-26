using Fibra.Compiler.Css;
using Microsoft.CodeAnalysis;

namespace Fibra.Compiler.Tests;

public class StylesTests
{
    private static async Task<Harness.Result> CompileValid(Dictionary<string, string> files)
    {
        var result = await Harness.Compile(files);
        Assert.Empty(result.Diagnostics);
        return result;
    }

    private static Dictionary<string, string?> Constants(Harness.Result result, string type) =>
        result.Compilation.GetTypeByMetadataName(type)!.GetMembers().OfType<IFieldSymbol>().ToDictionary(f => f.Name, f => (string?)f.ConstantValue);

    [Fact]
    public async Task Each_class_name_is_a_constant_with_the_name_that_the_bundle_has()
    {
        const string css = ".TodoItem { &.is-done {} } .TodoItem .remove_button {} .md\\:flex {} .\\31 0 {} :global(.other) {}";
        var result = await CompileValid(new()
        {
            ["TodoItem.csxm"] = "Node TodoItem() => <li className={TodoItemStyles.TodoItem}/>;",
            ["TodoItem.module.css"] = css,
        });
        var suffix = CssFiles.Suffix("App", "TodoItem.module.css");
        Assert.Equal(new()
        {
            ["TodoItem"] = "TodoItem" + suffix, ["IsDone"] = "is-done" + suffix, ["RemoveButton"] = "remove_button" + suffix,
            ["MdFlex"] = "md:flex" + suffix, ["_10"] = "10" + suffix,
        }, Constants(result, "App.TodoItemStyles"));
        Assert.Equal(new CssModule(new CssModule(css).AddSuffix(suffix)).Classes.Select(c => c.Name).Distinct().Where(n => n != "other").Order(),
            Constants(result, "App.TodoItemStyles").Values.Order());
    }

    [Fact]
    public async Task The_folder_is_the_namespace_and_the_file_name_the_class()
    {
        var result = await CompileValid(new()
        {
            ["A.csxm"] = "using styles = App.Pages.DatePickerStyles;\nNode A() => <p className={styles.Open}/>;",
            ["Pages/date-picker.module.css"] = ".open {}",
        });
        Assert.StartsWith("open_", Constants(result, "App.Pages.DatePickerStyles")["Open"]);
    }

    [Fact]
    public async Task Names_of_object_members_and_files_without_classes_are_fine() =>
        await CompileValid(new() { ["A.module.css"] = ".equals, .to-string {}", ["B.module.css"] = "", ["C.css"] = ".not-a-module {}" });

    [Fact]
    public async Task A_misspelled_class_is_an_error()
    {
        var result = await Harness.Compile(new() { ["A.csxm"] = "Node A() => <p className={AStyles.Opne}/>;", ["A.module.css"] = ".open {}" });
        Assert.Equal("CS0117", Assert.Single(result.Diagnostics).Id);
    }

    [Theory]
    [InlineData(".is-done {}\n.isDone {}", "CSX0401", 1, 1, 7)]
    [InlineData(".a-styles {}", "CSX0401", 0, 1, 9)]
    [InlineData(".x {}\n:global .y {}", "CSX0402", 1, 0, 7)]
    public async Task Mistakes_are_reported_where_they_are(string css, string id, int line, int start, int end)
    {
        var error = Assert.Single((await Harness.Compile(new() { ["A.module.css"] = css })).Diagnostics);
        var span = error.Location.GetLineSpan();
        Assert.Equal((id, "/app/A.module.css", line, start, end),
            (error.Id, span.Path, span.StartLinePosition.Line, span.StartLinePosition.Character, span.EndLinePosition.Character));
    }
}
