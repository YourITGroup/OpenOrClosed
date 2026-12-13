using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Tests.TestDoubles;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace OpenOrClosed.Tests.DeliveryApi;

public class TimeZoneDeliveryApiTests
{
    private static readonly TimeZoneConverter Converter = new();

    private static IPublishedPropertyType PropertyType => PropertyTypeStub.For(TimeZonePropertyEditor.EditorAlias);

    private static object? Intermediate(string? source) =>
        Converter.ConvertSourceToIntermediate(null!, PropertyType, source, false);

    [Fact]
    public void IsConverter_MatchesOnlyItsOwnEditorAlias()
    {
        Converter.IsConverter(PropertyType).Should().BeTrue();
        Converter.IsConverter(PropertyTypeStub.For(WeeklyHoursPropertyEditor.EditorAlias)).Should().BeFalse();
    }

    [Fact]
    public void ReturnsTheTrimmedId()
    {
        var inter = Intermediate(" Australia/Sydney ");

        Converter.ConvertIntermediateToObject(null!, PropertyType, PropertyCacheLevel.Element, inter, false)
            .Should().Be("Australia/Sydney");
        Converter.ConvertIntermediateToDeliveryApiObject(null!, PropertyType, PropertyCacheLevel.Element, inter, false, false)
            .Should().Be("Australia/Sydney");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_IsNull(string? source)
    {
        var inter = Intermediate(source);

        Converter.ConvertIntermediateToObject(null!, PropertyType, PropertyCacheLevel.Element, inter, false).Should().BeNull();
        Converter.ConvertIntermediateToDeliveryApiObject(null!, PropertyType, PropertyCacheLevel.Element, inter, false, false)
            .Should().BeNull();
    }

    [Fact]
    public void ValueType_IsString()
    {
        Converter.GetPropertyValueType(PropertyType).Should().Be(typeof(string));
        Converter.GetDeliveryApiPropertyValueType(PropertyType).Should().Be(typeof(string));
    }

    [Fact]
    public void CacheLevel_IsElement()
    {
        Converter.GetPropertyCacheLevel(PropertyType).Should().Be(PropertyCacheLevel.Element);
        Converter.GetDeliveryApiPropertyCacheLevel(PropertyType).Should().Be(PropertyCacheLevel.Element);
    }
}
