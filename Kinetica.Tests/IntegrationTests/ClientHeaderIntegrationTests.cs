using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Kinetica.Tests.Common;
using kinetica;

namespace Kinetica.Tests.IntegrationTests
{
    /// <summary>
    /// Integration tests for the X-Kinetica-Client HTTP header, by which the client
    /// application and this API identify themselves to the server, with a live Kinetica connection.
    /// These tests mirror the Python test_gpudb_user_agent(db) function.
    ///
    /// <para>
    /// These tests require a live Kinetica database connection. The connection
    /// is configured via environment variables:
    /// <list type="bullet">
    ///   <item>KINETICA_URL - Server URL (default: http://127.0.0.1:9191)</item>
    ///   <item>KINETICA_USER - Username (default: admin)</item>
    ///   <item>KINETICA_PASSWORD - Password (default: secret)</item>
    /// </list>
    /// </para>
    /// </summary>
    [Trait("Category", "Integration")]
    public class ClientHeaderIntegrationTests
    {
        /// <summary>
        /// Test Case: Verify X-Kinetica-Client value with client_name and client_version.
        /// Mirrors Python: test_gpudb_user_agent(db) - first test case.
        /// </summary>
        [Fact]
        public void TestClientHeader_WithClientNameAndVersion()
        {
            // Use a capturing transport to verify the X-Kinetica-Client header
            var transport = new CapturingHttpTransport();
            var (url, username, password) = TestContext.GetConnectionConfig();

            var options = new kinetica.Kinetica.Options
            {
                ClientName = "my-app",
                ClientVersion = "1.0.0",
                DisableAutoDiscovery = true,
                Username = username,
                Password = password
            };

            var client = new kinetica.Kinetica(url, transport, options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail with fake transport */ }

            var actualClientHeader = transport.CapturedClientHeader;
            var expectedPrefix = "my-app/1.0.0";

            Assert.NotNull(actualClientHeader);
            Assert.StartsWith(expectedPrefix, actualClientHeader);
            Assert.Contains("kinetica-api-cs/", actualClientHeader);
        }

        /// <summary>
        /// Test Case: Verify X-Kinetica-Client value without client_name and client_version.
        /// Mirrors Python: test_gpudb_user_agent(db) - second test case.
        /// </summary>
        [Fact]
        public void TestClientHeader_WithoutClientInfo()
        {
            // Use a capturing transport to verify the X-Kinetica-Client header
            var transport = new CapturingHttpTransport();
            var (url, username, password) = TestContext.GetConnectionConfig();

            var options = new kinetica.Kinetica.Options
            {
                DisableAutoDiscovery = true,
                Username = username,
                Password = password
            };

            var client = new kinetica.Kinetica(url, transport, options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail with fake transport */ }

            var actualClientHeader = transport.CapturedClientHeader;

            Assert.NotNull(actualClientHeader);
            // Should start with kinetica-api-cs (no client prefix)
            Assert.StartsWith("kinetica-api-cs/", actualClientHeader);
            // Should NOT contain any client prefix
            Assert.DoesNotContain("my-app", actualClientHeader);
        }

        /// <summary>
        /// Test Case: Verify sanitization of special characters in client_name/version.
        /// Mirrors Python: test_gpudb_user_agent(db) - third test case.
        /// </summary>
        [Fact]
        public void TestClientHeader_SanitizationOfSpecialCharacters()
        {
            // Use a capturing transport to verify the X-Kinetica-Client header
            var transport = new CapturingHttpTransport();
            var (url, username, password) = TestContext.GetConnectionConfig();

            var options = new kinetica.Kinetica.Options
            {
                ClientName = "my app/special",
                ClientVersion = "1.0.0-beta+build",
                DisableAutoDiscovery = true,
                Username = username,
                Password = password
            };

            var client = new kinetica.Kinetica(url, transport, options);

            // Make a request to capture the X-Kinetica-Client header
            try { client.showSystemStatus(); } catch { /* Expected to fail with fake transport */ }

            var actualClientHeader = transport.CapturedClientHeader;

            Assert.NotNull(actualClientHeader);

            // Special characters should be replaced with underscores
            Assert.Contains("my_app_special", actualClientHeader);
            Assert.Contains("1.0.0-beta_build", actualClientHeader);
        }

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
