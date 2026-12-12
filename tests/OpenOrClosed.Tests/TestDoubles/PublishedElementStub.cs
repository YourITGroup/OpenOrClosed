using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace OpenOrClosed.Tests.TestDoubles;

/// <summary>
/// Builds an <see cref="IPublishedElement"/> exposing only the named sibling properties, each
/// returning a fixed value whatever the culture or segment asked for.
/// </summary>
internal static class PublishedElementStub
{
    internal static IPublishedElement For(params (string alias, object? value, bool variesByCulture)[] properties)
    {
        var element = Substitute.For<IPublishedElement>();

        foreach (var (alias, value, variesByCulture) in properties)
        {
            var propertyType = Substitute.For<IPublishedPropertyType>();
            propertyType.Variations.Returns(variesByCulture ? ContentVariation.Culture : ContentVariation.Nothing);

            var property = Substitute.For<IPublishedProperty>();
            property.PropertyType.Returns(propertyType);
            property.GetValue(Arg.Any<string?>(), Arg.Any<string?>()).Returns(value);

            element.GetProperty(alias).Returns(property);
        }

        return element;
    }
}
