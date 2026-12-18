using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace OpenOrClosed.Core.Telemetry;

/// <summary>
/// Adds OpenOrClosed to the shared package telemetry report (YourITGroup.PackageTelemetry). It follows the
/// site's Umbraco telemetry level; <c>PackageTelemetry:Packages:OpenOrClosed:Disabled</c> leaves OpenOrClosed
/// out and <c>PackageTelemetry:Disabled</c> switches it all off. See the README's Telemetry section.
/// </summary>
public sealed class TelemetryComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) => builder.AddPackageTelemetry<OpenOrClosedTelemetryProvider>();
}
