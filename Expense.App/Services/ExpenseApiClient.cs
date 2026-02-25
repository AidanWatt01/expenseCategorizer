using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using Expense.App.Models;

namespace Expense.App.Services;

public sealed class ExpenseApiClient(HttpClient httpClient)
{
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(750),
        TimeSpan.FromMilliseconds(1500)
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient = httpClient;

    public async Task<CsvPreviewResponse> PreviewCsvAsync(Stream fileStream, string fileName, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        form.Add(fileContent, "file", fileName);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsync("api/import/preview", form, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<CsvPreviewResponse>(response, cancellationToken);
    }

    public async Task<ImportResultResponse> ImportCsvAsync(Stream fileStream, string fileName, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        form.Add(fileContent, "file", fileName);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsync("api/import/csv", form, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<ImportResultResponse>(response, cancellationToken);
    }

    public async Task<TransactionsPageResponse> GetTransactionsAsync(
        string? filter,
        double? minScore,
        double? maxScore,
        string? category,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };

        if (!string.IsNullOrWhiteSpace(filter)) query.Add($"filter={Uri.EscapeDataString(filter)}");
        if (minScore.HasValue) query.Add($"minScore={minScore.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (maxScore.HasValue) query.Add($"maxScore={maxScore.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(category)) query.Add($"category={Uri.EscapeDataString(category)}");
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync($"api/transactions?{string.Join("&", query)}", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<TransactionsPageResponse>(response, cancellationToken);
    }

    public async Task<TransactionActionResponse> LabelTransactionAsync(int transactionId, string category, string? changedBy, CancellationToken cancellationToken = default)
    {
        var request = new LabelTransactionRequest(category, changedBy);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsJsonAsync($"api/transactions/{transactionId}/label", request, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<TransactionActionResponse>(response, cancellationToken);
    }

    public async Task<BulkActionResponse> BulkLabelAsync(IReadOnlyCollection<int> ids, string category, string? changedBy, CancellationToken cancellationToken = default)
    {
        var request = new BulkLabelRequest(ids, category, changedBy);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsJsonAsync("api/transactions/bulk/label", request, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<BulkActionResponse>(response, cancellationToken);
    }

    public async Task<BulkActionResponse> BulkConfirmAsync(IReadOnlyCollection<int> ids, string? changedBy, CancellationToken cancellationToken = default)
    {
        var request = new BulkConfirmRequest(ids, changedBy);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsJsonAsync("api/transactions/bulk/confirm", request, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<BulkActionResponse>(response, cancellationToken);
    }

    public async Task<UndoActionResponse> UndoActionAsync(string actionGroupId, string? changedBy, CancellationToken cancellationToken = default)
    {
        var request = new UndoActionRequest(changedBy);

        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsJsonAsync($"api/transactions/actions/{Uri.EscapeDataString(actionGroupId)}/undo", request, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<UndoActionResponse>(response, cancellationToken);
    }

    public async Task<PredictMissingResponse> PredictMissingAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsync("api/transactions/predict-missing", null, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<PredictMissingResponse>(response, cancellationToken);
    }

    public async Task<TrainModelResponse> TrainModelAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsync("api/model/train", null, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<TrainModelResponse>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<ModelVersionResponse>> GetModelVersionsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/model/versions", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<ModelVersionResponse>>(response, cancellationToken);
    }

    public async Task ActivateModelAsync(int modelId, CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsync($"api/model/versions/{modelId}/activate", null, token),
            allowRetry: false,
            cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<PredictionResult> PredictAsync(string description, float amount, CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.PostAsJsonAsync("api/predict", new { description, amount }, token),
            allowRetry: false,
            cancellationToken);

        return await ReadJsonAsync<PredictionResult>(response, cancellationToken);
    }

    public async Task<LatestModelMetricsResponse> GetModelMetricsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/metrics/model", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<LatestModelMetricsResponse>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<MonthlySpendItem>> GetMonthlySpendByCategoryAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/insights/monthly-spend-by-category", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<MonthlySpendItem>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<MerchantSpendItem>> GetTopMerchantsAsync(int top = 10, CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync($"api/insights/top-merchants?top={top}", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<MerchantSpendItem>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<UnusualSpendItem>> GetUnusualSpendAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/insights/unusual-spend", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<UnusualSpendItem>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<ModelQualityItem>> GetModelQualityAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/insights/model-quality", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<ModelQualityItem>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<CategoryQualityResponse>> GetCategoryQualityAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithPoliciesAsync(
            token => _httpClient.GetAsync("api/metrics/model/category-quality", token),
            allowRetry: true,
            cancellationToken);

        return await ReadJsonAsync<IReadOnlyList<CategoryQualityResponse>>(response, cancellationToken);
    }

    public string GetExportCategorizedCsvUrl(bool includeUncategorized = false)
    {
        return new Uri(_httpClient.BaseAddress!, $"api/transactions/export/csv?includeUncategorized={includeUncategorized.ToString().ToLowerInvariant()}").ToString();
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken);

        var payload = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        if (payload is null)
        {
            throw new InvalidOperationException("API returned an empty response.");
        }

        return payload;
    }

    private async Task<HttpResponseMessage> SendWithPoliciesAsync(
        Func<CancellationToken, Task<HttpResponseMessage>> sender,
        bool allowRetry,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var response = await sender(cancellationToken);
                if (!allowRetry || !ShouldRetry(response) || attempt >= RetryDelays.Length)
                {
                    return response;
                }

                response.Dispose();
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (!allowRetry || attempt >= RetryDelays.Length)
                {
                    throw new TimeoutException(
                        $"The API request timed out after {_httpClient.Timeout.TotalSeconds:F0}s. Ensure Expense.Api is running at {_httpClient.BaseAddress}.",
                        ex);
                }
            }
            catch (HttpRequestException ex)
            {
                if (!allowRetry || attempt >= RetryDelays.Length)
                {
                    throw new InvalidOperationException(
                        $"Could not reach the API at {_httpClient.BaseAddress}. Ensure Expense.Api is running.",
                        ex);
                }
            }

            if (!allowRetry || attempt >= RetryDelays.Length)
            {
                throw new InvalidOperationException("API request failed.");
            }

            await Task.Delay(RetryDelays[attempt], cancellationToken);
        }
    }

    private static bool ShouldRetry(HttpResponseMessage response)
    {
        return response.StatusCode is
            HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests ||
            (int)response.StatusCode >= 500;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var details = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new InvalidOperationException(string.IsNullOrWhiteSpace(details)
            ? $"API request failed ({(int)response.StatusCode} {response.ReasonPhrase})."
            : NormalizeErrorMessage(details));
    }

    private static string NormalizeErrorMessage(string raw)
    {
        var text = raw.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return "The request failed.";
        }

        if (text.StartsWith('\"') && text.EndsWith('\"'))
        {
            try
            {
                var unwrapped = JsonSerializer.Deserialize<string>(text);
                if (!string.IsNullOrWhiteSpace(unwrapped))
                {
                    return unwrapped;
                }
            }
            catch
            {
                // Ignore and fall back to raw content.
            }
        }

        if (text.StartsWith('{') && text.EndsWith('}'))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;

                if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString() ?? "The request failed.";
                }

                if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString() ?? "The request failed.";
                }

                if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                {
                    return title.GetString() ?? "The request failed.";
                }
            }
            catch
            {
                // Ignore and fall back to raw content.
            }
        }

        return text;
    }
}
