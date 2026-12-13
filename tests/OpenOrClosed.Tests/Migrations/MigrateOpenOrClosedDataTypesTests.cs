using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Migrations.Upgrade;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Migrations;
using Umbraco.Cms.Infrastructure.Serialization;
using MigrationData = OpenOrClosed.Migrations.Upgrade.MigrateOpenOrClosedDataTypes.DataTypeEditorAliasMigrationData;

namespace OpenOrClosed.Tests.Migrations;

public class MigrateOpenOrClosedDataTypesTests
{
    private const string SplitCollectionKey = "migrateDataEditorSplitCollectionData";

    // The parameterless constructor resolves its encoder factory from Umbraco's static service provider.
    private static readonly SystemTextJsonSerializer Serializer = new(new DefaultJsonSerializerEncoderFactory());

    private static MigrationData Entry(int id, string? editorAlias, string? editorUiAlias = null) =>
        new() { DataTypeId = id, EditorAlias = editorAlias, EditorUiAlias = editorUiAlias };

    [Fact]
    public void ResolveUiAliases_MapsBothOfOurEditorsToTheirUi()
    {
        var aliases = MigrateOpenOrClosedDataTypes.ResolveUiAliases(
        [
            Entry(1, StandardHoursPropertyEditor.EditorAlias),
            Entry(2, SpecialHoursPropertyEditor.EditorAlias),
        ]);

        aliases.Should().Equal(new Dictionary<int, string>
        {
            [1] = StandardHoursPropertyEditor.UiEditorAlias,
            [2] = SpecialHoursPropertyEditor.UiEditorAlias,
        });
    }

    [Fact]
    public void ResolveUiAliases_FallsBackToTheUiAliasWhenThatIsWhereOursWasRecorded()
    {
        var aliases = MigrateOpenOrClosedDataTypes.ResolveUiAliases(
            [Entry(7, "Umbraco.Plain.Json", SpecialHoursPropertyEditor.EditorAlias)]);

        aliases.Should().ContainSingle().Which.Should().Be(
            new KeyValuePair<int, string>(7, SpecialHoursPropertyEditor.UiEditorAlias));
    }

    [Fact]
    public void ResolveUiAliases_PrefersTheEditorAliasWhenBothAreOurs()
    {
        var aliases = MigrateOpenOrClosedDataTypes.ResolveUiAliases(
            [Entry(3, StandardHoursPropertyEditor.EditorAlias, SpecialHoursPropertyEditor.EditorAlias)]);

        aliases[3].Should().Be(StandardHoursPropertyEditor.UiEditorAlias);
    }

    [Fact]
    public void ResolveUiAliases_LeavesOutOtherPackagesDataTypes()
    {
        var aliases = MigrateOpenOrClosedDataTypes.ResolveUiAliases(
        [
            Entry(1, "Umbraco.TextBox", "Umb.PropertyEditorUi.TextBox"),
            Entry(2, null, null),
        ]);

        aliases.Should().BeEmpty();
    }

    [Fact]
    public void ResolveUiAliases_IgnoresEditorsThatDidNotExistBeforeVersion17()
    {
        // Weekly Hours and Holidays are new in 17, so no Umbraco 13 site can have one to migrate.
        var aliases = MigrateOpenOrClosedDataTypes.ResolveUiAliases(
        [
            Entry(1, WeeklyHoursPropertyEditor.EditorAlias),
            Entry(2, HolidaysPropertyEditor.EditorAlias),
        ]);

        aliases.Should().BeEmpty();
    }

    [Fact]
    public void MigrationData_ReadsThePascalCaseKeysUmbracoRecords()
    {
        var data = Serializer.Deserialize<MigrationData[]>(
            $$"""[{"DataTypeId":1055,"EditorAlias":"{{StandardHoursPropertyEditor.EditorAlias}}","EditorUiAlias":null}]""");

        data.Should().ContainSingle().Which.Should().BeEquivalentTo(
            Entry(1055, StandardHoursPropertyEditor.EditorAlias));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("""[{"DataTypeId":1,"EditorAlias":"Umbraco.TextBox","EditorUiAlias":"Umb.PropertyEditorUi.TextBox"}]""")]
    public async Task MigrateAsync_LeavesTheDatabaseAloneWhenThereIsNothingOfOursToMigrate(string? splitCollectionData)
    {
        var context = Substitute.For<IMigrationContext>();
        var keyValueService = Substitute.For<IKeyValueService>();
        keyValueService.GetValue(SplitCollectionKey).Returns(splitCollectionData);

        var migration = new MigrateOpenOrClosedDataTypes(
            context, keyValueService, Serializer, NullLogger<MigrateOpenOrClosedDataTypes>.Instance);

        await InvokeMigrateAsync(migration);

        keyValueService.Received(1).GetValue(SplitCollectionKey);
        _ = context.DidNotReceive().Database;
        _ = context.DidNotReceive().SqlContext;
    }

    /// <summary>
    /// <c>MigrateAsync</c> is protected, and the public <c>RunAsync</c> wraps it in scope and
    /// plan bookkeeping that needs a real migration context.
    /// </summary>
    private static Task InvokeMigrateAsync(AsyncMigrationBase migration) =>
        (Task)typeof(MigrateOpenOrClosedDataTypes)
            .GetMethod("MigrateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, null)!;
}
