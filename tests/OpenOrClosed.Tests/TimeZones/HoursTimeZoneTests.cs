using Microsoft.Extensions.Logging;
using NSubstitute;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Tests.TestDoubles;
using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;

namespace OpenOrClosed.Tests.TimeZones;

public class HoursTimeZoneTests
{
    private const string SiblingAlias = "zone";

    private static Umbraco.Cms.Core.Models.PublishedContent.IPublishedPropertyType PropertyType(string? dataTypeZone)
    {
        var config = new Dictionary<string, object>
        {
            [PreValues.TimeZoneProperty] = SiblingAlias,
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

        resolved!.Id.Should().Be("AUS Eastern Standard Time");
        resolved.Zone.Should().NotBeNull();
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
}
