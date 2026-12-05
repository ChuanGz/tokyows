using TokyoWS.Runtime.Modules.Tools.Domain;

namespace TokyoWS.Runtime.Modules.Tools.Tests;

public sealed class DiagnosticParserTests
{
    [Fact]
    public void CompilerAndAnalyzerLinesBecomeDiagnosticsOnce()
    {
        const string output = """
            C:\data\w\src\Price.cs(12,17): error CS0103: The name 'rate' does not exist in the current context [C:\data\w\src\Shop.csproj]
            C:\data\w\src\Price.cs(12,17): error CS0103: The name 'rate' does not exist in the current context [C:\data\w\src\Shop.csproj]
            src/app.ts(4,3): error TS2322: Type 'string' is not assignable to type 'number'.
            Build FAILED.
            """;

        var diagnostics = DiagnosticParser.Parse(output);

        Assert.Equal(2, diagnostics.Count);
        Assert.Equal("CS0103", diagnostics[0].Code);
        Assert.Equal(12, diagnostics[0].Line);
        Assert.Equal("TS2322", diagnostics[1].Code);
        Assert.Equal("src/app.ts", diagnostics[1].File);
    }
}
