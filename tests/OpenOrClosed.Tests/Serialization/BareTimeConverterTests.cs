using System.Text.Json;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.ViewModels;

namespace OpenOrClosed.Tests.Serialization;

/// <summary>
/// Direct tests of the bare-time converters behind <see cref="StoredValueJson"/>. The
/// round-trip through the view models is covered in <see cref="StoredValueJsonTests"/>.
/// </summary>
public class BareTimeConverterTests
{
    private static HoursViewModel ReadHours(string json) =>
        JsonSerializer.Deserialize<HoursViewModel>(json, StoredValueJson.Options)!;

    [Fact]
    public void ReadsAJsonNullAsNoTime()
    {
        ReadHours("""{"opensAt":"09:00:00","closesAt":null}""").ClosesAt.Should().BeNull();
    }

    [Fact]
    public void ReadsAMissingTimeAsNoTime()
    {
        ReadHours("""{"opensAt":"09:00:00"}""").ClosesAt.Should().BeNull();
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public void ReadsAClearedTimeAsNoTime(string stored)
    {
        // Clearing a time input in the editor stores "". Read as default(DateTime) it became
        // midnight once anchored to a date - "closes at 00:00", before the place had even opened.
        ReadHours($$"""{"opensAt":"09:00:00","closesAt":{{stored}}}""").ClosesAt.Should().BeNull();
    }

    [Fact]
    public void ReadsAFullDateTimeUnchanged()
    {
        ReadHours("""{"opensAt":"2026-12-24T08:30:00"}""").OpensAt.Should().Be(new DateTime(2026, 12, 24, 8, 30, 0));
    }

    [Fact]
    public void ReadsADateIntoANonNullableDateTime()
    {
        // SpecialDaysViewModel.Date is a non-nullable DateTime and goes through the same converter.
        var day = JsonSerializer.Deserialize<SpecialDaysViewModel>("""{"date":"2026-12-25"}""", StoredValueJson.Options)!;

        day.Date.Should().Be(new DateTime(2026, 12, 25));
    }

    [Theory]
    [InlineData("\"half past nine\"")]
    [InlineData("930")]
    [InlineData("true")]
    public void RejectsAValueThatIsNeitherADateNorATime(string stored)
    {
        var act = () => ReadHours($$"""{"opensAt":{{stored}}}""");

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void WritesNoTimeAsJsonNull()
    {
        JsonSerializer.Serialize(new HoursViewModel { OpensAt = null }, StoredValueJson.Options)
            .Should().Contain("\"opensAt\":null");
    }

    [Fact]
    public void WritesATimeAsAnIsoDateTimeThatReadsBackTheSame()
    {
        var original = new HoursViewModel { OpensAt = new DateTime(2026, 12, 24, 8, 30, 0) };

        var json = JsonSerializer.Serialize(original, StoredValueJson.Options);

        json.Should().Contain("\"opensAt\":\"2026-12-24T08:30:00\"");
        ReadHours(json).OpensAt.Should().Be(original.OpensAt);
    }
}
