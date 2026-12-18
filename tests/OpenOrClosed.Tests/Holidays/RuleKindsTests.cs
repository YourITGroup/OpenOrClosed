using System.Text.Json;
using OpenOrClosed.Core.Holidays;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>Holiday rules sorted into the editor's kinds, for telemetry.</summary>
public class RuleKindsTests
{
    private sealed record ContractModel(string Kind);

    private sealed record ContractEntry(ContractModel Model, string Rule);

    public static TheoryData<string, string> ContractRules()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Holidays", "rule-contract.json");
        var entries = JsonSerializer.Deserialize<ContractEntry[]>(
            File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var data = new TheoryData<string, string>();
        foreach (var entry in entries)
        {
            data.Add(entry.Rule, entry.Model.Kind);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ContractRules))]
    public void Every_rule_the_editor_writes_gets_the_editors_kind(string rule, string kind) =>
        RuleKinds.Of(rule).Should().Be(kind);

    [Theory]
    [InlineData("last sunday in every month", "weekday")]
    [InlineData("  easter  ", "easter")]
    [InlineData("1st monday in june", "custom")]
    [InlineData("last monday in June", "custom")]
    [InlineData("funday before 06-01", "custom")]
    [InlineData("monday before 13-01", "custom")]
    [InlineData("easter -2 P4D", "custom")]
    [InlineData("12-25 P2D", "custom")]
    [InlineData("12-25\n", "date")]
    [InlineData("", "custom")]
    public void Anything_else_is_custom_or_its_kind(string rule, string kind) =>
        RuleKinds.Of(rule).Should().Be(kind);

    [Fact]
    public void All_lists_the_kinds_in_the_editors_order() =>
        RuleKinds.All.Should().Equal("date", "easter", "weekday", "everyWeeks", "custom");
}
