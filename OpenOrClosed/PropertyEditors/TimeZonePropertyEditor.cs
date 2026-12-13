using Umbraco.Cms.Core.PropertyEditors;

namespace OpenOrClosed.Core.PropertyEditors;

[DataEditor(
    EditorAlias,
    ValueType = ValueTypes.String,
    ValueEditorIsReusable = true)]
public class TimeZonePropertyEditor(IDataValueEditorFactory dataValueEditorFactory)
    : DataEditor(dataValueEditorFactory)
{
    internal const string EditorAlias = "OpenOrClosed.TimeZone";
    internal const string UiEditorAlias = "OpenOrClosed.PropertyEditorUi.TimeZone";
}
