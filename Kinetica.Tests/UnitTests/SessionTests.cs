using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avro.IO;
using Avro.Specific;
using Microsoft.Extensions.Logging;
using Xunit;
using kinetica;

namespace Kinetica.Tests.UnitTests
{
    /// <summary>
    /// Unit tests for client sessions: the X-Kinetica-Session header that scopes SQL
    /// "#name" temp tables to one <see cref="kinetica.Kinetica"/> object, the shared
    /// session named by <see cref="kinetica.Kinetica.Options.SessionId"/>, and the drop
    /// of a session on <see cref="kinetica.Kinetica.Dispose()"/>.
    ///
    /// <para>
    /// These tests do NOT require a database connection - they use the internal
    /// transport-injecting constructor to fully control HTTP behavior.
    /// </para>
    /// </summary>
    [Trait("Category", "Unit")]
    public class SessionTests
    {
        private const string ServerUrl = "http://127.0.0.1:59999";

        private static kinetica.Kinetica.Options NoDiscovery(string? sessionId = null, ILoggerFactory? loggerFactory = null) =>
            new()
            {
                DisableAutoDiscovery = true,
                DisableFailover = true,
                SessionId = sessionId,
                LoggerFactory = loggerFactory
            };

        #region Session header

        [Fact]
        public void EveryRequestCarriesAMintedSessionId()
        {
            var transport = new FakeHttpTransport();
            using var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());

            client.showSystemStatus();
            client.showSystemStatus();

            var sessionIds = transport.Posts.Select(p => p.SessionId).Distinct().ToList();
            var sessionId = Assert.Single(sessionIds);
            Assert.True(Guid.TryParse(sessionId, out _), $"minted session id is not a UUID: {sessionId}");
        }

        [Fact]
        public void TwoClientsHaveDistinctSessions()
        {
            var transport1 = new FakeHttpTransport();
            var transport2 = new FakeHttpTransport();
            using var client1 = new kinetica.Kinetica(ServerUrl, transport1, NoDiscovery());
            using var client2 = new kinetica.Kinetica(ServerUrl, transport2, NoDiscovery());

            client1.showSystemStatus();
            client2.showSystemStatus();

            Assert.NotEqual(transport1.Posts.Last().SessionId, transport2.Posts.Last().SessionId);
        }

        [Fact]
        public void CallerSessionIdIsSentAsGiven()
        {
            var transport = new FakeHttpTransport();
            using var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery(sessionId: "shared-session-1"));

            client.showSystemStatus();

