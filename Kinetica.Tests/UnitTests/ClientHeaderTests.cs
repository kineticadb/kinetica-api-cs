using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using kinetica;

namespace Kinetica.Tests.UnitTests
{
    /// <summary>
    /// Unit tests for the X-Kinetica-Client HTTP header, by which the client
    /// application and this API identify themselves to the server.
    /// These tests mirror the Python test_gpudb_user_agent.py implementation.
    ///
    /// <para>
    /// These tests do NOT require a database connection - they use the internal
    /// transport-injecting constructor to fully control HTTP behavior.
    /// </para>
    /// </summary>
    [Trait("Category", "Unit")]
    public class ClientHeaderTests
    {
        // Regex pattern for X-Kinetica-Client format validation.
        // Matches: kinetica-api-cs/<version> (<runtime>; <OS>/<release>; <arch>)
        // Environment-specific values (runtime version, OS, release, arch) are flexible.
        private const string BaseClientHeaderPattern =
            @"kinetica-api-cs/[\d.]+ " +
            @"\([^;]+; " +
            @"[^;]+/[^;]+; " +
            @"[^)]+\)";

        // Regex pattern for X-Kinetica-Client with client app info prefix.
        // Matches: <client_name>/<client_version> kinetica-api-cs/...
        private static string ClientHeaderWithClientPattern(string clientName, string clientVersion) =>
            $@"^{Regex.Escape(clientName)}/{Regex.Escape(clientVersion)} {BaseClientHeaderPattern}$";

        // Regex pattern for X-Kinetica-Client without client app info.
        private const string ClientHeaderWithoutClientPattern = @"^" + BaseClientHeaderPattern + @"$";

        #region test_user_agent_format() equivalent tests

        /// <summary>
        /// Test Case: Validate general structure of the base X-Kinetica-Client value.
        /// Mirrors Python: test_user_agent_format() - first test case.
        /// </summary>
        [Fact]
        public void TestClientHeaderFormat_ValidateGeneralStructure()
        {
            var transport = new CapturingHttpTransport();
            var options = new kinetica.Kinetica.Options
            {
                DisableAutoDiscovery = true,
                DisableFailover = true
            };

            var client = new kinetica.Kinetica(
                new List<string> { "http://127.0.0.1:59999" },
                transport,
                options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail - no real server */ }

            Assert.NotNull(transport.CapturedClientHeader);

            // Simple pattern to verify the header starts with expected product/version
            // and contains runtime info - proves the header is what we expect
            var generalPattern = @"^kinetica-api-cs/[.0-9]+ \(.+\)$";
            Assert.Matches(generalPattern, transport.CapturedClientHeader);
        }

        /// <summary>
        /// Test Case: Validate detailed base X-Kinetica-Client format (without client info).
        /// Mirrors Python: test_user_agent_format() - second test case.
        /// </summary>
        [Fact]
        public void TestClientHeaderFormat_ValidateDetailedBaseFormat()
        {
            var transport = new CapturingHttpTransport();
            var options = new kinetica.Kinetica.Options
            {
                DisableAutoDiscovery = true,
                DisableFailover = true
            };

            var client = new kinetica.Kinetica(
                new List<string> { "http://127.0.0.1:59999" },
                transport,
                options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail - no real server */ }

            Assert.NotNull(transport.CapturedClientHeader);
            Assert.Matches(ClientHeaderWithoutClientPattern, transport.CapturedClientHeader);
        }

        /// <summary>
        /// Test Case: Validate X-Kinetica-Client format with client info.
        /// Mirrors Python: test_user_agent_format() - third test case.
        /// </summary>
        [Fact]
        public void TestClientHeaderFormat_ValidateFormatWithClientInfo()
        {
            var transport = new CapturingHttpTransport();
            var clientName = "my-test-app";
            var clientVersion = "2.5.0";

            var options = new kinetica.Kinetica.Options
            {
                ClientName = clientName,
                ClientVersion = clientVersion,
                DisableAutoDiscovery = true,
                DisableFailover = true
            };

            var client = new kinetica.Kinetica(
                new List<string> { "http://127.0.0.1:59999" },
                transport,
                options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail - no real server */ }

            Assert.NotNull(transport.CapturedClientHeader);

            var pattern = ClientHeaderWithClientPattern(clientName, clientVersion);
            Assert.Matches(pattern, transport.CapturedClientHeader);
        }

        /// <summary>
        /// Test Case: Validate format with various client name/version styles.
        /// Mirrors Python: test_user_agent_format() - fourth test case.
        /// </summary>
        [Theory]
        [InlineData("simple-app", "1.0.0")]
        [InlineData("my_app", "0.0.1")]
        [InlineData("App123", "10.20.30")]
        [InlineData("app", "1.0.0-beta")]
        [InlineData("my-long-application-name", "1.0.0-rc1")]
        public void TestClientHeaderFormat_VariousClientStyles(string clientName, string clientVersion)
        {
            var transport = new CapturingHttpTransport();
            var options = new kinetica.Kinetica.Options
            {
                ClientName = clientName,
                ClientVersion = clientVersion,
                DisableAutoDiscovery = true,
                DisableFailover = true
            };

            var client = new kinetica.Kinetica(
                new List<string> { "http://127.0.0.1:59999" },
                transport,
                options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail - no real server */ }

            Assert.NotNull(transport.CapturedClientHeader);

            var pattern = ClientHeaderWithClientPattern(clientName, clientVersion);
            Assert.Matches(pattern, transport.CapturedClientHeader);
        }

