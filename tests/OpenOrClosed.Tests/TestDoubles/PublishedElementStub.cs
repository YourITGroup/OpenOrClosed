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
            propertyType.Alias.Returns(alias);
            propertyType.Variations.Returns(variesByCulture ? ContentVariation.Culture : ContentVariation.Nothing);

            var property = Substitute.For<IPublishedProperty>();
            property.Alias.Returns(alias);
            property.PropertyType.Returns(propertyType);
            property.GetValue(Arg.Any<string?>(), Arg.Any<string?>()).Returns(value);

            element.GetProperty(alias).Returns(property);
        }

        return element;
    }

    /// <summary>
    /// Builds an element whose only sibling uses <paramref name="editorAlias"/> and throws if its value
    /// is read: reading an hours property's value runs its converter, which resolves the zone again.
    /// </summary>
    internal static IPublishedElement WithUnreadableSibling(string alias, string editorAlias)
    {
        var element = Substitute.For<IPublishedElement>();

        var propertyType = Substitute.For<IPublishedPropertyType>();
        propertyType.Alias.Returns(alias);
        propertyType.EditorAlias.Returns(editorAlias);
        propertyType.Variations.Returns(ContentVariation.Nothing);

        var property = Substitute.For<IPublishedProperty>();
        property.Alias.Returns(alias);
        property.PropertyType.Returns(propertyType);
        property.GetValue(Arg.Any<string?>(), Arg.Any<string?>())
            .Returns(_ => throw new InvalidOperationException($"'{alias}' ({editorAlias}) must not be read."));

        element.GetProperty(alias).Returns(property);

        return element;
    }
}
