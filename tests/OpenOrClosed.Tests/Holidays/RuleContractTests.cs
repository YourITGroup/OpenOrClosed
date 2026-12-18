using System.Text.Json;
using HolidayRules;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>
/// The rule strings the backoffice editor writes (#91), evaluated by the real engine. The cases live
/// in OpenOrClosed/Client/src/holidays/rule-contract.json, which the client's rule tests read too, so
/// a rule form the editor writes cannot drift from one the engine understands.
/// </summary>
public class RuleContractTests
{
    private sealed record ContractEntry(string Rule, string From, string To, string[] Starts);

    public static TheoryData<string, string, string, string> Cases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Holidays", "rule-contract.json");
        var entries = JsonSerializer.Deserialize<ContractEntry[]>(
            File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var data = new TheoryData<string, string, string, string>();
        foreach (var entry in entries)
        {
            data.Add(entry.Rule, entry.From, entry.To, string.Join(",", entry.Starts));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EditorRule_EvaluatesToTheContractDates(string rule, string from, string to, string starts)
    {
        var result = RuleEvaluator.Evaluate(rule, DateOnly.Parse(from), DateOnly.Parse(to));

        result.Status.Should().Be(RuleStatus.Ok, result.Reason);
        result.Occurrences.Select(o => o.Start.ToString("yyyy-MM-dd")).Should().Equal(starts.Split(','));
    }

    [Fact]
    public void TheContractFile_IsCopiedToTheOutput()
    {
        Cases().Should().HaveCountGreaterThan(10);
    }
}
