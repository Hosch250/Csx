using Csx.Compiler;

if (args is not [var input, var output, var defaultNamespace])
{
    Console.Error.WriteLine("Usage: Csx.Compiler <input.csxm> <output.g.cs> <default namespace>");
    return 2;
}

try
{
    File.WriteAllText(output, Lowering.Lower(File.ReadAllText(input), Path.GetFileName(input), defaultNamespace));
    return 0;
}
catch (CsxSyntaxException e)
{
    Console.Error.WriteLine($"{input}({e.Line},{e.Column}): error: {e.Message}");
}
catch (InvalidOperationException e)
{
    Console.Error.WriteLine($"{input}: error: {e.Message}");
}
return 1;