        #endregion

        #region test_gpudb_options_client_properties() equivalent tests

        /// <summary>
        /// Test Case: Default values for client_name and client_version are null.
        /// Mirrors Python: test_gpudb_options_client_properties() - first test case.
        /// </summary>
        [Fact]
        public void TestOptionsClientProperties_DefaultValuesAreNull()
        {
            var options = new kinetica.Kinetica.Options();

            Assert.Null(options.ClientName);
            Assert.Null(options.ClientVersion);
        }

        /// <summary>
        /// Test Case: Setting client_name and client_version with valid values.
        /// Mirrors Python: test_gpudb_options_client_properties() - third test case.
        /// </summary>
        [Fact]
        public void TestOptionsClientProperties_SetClientNameAndVersion()
        {
            var options = new kinetica.Kinetica.Options();
            options.ClientName = "my-app";
            options.ClientVersion = "1.0.0";

            Assert.Equal("my-app", options.ClientName);
            Assert.Equal("1.0.0", options.ClientVersion);
        }

        /// <summary>
        /// Test Case: Setting only client_name.
        /// Mirrors Python: test_gpudb_options_client_properties() - fourth test case.
        /// </summary>
        [Fact]
        public void TestOptionsClientProperties_SetOnlyClientName()
        {
            var options = new kinetica.Kinetica.Options();
            options.ClientName = "another-app";

            Assert.Equal("another-app", options.ClientName);
            Assert.Null(options.ClientVersion);
        }

        /// <summary>
        /// Test Case: Setting only client_version.
        /// Mirrors Python: test_gpudb_options_client_properties() - fifth test case.
        /// </summary>
        [Fact]
        public void TestOptionsClientProperties_SetOnlyClientVersion()
        {
            var options = new kinetica.Kinetica.Options();
            options.ClientVersion = "2.0.0";

            Assert.Null(options.ClientName);
            Assert.Equal("2.0.0", options.ClientVersion);
        }

        /// <summary>
        /// Test Case: Setting values to null explicitly.
        /// Mirrors Python: test_gpudb_options_client_properties() - sixth test case.
        /// </summary>
        [Fact]
        public void TestOptionsClientProperties_SetValuesToNullExplicitly()
        {
            var options = new kinetica.Kinetica.Options();
            options.ClientName = "test-app";
            options.ClientVersion = "1.0.0";
            options.ClientName = null;
            options.ClientVersion = null;

            Assert.Null(options.ClientName);
            Assert.Null(options.ClientVersion);
        }

        // Note: Python tests for invalid types (int, float) are not applicable in C#
        // because the properties are strongly typed as string? and the compiler
        // prevents assigning incompatible types.

        // Note: Python tests for dict constructor and copy constructor are not directly
        // applicable as C# Options class doesn't have those constructors.

        #endregion

        #region HttpClientTransport header tests

        /// <summary>
        /// Test Case: The real transport sends the client identification in the
        /// X-Kinetica-Client header and does not set User-Agent.
        /// </summary>
        [Fact]
        public async Task TestHttpClientTransport_SendsClientHeaderNotUserAgent()
        {
            var handler = new CapturingHandler();
            using var httpClient = new System.Net.Http.HttpClient(handler);
            using var transport = new HttpClientTransport(httpClient);
            var clientHeader = "my-app/1.0.0 kinetica-api-cs/0.0.0.0 (test; os/1; arch)";

            transport.Post("http://127.0.0.1:59999/show/system/status", new byte[] { 1 },
                "application/octet-stream", null, clientHeader, null, CancellationToken.None);
            await transport.PostAsync("http://127.0.0.1:59999/show/system/status", new byte[] { 1 },
                "application/octet-stream", null, clientHeader, null, CancellationToken.None);

            Assert.Equal(2, handler.Requests.Count);
            foreach (var request in handler.Requests)
            {
                Assert.True(request.Headers.TryGetValues("X-Kinetica-Client", out var values));
                Assert.Equal(clientHeader, Assert.Single(values!));
                Assert.False(request.Headers.Contains("User-Agent"));
            }
        }

        /// <summary>
        /// Message handler that records each request and answers with an empty 200.
        /// </summary>
        private sealed class CapturingHandler : System.Net.Http.HttpMessageHandler
        {
            public List<System.Net.Http.HttpRequestMessage> Requests { get; } = new();

            protected override System.Net.Http.HttpResponseMessage Send(
                System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new System.Net.Http.ByteArrayContent(Array.Empty<byte>())
                };
            }

            protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(
                System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(Send(request, cancellationToken));
        }

        #endregion

        #region Test Helpers

        /// <summary>
        /// HTTP transport that captures the X-Kinetica-Client header from requests.
        /// Always throws to simulate unreachable server (we only care about the headers).
        /// </summary>
        private sealed class CapturingHttpTransport : IHttpTransport
        {
            public string? CapturedClientHeader { get; private set; }

            public byte[] Post(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
            {
                CapturedClientHeader = clientHeader;

                // Throw to simulate connection failure - we only care about capturing the header
                throw new System.Net.Http.HttpRequestException("Simulated connection failure for X-Kinetica-Client test");
            }

            public Task<byte[]> PostAsync(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
            {
                return Task.FromResult(Post(url, body, contentType, authorization, clientHeader, sessionId, cancellationToken));
            }
        }

        #endregion
    }
}
