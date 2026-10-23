using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mawid.IntegrationTests.Support;

public sealed class ApiResult(HttpResponseMessage response, string raw)
{
    public HttpResponseMessage Response { get; } = response;
    public string Raw { get; } = raw;
    public int Status => (int)Response.StatusCode;
    public string? ContentType => Response.Content.Headers.ContentType?.MediaType;

    public T Json<T>() => JsonSerializer.Deserialize<T>(Raw, ApiClient.JsonOptions)!;

    public JsonElement Element => JsonDocument.Parse(Raw).RootElement;

    /// <summary>The problem+json <c>code</c> (null for success responses).</summary>
    public string? Code => ContentType == "application/problem+json" ? Element.GetProperty("code").GetString() : null;

    public string? Header(string name) =>
        Response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault()
        : Response.Content.Headers.TryGetValues(name, out var contentValues) ? contentValues.FirstOrDefault()
        : null;

    public override string ToString() => $"{Status} {ContentType}: {Raw}";
}

/// <summary>Thin JSON client over the in-process server. Carries an optional bearer token.</summary>
public sealed class ApiClient(HttpClient http)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public HttpClient Http { get; } = http;

    public string? AccessToken { get; set; }

    public Task<ApiResult> GetAsync(string path, params (string Name, string Value)[] headers) =>
        SendAsync(HttpMethod.Get, path, null, headers);

    public Task<ApiResult> PostAsync(string path, object? body = null, params (string Name, string Value)[] headers) =>
        SendAsync(HttpMethod.Post, path, body ?? new { }, headers);

    public Task<ApiResult> PutAsync(string path, object? body = null, params (string Name, string Value)[] headers) =>
        SendAsync(HttpMethod.Put, path, body ?? new { }, headers);

    public Task<ApiResult> DeleteAsync(string path, params (string Name, string Value)[] headers) =>
        SendAsync(HttpMethod.Delete, path, null, headers);

    public async Task<ApiResult> SendAsync(
        HttpMethod method, string path, object? body, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            var json = body as string ?? JsonSerializer.Serialize(body, JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        var response = await Http.SendAsync(request);
        return new ApiResult(response, await response.Content.ReadAsStringAsync());
    }
}
