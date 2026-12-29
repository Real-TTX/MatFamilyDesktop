using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Core.Server;

public sealed record DeviceStart(string DeviceCode, string UserCode, string VerificationUrl, int Interval, int ExpiresIn);
public sealed record DeviceKey(string Token, string AccountName);

/// <summary>MatFamily has answered, and the answer is no. <see cref="Exception.Message"/> is its sentence for the person, <see cref="Field"/> the field it is about.</summary>
public sealed class FamilyException(string code, string message, HttpStatusCode status, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    /// <summary>This computer was signed out at the server; nothing goes on before it is connected again.</summary>
    public bool IsSignedOut => status == HttpStatusCode.Unauthorized;
    public bool IsMissing => status == HttpStatusCode.NotFound;
}

/// <summary>The API of MatFamily for apps (/api/apps/v1, docs/APP-API.md there).</summary>
public sealed class FamilyClient(HttpClient http, string server, string? token)
{
    /// <summary>This program as MatFamily knows it.</summary>
    public const string Name = "matfamily-desktop";
    private const string Base = "/api/apps/v1/";
    private readonly string _server = Normalize(server);

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new ClockConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>What a person types, as an address: without a scheme it is https.</summary>
    public static string Normalize(string address)
    {
        var text = address.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" && url.Host.Length > 0
            ? url.GetLeftPart(UriPartial.Path).TrimEnd('/') : throw new ArgumentException(T("Das ist keine gültige Adresse.", "This is not a valid address."), nameof(address));
    }

    public Task<DeviceStart> StartAsync(string deviceName, CancellationToken cancellationToken) => SendAsync<DeviceStart>(HttpMethod.Post, "device/start", new { client = Name, deviceName }, cancellationToken);

    /// <returns>Null as long as nobody has said yes.</returns>
    public async Task<DeviceKey?> PollAsync(string deviceCode, CancellationToken cancellationToken)
    {
        try { return await SendAsync<DeviceKey>(HttpMethod.Post, "device/poll", new { deviceCode }, cancellationToken); }
        catch (FamilyException exception) when (exception.Code == "authorization_pending") { return null; }
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => SendAsync(HttpMethod.Post, "device/logout", null, cancellationToken);

    /// <summary>The answer as it came: what is shown is also kept for the next start and for the time without a connection.</summary>
    public async Task<byte[]> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(HttpMethod.Get, path, null, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(method, path, ContentOf(body), cancellationToken);
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(method, path, ContentOf(body), cancellationToken);
        return Read<T>(await response.Content.ReadAsByteArrayAsync(cancellationToken), response.StatusCode);
    }

    public static T Read<T>(byte[] answer, HttpStatusCode status = HttpStatusCode.OK)
    {
        try { return JsonSerializer.Deserialize<T>(answer, Json) ?? throw NotMatFamily(status); }
        catch (JsonException) { throw NotMatFamily(status); }
    }

    private static HttpContent? ContentOf(object? body) => body is null ? null : body as HttpContent ?? JsonContent.Create(body, body.GetType(), options: Json);

    /// <summary>Hears every change somebody makes in a circle of the person, until the connection ends.</summary>
    /// <param name="open">The line is there.</param>
    public async Task ListenAsync(Action open, Action changed, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, "live");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await ProblemAsync(response, cancellationToken);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
        open();
        while (true)
        {
            // A word comes at least every 25 seconds; a line that says nothing for a minute is dead.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            string? line;
            try { line = await reader.ReadLineAsync(limit.Token); }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new HttpRequestException("The line is silent.", exception); }
            if (line is null) return;
            if (line == "event: changed") changed();
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, _server + Base + path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.AcceptLanguage.ParseAdd(T("de", "en"));
        return request;
    }

    private async Task<HttpResponseMessage> AskAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(content is MultipartFormDataContent ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(30));
        using var request = Request(method, path);
        request.Content = content;
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, limit.Token); }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new HttpRequestException("MatFamily does not answer.", exception); }
        if (response.IsSuccessStatusCode) return response;
        using (response) throw await ProblemAsync(response, cancellationToken);
    }

    private static async Task<Exception> ProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // What stands in front of MatFamily answers for it while it starts or is away.
        if (response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout) return new HttpRequestException("MatFamily is away.");
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, cancellationToken);
            return new FamilyException(problem.GetProperty("error").GetString() ?? "", problem.GetProperty("message").GetString() ?? "", response.StatusCode, problem.TryGetProperty("field", out var field) ? field.GetString() : null);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or NotSupportedException) { return NotMatFamily(response.StatusCode); }
    }

    private static FamilyException NotMatFamily(HttpStatusCode status) =>
        new("unknown", T($"Unter dieser Adresse antwortet kein MatFamily (HTTP {(int)status}).", $"No MatFamily answers at this address (HTTP {(int)status})."), status == HttpStatusCode.Unauthorized ? HttpStatusCode.Forbidden : status);

    /// <summary>A form with pictures (multipart/form-data).</summary>
    public static MultipartFormDataContent Form(IEnumerable<KeyValuePair<string, string>> fields, IEnumerable<KeyValuePair<string, Picture>> pictures)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        foreach (var (name, picture) in pictures)
        {
            var part = new ByteArrayContent(picture.Data);
            part.Headers.ContentType = new MediaTypeHeaderValue(TypeOf(picture.Data));
            form.Add(part, name, "photo");
        }
        return form;
    }

    private static string TypeOf(byte[] data) => data is [0x89, 0x50, ..] ? "image/png" : data is [0x52, 0x49, 0x46, 0x46, ..] ? "image/webp" : data is [0x47, 0x49, 0x46, ..] ? "image/gif" : "image/jpeg";

    /// <summary>"17:00", the way the server writes a time.</summary>
    private sealed class ClockConverter : JsonConverter<TimeOnly>
    {
        public override TimeOnly Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            TimeOnly.TryParseExact(reader.GetString(), ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : throw new JsonException();
        public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString("HH:mm", CultureInfo.InvariantCulture));
    }
}
