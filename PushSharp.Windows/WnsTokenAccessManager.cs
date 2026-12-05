using System;
using System.Threading.Tasks;
using System.Net.Http;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using PushSharp.Common;
using Microsoft.Extensions.Logging;
using System.Threading;

namespace PushSharp.Windows
{
    public class WnsAccessTokenManager
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger _logger;
        private string _accessToken = null;
        private readonly SemaphoreSlim _accessTokenSemaphore = new SemaphoreSlim(1, 1);

        public WnsAccessTokenManager (WnsConfiguration configuration, IHttpClientFactory httpClientFactory, ILogger logger)
        {
            Configuration = configuration;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public WnsConfiguration Configuration { get; private set; }

        public async Task<string> GetAccessToken ()
        {
            var accessToken = _accessToken;
            if (_accessToken == null) {

                await _accessTokenSemaphore.WaitAsync().ConfigureAwait(false);

                try
                {
                    if (_accessToken == null)
                    {
                        _logger.LogInformation("Renewing Access Token");
                        await RenewAccessToken().ConfigureAwait(false);
                    }
                    accessToken = _accessToken;
                }
                finally
                {
                    _accessTokenSemaphore.Release();
                }
            }

            return accessToken;
        }

        public async Task InvalidateAccessToken(string currentAccessToken)
        {
            await _accessTokenSemaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_accessToken == currentAccessToken)
                    _accessToken = null;
            }
            finally
            {
                _accessTokenSemaphore.Release();
            }
        }

        async Task RenewAccessToken ()
        {
            _logger.LogInformation("Get access token");

            var p = new Dictionary<string, string> {
                { "grant_type", "client_credentials" },
                { "client_id", Configuration.PackageSecurityIdentifier },
                { "client_secret", Configuration.ClientSecret },
                { "scope", "notify.windows.com" }
            };

            var http = _httpClientFactory.CreateClient();
            var result = await http.PostAsync ("https://login.live.com/accesstoken.srf", new FormUrlEncodedContent (p)).ConfigureAwait(false);
            _logger.LogInformation($"Access token reponse {result.StatusCode} {result.Content?.Headers?.ContentType}");

            var data = await result.Content.ReadAsStringAsync ().ConfigureAwait(false);
            var token = string.Empty;
            var tokenType = string.Empty;

            try {
                var json = JObject.Parse (data);
                token = json.Value<string> ("access_token");
                tokenType = json.Value<string> ("token_type");
                _logger.LogInformation($"Got token type {tokenType}");
            } 
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to decode Access Token");
            }

            if (!string.IsNullOrEmpty (token) && !string.IsNullOrEmpty (tokenType)) {
                _accessToken = token;
            } else {
                _accessToken = null;
                throw new UnauthorizedAccessException ("Could not retrieve access token for the supplied Package Security Identifier (SID) and client secret");
            }
        }
    }
}

