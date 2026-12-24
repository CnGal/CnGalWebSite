#nullable enable
using CnGalWebSite.Backend.Common.Swagger;
using CnGalWebSite.Core.Configuration;
using CnGalWebSite.Core.Extensions;
using CnGalWebSite.Core.Helpers;
using CnGalWebSite.Core.Json;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.Extensions;
using CnGalWebSite.Expo.Extensions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using NUnit.Framework;
using Swashbuckle.AspNetCore.SwaggerGen;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CnGalWebSite.UnitTest
{
    [TestFixture]
    public class DependencyOptimizationTests
    {
        [TestCase(null, true)]
        [TestCase(null, false)]
        [TestCase("   ", true)]
        [TestCase("CnGalExpoTicket2024SecretKey!@#", false)]
        public void TicketIdEncryption_WithoutIndependentKeyOnlySupportsAllowedLegacyReads(string? key, bool allowLegacy)
        {
            var tickets = new TicketIdEncryption(key, allowLegacy);
            var configured = new TicketIdEncryption("UnitTest-Strong-Secret-Key-2026!");

            Assert.Throws<ConfigurationException>(() => tickets.EncryptTicketId(42));
            Assert.Throws<ConfigurationException>(() => tickets.GenerateTicketToken(42, 7));
            Assert.That(tickets.DecryptTicketId(configured.EncryptTicketId(42)), Is.Zero);
            Assert.That(tickets.ValidateTicketToken(configured.GenerateTicketToken(42, 7), 42, 7), Is.False);
            Assert.That(tickets.DecryptTicketId(CreateLegacyAesCbcTicketId(42)), Is.EqualTo(allowLegacy ? 42 : 0));
        }

        [Test]
        public void TicketIdEncryption_V2RoundTripAndTamperRejection()
        {
            var tickets = new TicketIdEncryption("UnitTest-Strong-Secret-Key-2026!", allowLegacyFallback: false);

            var encrypted = tickets.EncryptTicketId(123456L);
            Assert.That(encrypted, Does.StartWith("v2."));
            Assert.That(tickets.DecryptTicketId(encrypted), Is.EqualTo(123456L));

            // Tampering with payload must fail GCM authentication and return 0 without throwing
            var tampered = encrypted[..^2] + (encrypted[^2] == 'A' ? 'B' : 'A') + encrypted[^1];
            Assert.That(tickets.DecryptTicketId(tampered), Is.EqualTo(0L));
            Assert.That(tickets.DecryptTicketId("not-valid-base64!!!"), Is.EqualTo(0L));
        }

        [Test]
        public void TicketIdEncryption_LegacyCbcDecryptionFallbackRespectsSwitch()
        {
            var legacyCiphertext = CreateLegacyAesCbcTicketId(98765L);

            var enabled = new TicketIdEncryption("New-Prod-Key-2026!", allowLegacyFallback: true);
            var disabled = new TicketIdEncryption("New-Prod-Key-2026!", allowLegacyFallback: false);
            Assert.That(enabled.DecryptTicketId(legacyCiphertext), Is.EqualTo(98765L));
            Assert.That(disabled.DecryptTicketId(legacyCiphertext), Is.EqualTo(0L));
        }

        [Test]
        public void TicketIdEncryption_SignedTokenRejectsUnsignedAndTamperedTokens()
        {
            var tickets = new TicketIdEncryption("UnitTest-Strong-Secret-Key-2026!");

            var token = tickets.GenerateTicketToken(42L, 7L);
            Assert.That(token, Does.StartWith("v2."));
            Assert.That(tickets.ValidateTicketToken(token, 42L, 7L), Is.True);
            Assert.That(tickets.ValidateTicketToken(token, 43L, 7L), Is.False);
            Assert.That(tickets.ValidateTicketToken(token, 42L, 8L), Is.False);

            // Unsigned legacy-format Base64 token must be rejected
            var forged = Convert.ToBase64String(Encoding.UTF8.GetBytes($"42:7:{DateTime.UtcNow.Ticks}"));
            Assert.That(tickets.ValidateTicketToken(forged, 42L, 7L), Is.False);

            // Tampered signature must be rejected
            var tampered = token[..^2] + (token[^2] == 'A' ? 'B' : 'A') + token[^1];
            Assert.That(tickets.ValidateTicketToken(tampered, 42L, 7L), Is.False);
        }

        [Test]
        public void RequestExtensions_IsMobileBrowserHandlesShortAndNormalUserAgents()
        {
            Assert.That(((string?)null)!.IsMobileBrowser(), Is.False);
            Assert.That("".IsMobileBrowser(), Is.False);
            Assert.That("a".IsMobileBrowser(), Is.False);
            Assert.That("abc".IsMobileBrowser(), Is.False);
            Assert.That("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36".IsMobileBrowser(), Is.False);
            Assert.That("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148".IsMobileBrowser(), Is.True);
        }

        [Test]
        public void ClaimExtensions_UsesStandardJwtClaimNamesWithoutIdentityModel()
        {
            var claims = new[]
            {
                new Claim(JwtClaimNames.Subject, "user-42"),
                new Claim(JwtClaimNames.Name, "CnGalEditor"),
                new Claim(JwtClaimNames.Email, "editor@cngal.org")
            };

            Assert.That(claims.GetUserId(), Is.EqualTo("user-42"));
            var (email, name) = claims.GetExternalUserInfor();
            Assert.That(email, Is.EqualTo("editor@cngal.org"));
            Assert.That(name, Is.EqualTo("CnGalEditor"));
        }

        [Test]
        public void Base64DecodeUrl_BlocksOpenRedirectsAndAllowsValidTargets()
        {
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("/entries/index/1")), Is.EqualTo("/entries/index/1"));
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("https://www.cngal.org/entries/index/1")), Is.EqualTo("https://www.cngal.org/entries/index/1"));
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("//evil.com/phish")), Is.EqualTo("/"));
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("/\\evil.com")), Is.EqualTo("/"));
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("https://www.cngal.org.evil.com/phish")), Is.EqualTo("/"));
            Assert.That(ToolHelper.Base64DecodeUrl(ToolHelper.Base64EncodeUrl("javascript:alert(1)")), Is.EqualTo("/"));

            Assert.That(SdkToolHelper.Base64DecodeUrl(SdkToolHelper.Base64EncodeUrl("//evil.com")), Is.EqualTo("/"));
            Assert.That(SdkToolHelper.Base64DecodeUrl(SdkToolHelper.Base64EncodeUrl("https://www.cngal.org.evil.com")), Is.EqualTo("/"));
            Assert.That(SdkToolHelper.Base64DecodeUrl(SdkToolHelper.Base64EncodeUrl("https://app.cngal.org/home")), Is.EqualTo("https://app.cngal.org/home"));
        }

        [TestCase(null, "/")]
        [TestCase("https://expo.example.org/ticket/1?token=abc#section", "/ticket/1?token=abc")]
        [TestCase("/ticket/1?token=abc%2Bdef", "/ticket/1?token=abc%2Bdef")]
        [TestCase("//example.org/path", "/")]
        [TestCase("/\\example.org/path", "/")]
        [TestCase("https://expo.example.org//example.org/path", "/")]
        [TestCase("https://expo.example.org/a/..//example.org/path", "/")]
        [TestCase("https://expo.example.org/\\example.org", "/")]
        [TestCase("https://expo.example.org/abc\r\ndef", "/")]
        [TestCase("file:///some/path", "/")]
        [TestCase("javascript:alert(1)", "/")]
        public void ExpoAuthentication_ValidatesFinalRedirectPath(string? returnUrl, string expected)
        {
            var properties = LoginLogoutEndpointRouteBuilderExtensions.GetAuthProperties(returnUrl);
            Assert.That(properties.RedirectUri, Is.EqualTo(expected));
        }

        [Test]
        public void ObjectExtensions_ToCsvRowEscapesQuotesCommasAndFormulas()
        {
            var row = new CsvSampleRow
            {
                Title = "Say \"Hi\", friend",
                Formula = "=CMD|' /C calc'!A0",
                Count = 42
            };

            Assert.That(row.ToCsvHeader(), Is.EqualTo("\"标题\",\"公式\",\"Count\""));
            Assert.That(row.ToCsvRow(), Is.EqualTo("\"Say \"\"Hi\"\", friend\",\"'=CMD|' /C calc'!A0\",42"));
        }

        [Test]
        public void ListExtensionAndToolHelper_RandomAndPurgeBehaveCorrectly()
        {
            var empty = new List<int>();
            Assert.DoesNotThrow(() => empty.Random());

            var items = new List<int> { 1, 2, 3, 4, 5 };
            items.Random();
            Assert.That(items, Is.EquivalentTo(new[] { 1, 2, 3, 4, 5 }));

            var additional = new List<BasicEntryInformationAdditional>
            {
                new() { DisplayName = "平台", DisplayValue = "Steam" },
                new() { DisplayName = "平台", DisplayValue = "Switch" },
                new() { DisplayName = "语言", DisplayValue = "中文" }
            };
            additional.Purge();
            Assert.That(additional.Select(x => x.DisplayName), Is.EqualTo(new[] { "平台", "语言" }));
            Assert.That(additional[0].DisplayValue, Is.EqualTo("Steam"));
        }

        [Test]
        public void ServiceCollectionConventionExtensions_RegistersOnlyNonDisposablePublicInterfaces()
        {
            var services = new ServiceCollection();
            services.AddServicesByConvention(
                typeof(SampleConventionService).Assembly,
                t => t == typeof(SampleConventionService),
                ServiceLifetime.Scoped);

            Assert.That(services.Any(d => d.ServiceType == typeof(ISampleConventionService) && d.ImplementationType == typeof(SampleConventionService)), Is.True);
            Assert.That(services.Any(d => d.ServiceType == typeof(IDisposable)), Is.False);
        }

        [Test]
        public void AuthorizeOperationFilter_AddsSecurityOnlyWhenAuthorizeIsEffective()
        {
            var filter = new AuthorizeOperationFilter("oauth2");
            var document = new OpenApiDocument();

            var authOp = new OpenApiOperation { Responses = new OpenApiResponses() };
            var authApiDesc = new ApiDescription
            {
                ActionDescriptor = new ActionDescriptor
                {
                    EndpointMetadata = new List<object> { new AuthorizeAttribute() }
                }
            };
            filter.Apply(authOp, new OperationFilterContext(authApiDesc, null!, null!, document, typeof(DependencyOptimizationTests).GetMethod(nameof(AuthorizeOperationFilter_AddsSecurityOnlyWhenAuthorizeIsEffective))!));
            Assert.That(authOp.Security, Is.Not.Null.And.Count.EqualTo(1));
            Assert.That(authOp.Responses.ContainsKey("401"), Is.True);
            Assert.That(authOp.Responses.ContainsKey("403"), Is.True);

            var anonOp = new OpenApiOperation { Responses = new OpenApiResponses() };
            var anonApiDesc = new ApiDescription
            {
                ActionDescriptor = new ActionDescriptor
                {
                    EndpointMetadata = new List<object> { new AuthorizeAttribute(), new AllowAnonymousAttribute() }
                }
            };
            filter.Apply(anonOp, new OperationFilterContext(anonApiDesc, null!, null!, document, typeof(DependencyOptimizationTests).GetMethod(nameof(AuthorizeOperationFilter_AddsSecurityOnlyWhenAuthorizeIsEffective))!));
            Assert.That(anonOp.Security, Is.Null.Or.Empty);
        }

        [Test]
        public void UtcDateTimeJsonConverter_UsesInvariantCultureAndPreservesUtc()
        {
            var options = new JsonSerializerOptions();
            options.Converters.Add(new UtcDateTimeJsonConverter());
            options.Converters.Add(new UtcNullableDateTimeJsonConverter());

            var utc = new DateTime(2026, 12, 24, 14, 30, 0, DateTimeKind.Utc);
            var json = JsonSerializer.Serialize(utc, options);
            var roundTripped = JsonSerializer.Deserialize<DateTime>(json, options);
            Assert.That(roundTripped, Is.EqualTo(utc));
            Assert.That(roundTripped.Kind, Is.EqualTo(DateTimeKind.Utc));

            var nullJson = JsonSerializer.Serialize<DateTime?>(null, options);
            Assert.That(JsonSerializer.Deserialize<DateTime?>(nullJson, options), Is.Null);
        }

        private static string CreateLegacyAesCbcTicketId(long ticketId)
        {
            var keyBytes = SHA256.HashData(Encoding.UTF8.GetBytes("CnGalExpoTicket2024SecretKey!@#"));
            using var aes = Aes.Create();
            aes.Key = keyBytes;
            aes.GenerateIV();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var encryptor = aes.CreateEncryptor();
            var plainBytes = Encoding.UTF8.GetBytes(ticketId.ToString());
            var cipherBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

            var result = new byte[aes.IV.Length + cipherBytes.Length];
            Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
            Buffer.BlockCopy(cipherBytes, 0, result, aes.IV.Length, cipherBytes.Length);
            return Convert.ToBase64String(result);
        }

        private sealed class CsvSampleRow
        {
            [System.ComponentModel.DataAnnotations.Display(Name = "标题")]
            public string Title { get; set; } = string.Empty;

            [System.ComponentModel.DataAnnotations.Display(Name = "公式")]
            public string Formula { get; set; } = string.Empty;

            public int Count { get; set; }
        }
    }

    public interface ISampleConventionService
    {
    }

    public sealed class SampleConventionService : ISampleConventionService, IDisposable
    {
        public void Dispose()
        {
        }
    }
}
