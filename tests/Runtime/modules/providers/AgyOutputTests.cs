using TokyoWS.Runtime.Contract;
using TokyoWS.Runtime.Modules.Metering.Domain;
using TokyoWS.Runtime.Modules.Profiles.Contract;
using TokyoWS.Runtime.Modules.Providers.Adapters.Gemini;
using TokyoWS.Runtime.Modules.Providers.Contract;

namespace TokyoWS.Runtime.Modules.Providers.Tests;

public sealed class AgyOutputTests
{
    private static readonly ModelCall Call = new("att_1:call-1", "gemini", "gemini-4-neon", "low", "prompt", "{}", "C:/data/w", AccessMode.ReadOnly, [], TimeSpan.FromMinutes(1), "analyst/analyze");

    [Theory]
    [InlineData("gemini-4-neon", "high", "gemini-4-neon-high")]
    [InlineData("gemini-4-carbon-low", "high", "gemini-4-carbon-low")]
    [InlineData("claude-opus-5-5-high", "low", "claude-opus-5-5-high")]
    public void TheEffortIsAppendedToABaseGeminiModel(string model, string effort, string expected) =>
        Assert.Equal(expected, GeminiCliProvider.ModelId(model, effort));

    [Fact]
    public void TheResultEventGivesTheStructuredOutputAndUsage()
    {
        const string stdout = """
            {"event":"init","conversation_id":"64c7","init":{"model":"gemini-4-neon-low"}}
            {"event":"step_update","step_update":{"step_index":1,"state":"DONE","step_type":"agent_response","text_delta":"{\"n\":2,\"ok\":true}\n"}}
            {"event":"result","result":{"conversation_id":"64c7","status":"SUCCESS","response":"{\"n\":2,\"ok\":true}\n","num_turns":1,"structured_output":{"n":2,"ok":true},"usage":{"input_tokens":11030,"output_tokens":96,"thinking_tokens":77,"cache_read_tokens":0,"total_tokens":11126}}}
            """;

        var response = GeminiCliProvider.Parse(Call, "gemini-4-neon-low", stdout, null, TimeSpan.FromSeconds(5));

        Assert.True(response.Succeeded);
        Assert.Equal("""{"n":2,"ok":true}""", response.StructuredJson);
        Assert.Equal(11030, response.Usage.InputTokens);
        Assert.Equal(173, response.Usage.OutputTokens);
        Assert.Equal("gemini-4-neon-low", response.Usage.Model);
        Assert.Equal(UsageProvenance.Reported, response.Usage.Provenance);
    }

    [Fact]
    public void AnErrorResultIsAFailureWithItsMessage()
    {
        const string stdout = """{"event":"result","result":{"status":"ERROR","response":"","error":"quota exhausted","usage":{"input_tokens":0}}}""";

        var response = GeminiCliProvider.Parse(Call, "gemini-4-neon-low", stdout, "exit 1", TimeSpan.Zero);

        Assert.False(response.Succeeded);
        Assert.Equal("agy failed: quota exhausted", response.Error);
    }

    [Fact]
    public void AgyUsageIsReadForTheGeminiGroupOnly()
    {
        const string text = "Gemini Models\tWeekly Limit Remaining\t57%\t2026-12-08T06:39:37Z\n"
            + "Gemini Models\tFive Hour Limit Remaining\t100%\t2026-12-03T06:27:23Z\n"
            + "Claude and GPT models\tWeekly Limit Remaining\t50%\t2026-12-03T08:21:32Z\n"
            + "Claude and GPT models\tFive Hour Limit Remaining\t100%\t1970-01-01T00:00:00Z\n";

        var (fiveHour, weekly) = QuotaParser.Parse(text, DateTimeOffset.UnixEpoch, "Gemini Models");

        Assert.Equal(0m, fiveHour!.UsedPercent);
        Assert.Equal(43m, weekly!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 6, 39, 37, TimeSpan.Zero), weekly.ResetsAt);
    }
}
