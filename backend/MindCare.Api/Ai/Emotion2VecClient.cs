using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MindCare.Api.Ai;

public sealed class Emotion2VecClient(HttpClient httpClient) : IAudioEmotionRecognizer
{
    private static readonly IReadOnlyDictionary<string, string> SerbianLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["angry"] = "ljutnja",
        ["disgusted"] = "gađenje",
        ["fearful"] = "strah",
        ["happy"] = "radost",
        ["neutral"] = "neutralno",
        ["other"] = "drugo",
        ["sad"] = "tuga",
        ["surprised"] = "iznenađenje",
        ["unknown"] = "neizvesno"
    };

    public string ModelName => "emotion2vec_plus_large";

    public async Task<AudioEmotionAnalysis> AnalyzeAsync(Stream audio, string fileName, string contentType,
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var audioContent = new StreamContent(audio);
        audioContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(audioContent, "audio", fileName);

        using var response = await httpClient.PostAsync("analyze", form, cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<Emotion2VecResponse>(cancellationToken);
        if (result?.VoiceMetrics is null)
            throw new InvalidDataException("Emotion2Vec service returned no voice metrics.");
        if (!result.VoiceMetrics.SpeechDetected)
            return new AudioEmotionAnalysis(Array.Empty<string>(), result.VoiceMetrics);
        if (result.Labels is not { Length: > 0 })
            throw new InvalidDataException("Emotion2Vec service returned no emotion labels for detected speech.");

        var labels = result.Labels
            .Select(label => SerbianLabels.TryGetValue(label, out var translated) ? translated : null)
            .Where(label => label is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (labels.Length == 0)
            throw new InvalidDataException("Emotion2Vec service returned unsupported emotion labels.");

        return new AudioEmotionAnalysis(labels, result.VoiceMetrics);
    }

    private sealed record Emotion2VecResponse(
        [property: JsonPropertyName("labels")] string[]? Labels,
        [property: JsonPropertyName("voice_metrics")] AudioVoiceMetrics? VoiceMetrics);
}