            Assert.All(transport.Posts, p => Assert.Equal("shared-session-1", p.SessionId));
        }

        [Fact]
        public async Task AsyncRequestsCarryTheSameSessionId()
        {
            var transport = new FakeHttpTransport();
            using var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());

            client.showSystemStatus();
            await client.ShowSystemStatusAsync(new Dictionary<string, string>(), CancellationToken.None);

            Assert.Single(transport.Posts.Select(p => p.SessionId).Distinct());
        }

        [Fact]
        public void OptionsSessionIdDefaultsToNull()
        {
            Assert.Null(new kinetica.Kinetica.Options().SessionId);
        }

        #endregion

        #region Drop on dispose

        [Fact]
        public void DisposeDropsAnOwnedSessionTheServerReportedUsed()
        {
            var transport = new FakeHttpTransport();
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());
            transport.ReportSessionUsed = true;
            client.showSystemStatus();
            var sessionId = transport.Posts.Last().SessionId;

            client.Dispose();

            var drop = Assert.Single(transport.Posts.Where(p => p.IsDropSession));
            Assert.Equal(sessionId, drop.SessionId);
        }

        [Fact]
        public async Task DisposeDropsASessionReportedUsedOnTheAsyncPath()
        {
            var transport = new FakeHttpTransport();
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());
            transport.ReportSessionUsed = true;
            await client.ShowSystemStatusAsync(new Dictionary<string, string>(), CancellationToken.None);

            client.Dispose();

            Assert.Single(transport.Posts.Where(p => p.IsDropSession));
        }

        [Fact]
        public void DisposeDoesNotDropASessionTheServerNeverReportedUsed()
        {
            var transport = new FakeHttpTransport();
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());
            client.showSystemStatus();

            client.Dispose();

            Assert.DoesNotContain(transport.Posts, p => p.IsDropSession);
        }

        [Fact]
        public void DisposeDoesNotDropACallerSuppliedSession()
        {
            var transport = new FakeHttpTransport();
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery(sessionId: "shared-session-2"));
            transport.ReportSessionUsed = true;
            client.showSystemStatus();

            client.Dispose();

            Assert.DoesNotContain(transport.Posts, p => p.IsDropSession);
        }

        [Fact]
        public void DisposingTwiceDropsOnce()
        {
            var transport = new FakeHttpTransport();
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery());
            transport.ReportSessionUsed = true;
            client.showSystemStatus();

            client.Dispose();
            client.Dispose();

            Assert.Single(transport.Posts.Where(p => p.IsDropSession));
        }

        [Fact]
        public void AFailedDropIsLoggedAndDoesNotThrow()
        {
            var logs = new CapturingLoggerFactory();
            var transport = new FakeHttpTransport { DropSessionFails = true };
            var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery(loggerFactory: logs));
            transport.ReportSessionUsed = true;
            client.showSystemStatus();

            var ex = Record.Exception(() => client.Dispose());

            Assert.Null(ex);
            Assert.Single(transport.Posts.Where(p => p.IsDropSession));
            Assert.Contains(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Unable to drop session"));
        }

        [Fact]
        public void UserCanDropASharedSessionThroughTheEndpoint()
        {
            var transport = new FakeHttpTransport();
            using var client = new kinetica.Kinetica(ServerUrl, transport, NoDiscovery(sessionId: "shared-session-3"));

            var response = client.dropSession();

            var drop = Assert.Single(transport.Posts.Where(p => p.IsDropSession));
            Assert.Equal("shared-session-3", drop.SessionId);
            Assert.Equal("shared-session-3", response.session_id);
        }

        #endregion

        #region HttpClientTransport header

        [Fact]
        public async Task HttpClientTransportSendsTheSessionHeaderWhenGivenOne()
        {
            var handler = new CapturingHandler();
            using var httpClient = new System.Net.Http.HttpClient(handler);
            using var transport = new HttpClientTransport(httpClient);

            transport.Post(ServerUrl + "/show/system/status", new byte[] { 1 },
                "application/octet-stream", null, null, "session-a", CancellationToken.None);
            await transport.PostAsync(ServerUrl + "/show/system/status", new byte[] { 1 },
                "application/octet-stream", null, null, "session-a", CancellationToken.None);
            transport.Post(ServerUrl + "/show/system/status", new byte[] { 1 },
                "application/octet-stream", null, null, null, CancellationToken.None);

            Assert.Equal(3, handler.Requests.Count);
            foreach (var request in handler.Requests.Take(2))
            {
                Assert.True(request.Headers.TryGetValues(HttpClientTransport.HeaderSession, out var values));
                Assert.Equal("session-a", Assert.Single(values!));
            }
            Assert.False(handler.Requests[2].Headers.Contains(HttpClientTransport.HeaderSession));
        }

        #endregion

        #region Test helpers

        private static byte[] EncodeSpecific(ISpecificRecord rec)
        {
            using var ms = new MemoryStream();
            var writer = new SpecificDefaultWriter(rec.Schema);
            writer.Write(rec.Schema, rec, new BinaryEncoder(ms));
            return ms.ToArray();
        }

        private static byte[] WrapResponse(ISpecificRecord inner)
        {
            var raw = new RawKineticaResponse
            {
                status = "OK",
                message = string.Empty,
                data_type = string.Empty,
                data = EncodeSpecific(inner),
                data_str = string.Empty
            };
            return EncodeSpecific(raw);
        }

        /// <summary>
        /// Fake <see cref="IHttpTransport"/> that records every POST with its session header,
        /// answers <c>show/system/status</c> with a running system (reporting the session as
        /// used when <see cref="ReportSessionUsed"/> is set), and answers <c>drop/session</c>
        /// by echoing the session id, or by failing when <see cref="DropSessionFails"/> is set.
        /// </summary>
        private sealed class FakeHttpTransport : IHttpTransport
        {
            public sealed record Posted(string Url, string? SessionId)
            {
                public bool IsDropSession => Url.EndsWith("/drop/session", StringComparison.OrdinalIgnoreCase);
            }

            public List<Posted> Posts { get; } = new();
            public bool ReportSessionUsed { get; set; }
            public bool DropSessionFails { get; set; }

            public byte[] Post(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
            {
                var posted = new Posted(url, sessionId);
                Posts.Add(posted);

                if (posted.IsDropSession)
                {
                    if (DropSessionFails)
                        throw new System.Net.Http.HttpRequestException("simulated: cannot connect");
                    return WrapResponse(new DropSessionResponse { session_id = sessionId ?? string.Empty });
                }

                var status = new ShowSystemStatusResponse();
                status.status_map["system"] = "{\"status\":\"running\"}";
                if (ReportSessionUsed)
                    status.info["session_id_used"] = "true";
                return WrapResponse(status);
            }

            public Task<byte[]> PostAsync(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
                => Task.FromResult(Post(url, body, contentType, authorization, clientHeader, sessionId, cancellationToken));
        }

        /// <summary>Message handler that records each request and answers with an empty 200.</summary>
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

        /// <summary>Minimal <see cref="ILoggerFactory"/> that records every log entry for assertions.</summary>
        private sealed class CapturingLoggerFactory : ILoggerFactory
        {
            public readonly List<(string Category, LogLevel Level, string Message)> Entries = new();
            public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);
            public void AddProvider(ILoggerProvider provider) { }
            public void Dispose() { }

            private sealed class CapturingLogger : ILogger
            {
                private readonly string _category;
                private readonly List<(string, LogLevel, string)> _sink;
                public CapturingLogger(string category, List<(string, LogLevel, string)> sink) { _category = category; _sink = sink; }
                public IDisposable BeginScope<TState>(TState state) => NullScope.Instance;
                public bool IsEnabled(LogLevel logLevel) => true;
                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
                    => _sink.Add((_category, logLevel, formatter(state, exception)));

                private sealed class NullScope : IDisposable
                {
                    public static readonly NullScope Instance = new();
                    public void Dispose() { }
                }
            }
        }

        #endregion
    }
}
