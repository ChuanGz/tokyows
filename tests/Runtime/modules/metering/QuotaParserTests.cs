using TokyoWS.Runtime.Modules.Metering.Domain;

namespace TokyoWS.Runtime.Modules.Metering.Tests;

public sealed class QuotaParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void ReadsTheClaudeUsageScreen()
    {
        const string screen = """
            Current session
            █████▌                                             11% used
            Resets 3pm (Europe/Zurich)

            Current week (all models)
            ███                                                6% used
            Resets Dec 9, 9am (Europe/Zurich)

            Current week (Opus)
                                                               0% used
            """;

        var (fiveHour, weekly) = QuotaParser.Parse(screen, Now);

        Assert.Equal(11m, fiveHour!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 15, 0, 0, Now.Offset), fiveHour.ResetsAt);
        Assert.Equal(6m, weekly!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 9, 0, 0, Now.Offset), weekly.ResetsAt);
    }

    [Fact]
    public void ReadsTheCodexStatusLinesAndRollsAPastTimeToTomorrow()
    {
        const string status = "\u001b[1m5h limit:\u001b[0m [██████░░░░] 58% used (resets 09:30)\nWeekly limit: [██░░░░░░░░] 12% used (resets 09:15 on 9 Dec)";

        var (fiveHour, weekly) = QuotaParser.Parse(status, Now);

        Assert.Equal(58m, fiveHour!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 9, 30, 0, Now.Offset), fiveHour.ResetsAt);
        Assert.Equal(12m, weekly!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 9, 15, 0, Now.Offset), weekly.ResetsAt);
    }

    [Fact]
    public void PercentLeftIsConvertedToPercentUsed()
    {
        var (fiveHour, _) = QuotaParser.Parse("5h window: 70% left", Now);

        Assert.Equal(30m, fiveHour!.UsedPercent);
        Assert.Null(fiveHour.ResetsAt);
    }

    [Fact]
    public void TextWithoutQuotaWindowsYieldsNothing()
    {
        var (fiveHour, weekly) = QuotaParser.Parse("Error: /usage is only available in interactive mode", Now);

        Assert.Null(fiveHour);
        Assert.Null(weekly);
    }

    [Fact]
    public void ADateAlreadyPastThisYearRollsToNextYear()
    {
        Assert.Equal(new DateTimeOffset(2027, 1, 2, 0, 0, 0, Now.Offset), QuotaParser.ParseReset("Jan 2", Now));
        Assert.Null(QuotaParser.ParseReset("soon", Now));
    }
}
