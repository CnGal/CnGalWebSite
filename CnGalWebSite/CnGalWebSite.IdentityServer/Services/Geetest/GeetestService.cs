using CnGalWebSite.Core.Configuration;
using CnGalWebSite.IdentityServer.Models.DataModels.Geetest;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace CnGalWebSite.IdentityServer.Services.Geetest
{
    public class GeetestService : IGeetestService
    {
        private readonly IOptions<GeetestOptions> _options;
        private readonly IHttpClientFactory _httpClientFactory;

        public GeetestService(IOptions<GeetestOptions> options, IHttpClientFactory httpClientFactory)
        {
            _options = options;
            _httpClientFactory = httpClientFactory;
        }

        public GeetestCodeModel GetGeetestCode(GeetestScenario scenario)
        {
            var credential = _options.GetOptional(GeetestOptions.SectionName);
            return new GeetestCodeModel
            {
                Gt = credential.Id,
                Challenge = "",
                Success = "1"
            };
        }

        public bool CheckRecaptcha(HumanMachineVerificationResult model, GeetestScenario scenario)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.LotNumber) || string.IsNullOrWhiteSpace(model.CaptchaOutput) || string.IsNullOrWhiteSpace(model.PassToken) || string.IsNullOrWhiteSpace(model.GenTime))
            {
                return false;
            }

            try
            {
                var credential = _options.GetOptional(GeetestOptions.SectionName);

                // GT4 validation (HTTPS + IHttpClientFactory + System.Text.Json)
                var signToken = HmacSha256HexLower(model.LotNumber, credential.Key);

                var values = new Dictionary<string, string>
                {
                    { "lot_number", model.LotNumber },
                    { "captcha_output", model.CaptchaOutput },
                    { "pass_token", model.PassToken },
                    { "gen_time", model.GenTime },
                    { "sign_token", signToken }
                };

                var client = _httpClientFactory.CreateClient("geetest");
                using var content = new FormUrlEncodedContent(values);
                var url = $"https://gcaptcha4.geetest.com/validate?captcha_id={Uri.EscapeDataString(credential.Id)}";
                using var response = client.PostAsync(url, content).GetAwaiter().GetResult();
                var responseString = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                var resultObj = JsonNode.Parse(responseString);
                return resultObj?["result"]?.GetValue<string>() == "success";
            }
            catch (Exception ex) when (ex is not ConfigurationException)
            {
                return false;
            }
        }

        private static string HmacSha256HexLower(string message, string secret)
        {
            var keyBytes = Encoding.UTF8.GetBytes(secret);
            var messageBytes = Encoding.UTF8.GetBytes(message);
            return Convert.ToHexStringLower(HMACSHA256.HashData(keyBytes, messageBytes));
        }
    }
}
