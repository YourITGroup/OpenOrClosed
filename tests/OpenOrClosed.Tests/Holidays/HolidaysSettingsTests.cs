using Microsoft.Extensions.Configuration;
using OpenOrClosed.Core.Holidays;

namespace OpenOrClosed.Tests.Holidays;

public class HolidaysSettingsTests
{
    [Fact]
    public void Defaults_MatchTheSpec()
    {
        var settings = new HolidaysSettings();

        settings.Source.Should().Be(HolidayDataSource.Rules);
        settings.RegistryUrl.Should().Be("https://youritgroup.github.io/HolidayRules/");
        settings.RefreshInterval.Should().Be(TimeSpan.FromDays(1));
        settings.Offline.Should().BeFalse();
        settings.RegistryBase.Should().Be(new Uri("https://youritgroup.github.io/HolidayRules/"));
    }

    [Fact]
    public void Binds_FromTheOpenOrClosedHolidaysSection()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenOrClosed:Holidays:Source"] = "Dates",
                ["OpenOrClosed:Holidays:RefreshInterval"] = "06:00:00",
                ["OpenOrClosed:Holidays:Offline"] = "true",
                ["OpenOrClosed:Holidays:RegistryUrl"] = "https://example.test/fork",
            })
            .Build();

        var settings = config.GetSection(HolidaysSettings.SectionName).Get<HolidaysSettings>()!;

        settings.Source.Should().Be(HolidayDataSource.Dates);
        settings.RefreshInterval.Should().Be(TimeSpan.FromHours(6));
        settings.Offline.Should().BeTrue();
        settings.RegistryBase.Should().Be(new Uri("https://example.test/fork/"));
    }
}
