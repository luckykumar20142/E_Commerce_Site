using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ECB.Web.Services;

public class RazorpayOptions
{
    public string KeyId { get; set; } = "";
    public string KeySecret { get; set; } = "";
}

public class RazorpayService(IOptions<RazorpayOptions> options, IHttpClientFactory httpFactory, ILogger<RazorpayService> logger)
{
    private readonly RazorpayOptions _options = options.Value;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.KeyId)
        && !_options.KeyId.Contains("placeholder", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(_options.KeySecret)
        && !_options.KeySecret.Contains("placeholder", StringComparison.OrdinalIgnoreCase);

    public string KeyId => _options.KeyId;

    public async Task<string?> CreateOrderAsync(string receipt, decimal amountInr, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            return $"demo_{receipt}";
        }

        var paise = (int)Math.Round(amountInr * 100m, MidpointRounding.AwayFromZero);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.razorpay.com/v1/orders");
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.KeyId}:{_options.KeySecret}"));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", token);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            amount = paise,
            currency = "INR",
            receipt
        }), Encoding.UTF8, "application/json");

        var client = httpFactory.CreateClient(nameof(RazorpayService));
        using var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Razorpay order failed: {Status} {Body}", response.StatusCode, body);
            return null;
        }

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("id").GetString();
    }

    public bool VerifySignature(string orderId, string paymentId, string signature)
    {
        if (!IsConfigured)
        {
            return true;
        }

        var payload = $"{orderId}|{paymentId}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_options.KeySecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        var expected = Convert.ToHexString(hash).ToLowerInvariant();
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant());
        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
