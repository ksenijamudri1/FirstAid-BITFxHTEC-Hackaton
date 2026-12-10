using System.Text.Json.Serialization;

namespace MindCare.Api.Ai;

public sealed record AudioVoiceMetrics(
    [property: JsonPropertyName("speech_detected")] bool SpeechDetected,
    [property: JsonPropertyName("duration_seconds")] double? DurationSeconds,
    [property: JsonPropertyName("pitch_median_hz")] double? PitchMedianHz,
    [property: JsonPropertyName("pitch_range_hz")] double? PitchRangeHz,
    [property: JsonPropertyName("rms_dbfs")] double? RmsDbfs,
    [property: JsonPropertyName("speech_activity_percent")] double? SpeechActivityPercent,
    [property: JsonPropertyName("pause_count")] int PauseCount,
    [property: JsonPropertyName("pause_duration_seconds")] double? PauseDurationSeconds);

public sealed record AudioEmotionAnalysis(string[] Emotions, AudioVoiceMetrics VoiceMetrics);

public interface IAudioEmotionRecognizer
{
    string ModelName { get; }

    Task<AudioEmotionAnalysis> AnalyzeAsync(Stream audio, string fileName, string contentType,
        CancellationToken cancellationToken = default);
}
