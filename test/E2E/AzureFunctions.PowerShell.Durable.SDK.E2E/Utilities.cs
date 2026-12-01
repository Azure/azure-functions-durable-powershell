// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

namespace AzureFunctions.PowerShell.Durable.SDK.Tests.E2E
{
    using Newtonsoft.Json;
    using System.Diagnostics;
    using System.Net;
    using System.Net.Http.Headers;

    public static class Utilities
    {
        private static string? SystemKey => Environment.GetEnvironmentVariable("E2E_TEST_DURABLE_SYSTEM_KEY");

        public static HttpClient CreateManagementHttpClient()
        {
            return new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = string.IsNullOrEmpty(SystemKey),
            });
        }

        public static HttpRequestMessage CreateManagementRequest(HttpMethod method, string url)
            => CreateManagementRequest(method, url, Constants.FunctionsHostUrl, SystemKey);

        internal static HttpRequestMessage CreateManagementRequest(
            HttpMethod method,
            string url,
            string functionsHostUrl,
            string? systemKey)
        {
            var target = new Uri(url);
            if (string.IsNullOrEmpty(systemKey))
            {
                return new HttpRequestMessage(method, target);
            }

            var host = new Uri(functionsHostUrl);
            if (!string.Equals(target.GetLeftPart(UriPartial.Authority),
                               host.GetLeftPart(UriPartial.Authority),
                               StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Management headers must not be sent to another origin.");
            }
            if (!target.AbsolutePath.StartsWith("/runtime/webhooks/durabletask/", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Management credentials require a Durable management endpoint.");
            }
            EnsureHttpsOrLoopback(target);

            var request = new HttpRequestMessage(method, target);
            request.Headers.Add("x-functions-key", systemKey);
            return request;
        }

        internal static HttpRequestMessage CreateHttpStartRequest(
            string orchestratorName,
            string queryString,
            string clientRoute,
            string functionsHostUrl,
            string? functionKey)
        {
            var baseUri = new Uri(functionsHostUrl);
            var target = new Uri(baseUri, $"api/{clientRoute}/{orchestratorName}{queryString}");
            if (!string.IsNullOrEmpty(functionKey))
            {
                EnsureHttpsOrLoopback(target);
            }

            var request = new HttpRequestMessage(HttpMethod.Get, target);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));
            if (!string.IsNullOrEmpty(functionKey))
            {
                request.Headers.Add("x-functions-key", functionKey);
            }

            return request;
        }

        private static void EnsureHttpsOrLoopback(Uri uri)
        {
            bool isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            bool isLoopbackHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && uri.IsLoopback;
            if (!isHttps && !isLoopbackHttp)
            {
                throw new InvalidOperationException(
                    "Function keys require HTTPS unless targeting a loopback HTTP endpoint.");
            }
        }

        public static async Task<bool> GetHttpStartResponse(
            string orchestratorName,
            string queryString,
            HttpStatusCode expectedStatusCode,
            string expectedMessage,
            int expectedCode = 0,
            string clientRoute = "orchestrators")
        {
            var response = await GetHttpStartResponse(orchestratorName, queryString, clientRoute);
            if (expectedStatusCode != response.StatusCode && expectedCode != (int)response.StatusCode)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(expectedMessage))
            {
                string actualMessage = await response.Content.ReadAsStringAsync();
                return actualMessage.Contains(expectedMessage);
            }
            return true;
        }

        public static async Task<HttpResponseMessage> GetHttpStartResponse(
            string orchestratorName,
            string queryString = "",
            string clientRoute = "orchestrators")
        {
            string? functionKey = Environment.GetEnvironmentVariable("E2E_TEST_FUNCTION_KEY");
            using var request = CreateHttpStartRequest(
                orchestratorName,
                queryString,
                clientRoute,
                Constants.FunctionsHostUrl,
                functionKey);

            using (var httpClient = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = string.IsNullOrEmpty(functionKey),
            }))
            {
                return await httpClient.SendAsync(request);
            }
        }

        public static async Task<dynamic> GetResponseBodyAsync(HttpResponseMessage response)
        {
            var responseBody = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject(responseBody)!;
        }
    }
}