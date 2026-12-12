using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.ViewModels;

public class HoursViewModel
{
    [JsonPropertyName("opensAt")]
    public DateTime? OpensAt { get; set; }

    [JsonPropertyName("closesAt")]
    public DateTime? ClosesAt { get; set; }

    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    [JsonPropertyName("byAppointmentOnly")]
    public bool ByAppointmentOnly { get; set; } = false;

    /// <summary>The instant <see cref="OpensAt"/> is in the zone, or null when no zone is configured.</summary>
    [JsonPropertyName("opensAtOffset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? OpensAtOffset { get; set; }

    /// <summary>The instant <see cref="ClosesAt"/> is in the zone, or null when no zone is configured.</summary>
    [JsonPropertyName("closesAtOffset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ClosesAtOffset { get; set; }
}
