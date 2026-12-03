
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace firstASP.Services
{
    public class MayaCheckoutService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;

        private const string MayaBaseUrl =
            "https://pg-sandbox.paymaya.com";

        public MayaCheckoutService(
            HttpClient httpClient,
            IConfiguration configuration)
        {
            _httpClient = httpClient;
            _configuration = configuration;
        }

        private string GetPublicKey()
        {
            var publicKey = _configuration["Maya:PublicKey"];

            if (string.IsNullOrWhiteSpace(publicKey))
            {
                throw new InvalidOperationException(
                    "Maya Public API Key is missing.");
            }

            return publicKey;
        }

        private void SetAuthorization(HttpRequestMessage request)
        {
            var credentials = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(GetPublicKey() + ":"));

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Basic", credentials);
        }

        // Create a Maya checkout session.
        public async Task<(string CheckoutId, string RedirectUrl)>
            CreateCheckoutAsync(
                decimal amount,
                string referenceNumber,
                string description,
                string successUrl,
                string failureUrl,
                string cancelUrl)
        {
            // TEMPORARY DIAGNOSTIC LOGS
            Console.WriteLine("===== MAYA RETURN URL CHECK =====");
            Console.WriteLine("SUCCESS: " + successUrl);
            Console.WriteLine("FAILURE: " + failureUrl);
            Console.WriteLine("CANCEL: " + cancelUrl);
            Console.WriteLine("=================================");

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{MayaBaseUrl}/checkout/v1/checkouts");

            SetAuthorization(request);

            var checkoutData = new
            {
                totalAmount = new
                {
                    value = amount,
                    currency = "PHP"
                },

                requestReferenceNumber = referenceNumber,

                redirectUrl = new
                {
                    success = successUrl,
                    failure = failureUrl,
                    cancel = cancelUrl
                },

                items = new[]
                {
                    new
                    {
                        name = description,
                        quantity = 1,
                        amount = new
                        {
                            value = amount
                        },
                        totalAmount = new
                        {
                            value = amount
                        }
                    }
                }
            };

            request.Content = new StringContent(
                JsonSerializer.Serialize(checkoutData),
                Encoding.UTF8,
                "application/json");

            using var response =
                await _httpClient.SendAsync(request);

            var responseContent =
                await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(
                    "Maya Checkout Error: " + responseContent);
            }

            using var document =
                JsonDocument.Parse(responseContent);

            var root = document.RootElement;

            var checkoutId = root
                .GetProperty("checkoutId")
                .GetString();

            var redirectUrl = root
                .GetProperty("redirectUrl")
                .GetString();

            if (string.IsNullOrWhiteSpace(checkoutId) ||
                string.IsNullOrWhiteSpace(redirectUrl))
            {
                throw new Exception(
                    "Maya did not return the required checkout information.");
            }

            return (checkoutId, redirectUrl);
        }

        // Retrieve the current payment status from Maya.
        public async Task<string> GetPaymentStatusAsync(
            string paymentId)
        {
            if (string.IsNullOrWhiteSpace(paymentId))
            {
                throw new ArgumentException(
                    "Payment ID is required.");
            }

            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{MayaBaseUrl}/payments/v1/payments/{Uri.EscapeDataString(paymentId)}/status");

            SetAuthorization(request);

            using var response =
                await _httpClient.SendAsync(request);

            var responseContent =
                await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(
                    "Maya Payment Status Error: " + responseContent);
            }

            using var document =
                JsonDocument.Parse(responseContent);

            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty(
                    "status", out var statusElement))
            {
                return statusElement.GetString() ?? "UNKNOWN";
            }

            throw new Exception(
                "Maya did not return a payment status.");
        }
    }
}
