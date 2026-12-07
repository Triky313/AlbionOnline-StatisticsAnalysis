using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace StatisticsAnalysisTool.Aodp;

public sealed record AodpUploadJob(string Topic, string NatsMessage, AodpServer Server, string Identifier, int RecordCount);

public sealed record AodpUploadResult(bool Success, string Error);

public interface IAodpUploader
{
    Task<AodpUploadResult> UploadAsync(AodpUploadJob job, CancellationToken cancellationToken);
}

/// <summary>
/// Proof-of-work HTTP uploader, protocol identical to albiondata-client (client/uploader_http_pow.go).
/// </summary>
public sealed class AodpHttpUploader : IAodpUploader, IDisposable
{
    private const int MaximumWantedLength = 512;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient;

    public AodpHttpUploader(HttpMessageHandler handler = null)
    {
        _httpClient = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
        _httpClient.Timeout = Timeout;
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public static string UserAgent { get; } = $"StatisticsAnalysisTool/{typeof(AodpHttpUploader).Assembly.GetName().Version?.ToString() ?? "0.0.0.0"}";

    public async Task<AodpUploadResult> UploadAsync(AodpUploadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var baseUrl = job.Server.IngestBaseUrl;

        var pow = await GetPowAsync(baseUrl, cancellationToken).ConfigureAwait(false);
        if (pow.Error != null)
        {
            return Fail(pow.Error);
        }

        var solution = AodpPow.Solve(pow.Challenge.Key, pow.Challenge.Wanted, cancellationToken);

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["key"] = pow.Challenge.Key,
            ["solution"] = solution,
            ["serverid"] = job.Server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["natsmsg"] = job.NatsMessage,
            ["identifier"] = job.Identifier
        });

        try
        {
            using var response = await _httpClient.PostAsync($"{baseUrl}/pow/{job.Topic}", form, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return Fail($"HTTP Error while proving pow. returned: {(int) response.StatusCode} ({body})");
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Fail($"Error while proving pow: {e.Message}");
        }

        AodpLog.Info($"Successfully sent ingest request to {baseUrl}");
        return new AodpUploadResult(true, null);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private async Task<(PowChallenge Challenge, string Error)> GetPowAsync(string baseUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync($"{baseUrl}/pow", cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (null, $"Got bad response code: {(int) response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var challenge = JsonSerializer.Deserialize<PowChallenge>(json);
            if (challenge?.Key == null || challenge.Wanted == null
                || challenge.Wanted.Length > MaximumWantedLength
                || challenge.Wanted.Any(c => c is not ('0' or '1')))
            {
                return (null, "Error in parsing Pow Get request: invalid challenge");
            }

            return (challenge, null);
        }
        catch (JsonException e)
        {
            return (null, $"Error in parsing Pow Get request: {e.Message}");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return (null, $"Error in Pow Get request: {e.Message}");
        }
    }

    private static AodpUploadResult Fail(string error)
    {
        AodpLog.Error(error);
        return new AodpUploadResult(false, error);
    }

    private sealed class PowChallenge
    {
        [JsonPropertyName("key")] public string Key { get; set; }
        [JsonPropertyName("wanted")] public string Wanted { get; set; }
    }
}
