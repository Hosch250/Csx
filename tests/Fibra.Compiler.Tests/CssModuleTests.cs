using Fibra.Compiler.Css;

namespace Fibra.Compiler.Tests;

public class CssModuleTests
{
    /// <summary>The class names get the suffix "+", so that the expected text shows which were found.</summary>
    [Theory]
    [InlineData(".a { color: red }", ".a+ { color: red }")]
    [InlineData(".a.b > .c:hover,.d::before{}", ".a+.b+ > .c+:hover,.d+::before{}")]
    [InlineData("li.a, #id.b, *.c, [x].d {}", "li.a+, #id.b+, *.c+, [x].d+ {}")]
    [InlineData(":is(.a, :not(.b)) {}", ":is(.a+, :not(.b+)) {}")]
    [InlineData(".-a, .--b, ._c, .é {}", ".-a+, .--b+, ._c+, .é+ {}")]
    [InlineData(@".md\:flex, .\31 0 {}", @".md\:flex+, .\31 0+ {}")]
    public void Selectors(string css, string expected) => Expect(css, expected);

    [Theory]
    [InlineData(".a { .b & {} &.c {} > .d { .e {} } color: red; .f {} }", ".a+ { .b+ & {} &.c+ {} > .d+ { .e+ {} } color: red; .f+ {} }")]
    [InlineData(".a { a:hover .b {} }", ".a+ { a:hover .b+ {} }")]
    [InlineData("@media (min-width: 1.5px) { .a {} }", "@media (min-width: 1.5px) { .a+ {} }")]
    [InlineData("@container card (width > .5em) { .a {} }", "@container card (width > .5em) { .a+ {} }")]
    [InlineData("@scope (.a) to (.b) { .c {} }", "@scope (.a+) to (.b+) { .c+ {} }")]
    [InlineData("@supports selector(.a > .b) { .c {} }", "@supports selector(.a+ > .b+) { .c+ {} }")]
    public void Nested_rules_and_at_rules(string css, string expected) => Expect(css, expected);

    [Theory]
    [InlineData("@layer base.reset, x; @layer base.reset { .a {} }", "@layer base.reset, x; @layer base.reset { .a+ {} }")]
    [InlineData("@import 'x.css' layer(a.b); .a {}", "@import 'x.css' layer(a.b); .a+ {}")]
    [InlineData("@keyframes k { 12.5% { top: .5px } to {} }", "@keyframes k { 12.5% { top: .5px } to {} }")]
    [InlineData("/* .x { */ .a /* .y */ {}", "/* .x { */ .a+ /* .y */ {}")]
    [InlineData(".a { content: '} .x {'; } .b {}", ".a+ { content: '} .x {'; } .b+ {}")]
    [InlineData(@"[t='\'.x'].a {}", @"[t='\'.x'].a+ {}")]
    [InlineData(".a { background: url(img/x.y.png;{) } .b {}", ".a+ { background: url(img/x.y.png;{) } .b+ {}")]
    [InlineData(".a { background: url('x.png}') } .b {}", ".a+ { background: url('x.png}') } .b+ {}")]
    [InlineData(".a { background: url( data:a/*b ) } .b {}", ".a+ { background: url( data:a/*b ) } .b+ {}")]
    [InlineData(".a { filter: progid:Some.Filter(x.y) }", ".a+ { filter: progid:Some.Filter(x.y) }")]
    [InlineData(":root { --x: { .y {} }; --z: .5; } .a {}", ":root { --x: { .y {} }; --z: .5; } .a+ {}")]
    public void Other_dots_stay(string css, string expected) => Expect(css, expected);

    [Theory]
    [InlineData(":global(.x) .a {}", ".x .a+ {}")]
    [InlineData(".a:global(.x:not(.y)), .b {}", ".a+.x:not(.y), .b+ {}")]
    [InlineData(".a { :global(.x) & {} }", ".a+ { .x & {} }")]
    [InlineData(":global-ish(.a) {}", ":global-ish(.a+) {}")]
    public void Global_names_stay(string css, string expected) => Expect(css, expected);

    /// <summary>As while typing. It mustn't throw or loop.</summary>
    [Fact]
    public void Every_beginning_of_a_file_is_accepted()
    {
        const string css = "@scope (.a) { .b\\31 :global(.c, 'd\\'') { x: url( \"e\" ) url(f\\)g); --h: {i} } } /* j */ .k";
        for (var length = 0; length <= css.Length; length++) Assert.StartsWith(css[..Math.Min(length, 9)], new CssModule(css[..length]).AddSuffix(""));
    }

    [Theory]
    [InlineData(@"md\:flex", "md:flex")]
    [InlineData(@"\31 0", "10")]
    [InlineData(@"\1F600x", "😀x")]
    [InlineData(@"\0", "\uFFFD")]
    public void Escapes(string written, string name) => Assert.Equal(name, Assert.Single(new CssModule($".{written} {{}}").Classes).Name);

    [Fact]
    public void A_suffix_depends_on_the_project_and_the_path_within_it()
    {
        var suffix = CssFiles.Suffix("App", CssFiles.RelativePath(@"C:\src\App\", @"c:\src\App\Pages\A.module.css"));
        Assert.Matches("^_[0-9a-z]{6}$", suffix);
        Assert.Equal(suffix, CssFiles.Suffix("App", CssFiles.RelativePath("/home/app", "/home/app/Pages/A.module.css")));
        Assert.NotEqual(suffix, CssFiles.Suffix("App", "A.module.css"));
        Assert.NotEqual(suffix, CssFiles.Suffix("Lib", "Pages/A.module.css"));
    }

    private static void Expect(string css, string expected) => Assert.Equal(expected, new CssModule(css).AddSuffix("+"));
}
