using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.PropertyValueConverters;

public class DataTypeConfigTests
{
    private const string Alias = "removeExpiredHolidays";

    private static bool Read(object? stored, bool fallback = true)
    {
        var configuration = stored is null
            ? new Dictionary<string, object>()
            : new Dictionary<string, object> { [Alias] = stored };

        return DataTypeConfig.Toggle(
            PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias, configuration), Alias, fallback);
    }

    [Theory]
    [InlineData(true)]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("True")]
    public void Toggle_RecognisesEveryShapeATrueToggleHasBeenStoredAs(object stored)
    {
        // Toggles have been persisted as booleans, as 1/0 and as "1"/"0" over the years.
        Read(stored, fallback: false).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData("0")]
    [InlineData("false")]
    [InlineData("")]
    public void Toggle_RecognisesEveryShapeAFalseToggleHasBeenStoredAs(object stored)
    {
        Read(stored, fallback: true).Should().BeFalse();
    }

    [Fact]
    public void Toggle_UsesTheFallbackWhenTheKeyIsAbsent()
    {
        // removeExpiredHolidays defaults to true, unlike the older removeOldDates.
        Read(null, fallback: true).Should().BeTrue();
        Read(null, fallback: false).Should().BeFalse();
    }

    [Fact]
    public void Toggle_UsesTheFallbackWhenThereIsNoConfigurationAtAll()
    {
        DataTypeConfig.Toggle(PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias), Alias, true)
            .Should().BeTrue();
    }

    [Fact]
    public void EditorAliases_AreTheOnesTheClientManifestReferences()
    {
        HolidaysPropertyEditor.EditorAlias.Should().Be("OpenOrClosed.Holidays");
        HolidaysPropertyEditor.UiEditorAlias.Should().Be("OpenOrClosed.PropertyEditorUi.Holidays");
    }

    private static string? ReadText(object? stored)
    {
        var configuration = stored is null
            ? new Dictionary<string, object>()
            : new Dictionary<string, object> { ["timeZone"] = stored };

        return DataTypeConfig.Text(
            PropertyTypeStub.For(StandardHoursPropertyEditor.EditorAlias, configuration), "timeZone");
    }

    [Fact]
    public void Text_ReadsAString() => ReadText("Australia/Sydney").Should().Be("Australia/Sydney");

    [Fact]
    public void Text_ReadsAStringJsonElement()
    {
        var element = System.Text.Json.JsonDocument.Parse("\"Australia/Sydney\"").RootElement;

        ReadText(element).Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Text_TrimsPadding() => ReadText("  Australia/Sydney ").Should().Be("Australia/Sydney");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Text_BlankIsNull(string stored) => ReadText(stored).Should().BeNull();

    [Fact]
    public void Text_AbsentIsNull() => ReadText(null).Should().BeNull();

    [Fact]
    public void Text_reads_a_configuration_dictionary()
    {
        var configuration = new Dictionary<string, object>
        {
            ["plain"] = " AU ",
            ["json"] = System.Text.Json.JsonSerializer.SerializeToElement("NZ"),
            ["blank"] = " ",
            ["number"] = 5,
        };

        DataTypeConfig.Text(configuration, "plain").Should().Be("AU");
        DataTypeConfig.Text(configuration, "json").Should().Be("NZ");
        DataTypeConfig.Text(configuration, "blank").Should().BeNull();
        DataTypeConfig.Text(configuration, "number").Should().BeNull();
        DataTypeConfig.Text(configuration, "missing").Should().BeNull();
        DataTypeConfig.Text((IDictionary<string, object>?)null, "plain").Should().BeNull();
    }
}
