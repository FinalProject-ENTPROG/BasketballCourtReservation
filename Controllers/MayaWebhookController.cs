
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using firstASP.Data;

namespace firstASP.Controllers
{
    [AllowAnonymous]
    [ApiController]
    [Route("webhooks/maya")]
    public class MayaWebhookController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<MayaWebhookController> _logger;

        public MayaWebhookController(
            ApplicationDbContext context,
            ILogger<MayaWebhookController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private const string Key1 = """
        -----BEGIN PUBLIC KEY-----
        MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAjNkSX6p+goDPaPAYuTzT
        zKTCBeLhh8FkPMbZxDKTUxF93dOwiC7jsdx7KyopupeLosiVlbs+gpAJ7XBQP/Ex
        giyzXC9TljpyvkUQfyRPMAMKq+BzxdUliTl6hgrLBsH28CP5FuPHCsfxDXe7mDtv
        9H4mP3SKO0HfkZ45tudxD9CWbwWK7KEaK7Rv9fI1Dp/KPT+9plstU+CPNKaxJjGR
        KGuxW2AOCabSD0cTZNXki+K51mNoma7Mj1HMhnsR68FGJvCqk1qWsr3q8+EUMVPB
        MX+5nKATfZYGvxg4ytzT8pnEVeWl6phYKviB9aVVwurh1gDJB4rlQIDAQAB
        -----END PUBLIC KEY-----
        """;

        private const string Key2 = """
        -----BEGIN PUBLIC KEY-----
        MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAp14gezqq4dGWu7EZ7BHx
        8wD3y1hqxwQR7UYPXtXJP+WngN4wqwatjsnQaRGnmdPRG8VEzUzw9PlR7t7P24uW
        +J08xBrtTVouD2MKglcIcy13rt1XL79zr/LIAFMFI6f4O8/OQi1xsGsZ6xarD+wl
        OQKG4W66I3yp2jNAbge25eSPuo0BNqPWvebMcIYJu4f3Fxu1eDgeM6zCEqLc6+jX
        cNTP/zFHCvQaiIlLOqfgXDRPBcHPPZ2qcB99UVPAHXBKsKdtBB2w2qT2l99MlTAB
        iRy+IKtVQcQyRP7T8blegO25x35G2CZ3VCKPkmUen3eXQ4+r5fVlzEIBSfNvBwT9
        jQIDAQAB
        -----END PUBLIC KEY-----
        """;

        [HttpPost]
        public async Task<IActionResult> Receive(
            [FromBody] JsonElement payload)
        {
            string? signatureHeader =
                Request.Headers["X-Maya-Webhook-Signature"];

            string? timestampHeader =
                Request.Headers["X-Maya-Webhook-Timestamp"];

            if (string.IsNullOrWhiteSpace(signatureHeader) ||
                !long.TryParse(timestampHeader, out long timestamp))
            {
                return Unauthorized();
            }

            // Check the webhook timestamp.
            long currentTime =
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (Math.Abs(currentTime - timestamp) > 300000)
                return Unauthorized();

            // Extract nonce and signature.
            string? nonce = null;
            string? signature = null;

            foreach (string part in signatureHeader.Split(','))
            {
                string[] pair = part.Split('=', 2);

                if (pair.Length != 2)
                    continue;

                if (pair[0].Trim() == "nonce")
                    nonce = pair[1].Trim();

                if (pair[0].Trim() == "v1")
                    signature = pair[1].Trim();
            }

            if (string.IsNullOrWhiteSpace(nonce) ||
                string.IsNullOrWhiteSpace(signature))
            {
                return Unauthorized();
            }

            // Verify Maya's signature before processing payment.
            if (!VerifySignature(payload, nonce, signature))
                return Unauthorized();

            string? paymentId = GetString(payload, "id");

            string? status =
                GetString(payload, "paymentStatus") ??
                GetString(payload, "status");

            if (string.IsNullOrWhiteSpace(paymentId) ||
                string.IsNullOrWhiteSpace(status))
            {
                return BadRequest();
            }

            // We only mark successful payments as paid.
            if (status != "PAYMENT_SUCCESS")
                return Ok();

            // Find the reservation using Maya's payment ID.
            var reservation = await _context.Reservation
                .FirstOrDefaultAsync(r =>
                    r.PaymentReference == paymentId);

            if (reservation == null)
            {
                _logger.LogWarning(
                    "No reservation found for Maya payment {PaymentId}",
                    paymentId);

                return Ok();
            }

            // Read the payment amount and currency.
            if (!TryGetAmount(payload, out decimal paidAmount))
                return BadRequest();

            string? currency = GetString(payload, "currency");

            decimal expectedAmount =
                reservation.PricePerHour * reservation.Hours;

            if (currency != "PHP" || paidAmount != expectedAmount)
            {
                _logger.LogWarning(
                    "Payment amount mismatch for reservation {Id}",
                    reservation.Id);

                return BadRequest();
            }

            // Avoid processing an already-paid reservation again.
            if (reservation.PaymentStatus != "Paid")
            {
                reservation.PaymentStatus = "Paid";

                await _context.SaveChangesAsync();
            }

            _logger.LogInformation(
                "Maya payment verified for reservation {Id}",
                reservation.Id);

            return Ok();
        }

        private static string? GetString(
            JsonElement payload,
            string property)
        {
            if (!payload.TryGetProperty(
                property, out var element))
                return null;

            return element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;
        }

        private static bool TryGetAmount(
            JsonElement payload,
            out decimal amount)
        {
            amount = 0;

            if (payload.TryGetProperty(
                "amount", out var amountElement) &&
                amountElement.TryGetDecimal(out amount))
            {
                return true;
            }

            if (payload.TryGetProperty(
                    "totalAmount", out var totalAmount) &&
                totalAmount.ValueKind == JsonValueKind.Object &&
                totalAmount.TryGetProperty(
                    "value", out var valueElement) &&
                valueElement.TryGetDecimal(out amount))
            {
                return true;
            }

            return false;
        }

        private static bool VerifySignature(
            JsonElement payload,
            string nonce,
            string signature)
        {
            var fields = new List<string>();

            Flatten(payload, "", fields);

            fields.Sort(StringComparer.Ordinal);

            string signedText =
                string.Join("&", fields) + "&nonce=" + nonce;

            byte[] data = Encoding.UTF8.GetBytes(signedText);

            byte[] signatureBytes;

            try
            {
                signatureBytes =
                    Convert.FromHexString(signature);
            }
            catch
            {
                return false;
            }

            foreach (string publicKey in new[] { Key1, Key2 })
            {
                try
                {
                    using RSA rsa = RSA.Create();

                    rsa.ImportFromPem(publicKey);

                    if (rsa.VerifyData(
                        data,
                        signatureBytes,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pkcs1))
                    {
                        return true;
                    }
                }
                catch
                {
                    // Try the next Maya public key.
                }
            }

            return false;
        }

        private static void Flatten(
            JsonElement element,
            string prefix,
            List<string> fields)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    string name = string.IsNullOrEmpty(prefix)
                        ? property.Name
                        : prefix + "." + property.Name;

                    FlattenValue(property.Value, name, fields);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                int index = 0;

                foreach (var item in element.EnumerateArray())
                {
                    string name = $"{prefix}.{index}";
                    FlattenValue(item, name, fields);
                    index++;
                }
            }
        }

        private static void FlattenValue(
            JsonElement value,
            string name,
            List<string> fields)
        {
            if (value.ValueKind == JsonValueKind.Null ||
                value.ValueKind == JsonValueKind.Undefined)
                return;

            if (value.ValueKind == JsonValueKind.String &&
                string.IsNullOrEmpty(value.GetString()))
                return;

            if (value.ValueKind == JsonValueKind.Object)
            {
                if (!value.EnumerateObject().Any())
                    return;

                Flatten(value, name, fields);
                return;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                if (value.GetArrayLength() == 0)
                    return;

                Flatten(value, name, fields);
                return;
            }

            fields.Add(name + "=" + value.ToString());
        }
    }
}
