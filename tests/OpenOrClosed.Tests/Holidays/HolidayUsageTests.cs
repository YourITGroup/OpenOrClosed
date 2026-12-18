using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>Which holiday features stored values use, for telemetry.</summary>
public sealed class HolidayUsageTests : IDisposable
{
    private readonly TempCacheDirectory _temp = new();
    private readonly HolidayUsage _usage;

    public HolidayUsageTests() => _usage = Usage();

    public void Dispose() => _temp.Dispose();

    private HolidayUsage Usage(ListLogger<HolidayUsage>? logger = null) =>
        new(_temp.Cache, logger ?? new ListLogger<HolidayUsage>());

    private static HolidaySchedule Value(string json) => StoredValueJson.Deserialize<HolidaySchedule>(json)!;

    [Fact]
    public void Nothing_recorded_snapshot_is_all_false_and_no_kinds() =>
        _usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, false, false, []));

    [Fact]
    public void A_region_of_its_own_counts()
    {
        _usage.Record(Value("""{"region":"AU/VIC"}"""), defaultRegion: null);

        _usage.Snapshot().Regions.Should().BeTrue();
    }

    [Fact]
    public void A_data_type_default_region_counts_for_a_value_without_one()
    {
        _usage.Record(Value("""{"holidays":[]}"""), defaultRegion: "AU");

        _usage.Snapshot().Regions.Should().BeTrue();
    }

    [Fact]
    public void An_explicit_empty_region_is_not_a_region_even_with_a_default()
    {
        _usage.Record(Value("""{"region":""}"""), defaultRegion: "AU");
        _usage.Record(Value("""{"holidays":[]}"""), defaultRegion: " ");

        _usage.Snapshot().Regions.Should().BeFalse();
    }

    [Fact]
    public void Overrides_references_and_extra_days_are_seen()
    {
        _usage.Record(Value("""{"regionHolidays":[{"id":"christmas","enabled":false}]}"""), null);
        _usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, true, false, false, []));

        _usage.Record(Value("""{"holidays":[{"name":"x","regionHoliday":{"region":"AU","id":"anzac"}}]}"""), null);
        _usage.Snapshot().RegionReferences.Should().BeTrue();
        _usage.Snapshot().ExtraDays.Should().BeFalse();

        _usage.Record(Value("""{"regionHolidays":[{"id":"christmas","daysAfter":1}]}"""), null);
        _usage.Snapshot().ExtraDays.Should().BeTrue();
    }

    [Fact]
    public void Extra_days_before_a_holiday_count()
    {
        _usage.Record(Value("""{"holidays":[{"name":"x","start":"2026-12-24","end":"2026-12-24","daysBefore":2}]}"""), null);

        _usage.Snapshot().ExtraDays.Should().BeTrue();
    }

    [Fact]
    public void Rule_kinds_are_listed_in_the_editors_order()
    {
        _usage.Record(Value("""{"holidays":[{"name":"a","rule":"every 2 weeks since 2026-01-05"}]}"""), null);
        _usage.Record(Value("""{"holidays":[{"name":"b","rule":"easter"},{"name":"c","rule":"easter -2"}]}"""), null);

        _usage.Snapshot().RuleKinds.Should().Equal("easter", "everyWeeks");
    }

    [Fact]
    public void A_reference_with_a_rule_counts_as_a_reference_only()
    {
        _usage.Record(Value("""{"holidays":[{"name":"x","rule":"easter","regionHoliday":{"region":"AU","id":"easter"}}]}"""), null);

        _usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, true, false, []));
    }

    [Fact]
    public void Null_lists_and_entries_are_ignored()
    {
        var record = () =>
        {
            _usage.Record(Value("""{"holidays":null,"regionHolidays":[null]}"""), null);
            _usage.Record(Value("""{"holidays":[null],"regionHolidays":null}"""), null);
            _usage.Record(null, null);
        };

        record.Should().NotThrow();
        _usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, false, false, []));
    }

    [Fact]
    public void Concurrent_records_keep_every_flag()
    {
        string[] values =
        [
            """{"region":"AU"}""",
            """{"regionHolidays":[{"id":"x"}]}""",
            """{"holidays":[{"name":"x","regionHoliday":{"region":"AU","id":"x"}}]}""",
            """{"holidays":[{"name":"x","daysAfter":1}]}""",
            """{"holidays":[{"name":"x","rule":"12-25"}]}""",
            """{"holidays":[{"name":"x","rule":"easter"}]}""",
            """{"holidays":[{"name":"x","rule":"1st monday in June"}]}""",
            """{"holidays":[{"name":"x","rule":"every 2 weeks since 2026-01-05"}]}""",
            """{"holidays":[{"name":"x","rule":"easter P2D"}]}""",
        ];
        var parsed = values.Select(Value).ToArray();

        Parallel.For(0, 1000, i => _usage.Record(parsed[i % parsed.Length], null));

        _usage.Snapshot().Should().BeEquivalentTo(
            new HolidayUsageSnapshot(true, true, true, true, ["date", "easter", "weekday", "everyWeeks", "custom"]),
            options => options.WithStrictOrdering());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"region":"AU"}""")]
    [InlineData("""{"region":"AU","id":" "}""")]
    public void A_reference_without_a_region_and_an_id_is_a_rule_as_the_calendar_reads_it(string reference)
    {
        _usage.Record(Value($$"""{"holidays":[{"name":"x","regionHoliday":{{reference}},"rule":"easter"}]}"""), null);

        _usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, false, false, ["easter"]));
    }

    [Fact]
    public void What_was_used_survives_a_restart()
    {
        _usage.Record(Value("""{"region":"AU","regionHolidays":[{"id":"x","daysAfter":1}],"holidays":[{"name":"a","regionHoliday":{"region":"AU","id":"y"}},{"name":"b","rule":"easter"}]}"""), null);

        Usage().Snapshot().Should().BeEquivalentTo(
            new HolidayUsageSnapshot(true, true, true, true, ["easter"]),
            options => options.WithStrictOrdering());
    }

    [Fact]
    public void A_damaged_usage_file_starts_empty_and_is_rewritten()
    {
        _temp.Write("usage.json", "{ not json");
        var logger = new ListLogger<HolidayUsage>();
        var usage = Usage(logger);

        usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, false, false, []));
        logger.Warnings.Should().ContainSingle();
        usage.Record(Value("""{"region":"AU"}"""), null);
        Usage().Snapshot().Regions.Should().BeTrue();
    }

    [Fact]
    public void Unknown_rule_kinds_in_the_file_are_ignored()
    {
        // Written with a byte order mark, as an editor on Windows saves it.
        _temp.Write("usage.json", """{"overrides":true,"ruleKinds":["easter","someday",null]}""");

        Usage().Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, true, false, false, ["easter"]));
    }

    [Fact]
    public void An_unwritable_folder_still_records_in_memory()
    {
        // A file where the cache folder should be makes every write fail.
        _temp.Write("blocked", "a file, not a folder");
        var logger = new ListLogger<HolidayUsage>();
        var usage = new HolidayUsage(new HolidayCacheDirectory(Path.Combine(_temp.Root, "blocked")), logger);

        usage.Record(Value("""{"region":"AU"}"""), null);

        usage.Snapshot().Regions.Should().BeTrue();
        logger.Warnings.Should().ContainSingle();
    }
}
