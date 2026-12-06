using TokyoWS.Engine.Modules.Doctor.Contract;
using TokyoWS.Engine.Tests;

namespace TokyoWS.Engine.Modules.Doctor.Tests;

public sealed class EnvironmentDoctorTests
{
    [Fact]
    public async Task DoctorReportsToolsWorkspaceAndConnectorsWithoutThrowing()
    {
        await using var engine = await EngineHarness.CreateAsync();
        var report = engine.Get<IDoctor>().Run();

        Assert.NotEmpty(report.Checks);
        Assert.Contains(report.Checks, check => check.Category == "tools" && check.Name == ".NET SDK");
        Assert.Contains(report.Checks, check => check.Category == "project" && check.Name == "Project database" && check.Status == CheckStatus.Ok);
    }
}
