using Microsoft.Extensions.Logging;
using NSubstitute;
using Umbraco.Cms.Core.Models.PublishedContent;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Tests.TestDoubles;
using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;

namespace OpenOrClosed.Tests.TimeZones;

public class HoursTimeZoneTests
{
    private const string SiblingAlias = "zone";

    private static IPublishedPropertyType PropertyType(string? dataTypeZone, string timeZoneProperty = SiblingAlias)
    {
        var config = new Dictionary<string, object>
        {
            [PreValues.TimeZoneProperty] = timeZoneProperty,
        };

        if (dataTypeZone is not null)
        {
            config[PreValues.TimeZone] = dataTypeZone;
        }

        return PropertyTypeStub.For(StandardHoursPropertyEditor.EditorAlias, config);
    }

    [Fact]
    public void Resolve_NothingConfigured_IsNull()
    {
        var propertyType = PropertyTypeStub.For(StandardHoursPropertyEditor.EditorAlias);

        HoursTimeZone.Resolve(PublishedElementStub.For(), propertyType).Should().BeNull();
    }

    [Fact]
    public void Resolve_DataTypeZoneOnly_UsesIt()
    {
        var resolved = HoursTimeZone.Resolve(PublishedElementStub.For(), PropertyType("Australia/Sydney"));

        resolved!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_PropertyWinsOverDataType()
    {
        var owner = PublishedElementStub.For((SiblingAlias, "Europe/London", false));

        HoursTimeZone.Resolve(owner, PropertyType("Australia/Sydney"))!.Id.Should().Be("Europe/London");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Sydney")]
    [InlineData("Not/AZone")]
    public void Resolve_UnusablePropertyValue_FallsBackToDataType(string? value)
    {
        var owner = PublishedElementStub.For((SiblingAlias, value, false));

        HoursTimeZone.Resolve(owner, PropertyType("Australia/Sydney"))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_PropertyValueIsTrimmed()
    {
        var owner = PublishedElementStub.For((SiblingAlias, " Australia/Sydney ", false));

        HoursTimeZone.Resolve(owner, PropertyType(null))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_WindowsIdThatDotNetResolves_IsAccepted()
    {
        var owner = PublishedElementStub.For((SiblingAlias, "AUS Eastern Standard Time", false));

        var resolved = HoursTimeZone.Resolve(owner, PropertyType(null));

        resolved!.Zone.Should().NotBeNull();
    }

    // The browser only knows IANA ids, so the output names the zone the way the editor does.
    [Fact]
    public void Find_WindowsId_EmitsTheIanaId()
    {
        HoursTimeZone.Find("AUS Eastern Standard Time")!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Find_IanaId_KeepsItAsConfigured()
    {
        HoursTimeZone.Find(" Europe/London ")!.Id.Should().Be("Europe/London");
    }

    [Fact]
    public void Resolve_MissingAlias_FallsBackToDataType()
    {
        HoursTimeZone.Resolve(PublishedElementStub.For(), PropertyType("Australia/Sydney"))!.Id
            .Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_NullOwner_FallsBackToDataType()
    {
        HoursTimeZone.Resolve(null, PropertyType("Australia/Sydney"))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_CultureVariantProperty_FallsBackToDataType()
    {
        var owner = PublishedElementStub.For((SiblingAlias, "Europe/London", true));

        HoursTimeZone.Resolve(owner, PropertyType("Australia/Sydney"))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_UnknownDataTypeZone_IsNullAndDoesNotThrow()
    {
        HoursTimeZone.Resolve(PublishedElementStub.For(), PropertyType("Not/AZone-DataType")).Should().BeNull();
    }

    [Fact]
    public void Find_UnknownId_LogsOnceAcrossCalls()
    {
        // The once-per-id cache is static, so this id must be one no other test uses.
        var logger = Substitute.For<ILogger>();

        HoursTimeZone.Find("Not/AZone-LogOnce", logger).Should().BeNull();
        HoursTimeZone.Find("Not/AZone-LogOnce", logger).Should().BeNull();

        logger.ReceivedWithAnyArgs(1).Log(
            LogLevel.Warning, default, default(object), default, default!);
    }

    // tz-database folder names exist as directories under zoneinfo; probing them must not throw.
    [Theory]
    [InlineData("Europe")]
    [InlineData("Australia")]
    [InlineData("Etc")]
    [InlineData("Australia/")]
    public void Find_TzDatabaseFolderName_IsNullAndDoesNotThrow(string id)
    {
        var find = () => HoursTimeZone.Find(id);

        find.Should().NotThrow().Which.Should().BeNull();
    }

    [Fact]
    public void Resolve_PropertyValueIsTzDatabaseFolder_FallsBackToDataType()
    {
        var owner = PublishedElementStub.For((SiblingAlias, "Australia", false));

        HoursTimeZone.Resolve(owner, PropertyType("Australia/Sydney"))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Find_TzDatabaseFolderName_LogsOnceAcrossCalls()
    {
        // A distinct folder-like id, because the once-per-id cache is static.
        var logger = Substitute.For<ILogger>();

        HoursTimeZone.Find("America/", logger).Should().BeNull();
        HoursTimeZone.Find("America/", logger).Should().BeNull();

        logger.ReceivedWithAnyArgs(1).Log(
            LogLevel.Warning, default, default(object), default, default!);
    }

    // Reading an hours property's value runs its converter, which resolves the zone again: naming one
    // (itself, or another that names this one back) would recurse until the process dies.
    [Theory]
    [InlineData(StandardHoursPropertyEditor.EditorAlias)]
    [InlineData(SpecialHoursPropertyEditor.EditorAlias)]
    [InlineData(WeeklyHoursPropertyEditor.EditorAlias)]
    [InlineData(HolidaysPropertyEditor.EditorAlias)]
    public void Resolve_ZonePropertyIsAnHoursEditor_IsNotReadAndFallsBackToDataType(string editorAlias)
    {
        var owner = PublishedElementStub.WithUnreadableSibling(SiblingAlias, editorAlias);

        HoursTimeZone.Resolve(owner, PropertyType("Australia/Sydney"))!.Id.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void Resolve_ZonePropertyIsItsOwnAlias_IsNotReadAndFallsBackToDataType()
    {
        const string ownAlias = "openingHours";
        var propertyType = PropertyType("Australia/Sydney", timeZoneProperty: ownAlias);
        propertyType.Alias.Returns(ownAlias);
        var owner = PublishedElementStub.WithUnreadableSibling(ownAlias, StandardHoursPropertyEditor.EditorAlias);

        HoursTimeZone.Resolve(owner, propertyType)!.Id.Should().Be("Australia/Sydney");
    }
}
