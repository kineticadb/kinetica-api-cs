using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avro.IO;
using Avro.Specific;
using Xunit;
using Kinetica.Tests.Common;
using kinetica;

namespace Kinetica.Tests.IntegrationTests
{
    /// <summary>
    /// Integration tests for client sessions against a live Kinetica server: a SQL
    /// "#name" temp table belongs to the <see cref="kinetica.Kinetica"/> object that
    /// created it, is shared by objects given the same
    /// <see cref="kinetica.Kinetica.Options.SessionId"/>, and is dropped when its
    /// owning object is disposed.
    ///
    /// <para>
    /// These tests require a live Kinetica database connection, configured via the
    /// KINETICA_URL, KINETICA_USER and KINETICA_PASSWORD environment variables.
    /// </para>
    /// </summary>
    [Trait("Category", "Integration")]
    public class SessionIntegrationTests
    {
        private static kinetica.Kinetica.Options ConnectionOptions(string? sessionId = null)
        {
            var (_, username, password) = TestContext.GetConnectionConfig();
            return new kinetica.Kinetica.Options
            {
                Username = username,
                Password = password,
                DisableAutoDiscovery = true,
                SessionId = sessionId
            };
        }

        private static string TempTableName() => "#sess_" + Guid.NewGuid().ToString("N").Substring(0, 12);

        private static void CreateTempTable(kinetica.Kinetica client, string table)
        {
            client.executeSql($"CREATE TABLE {table} (i INT)");
            client.executeSql($"INSERT INTO {table} VALUES (1)");
        }

        private static long CountRows(kinetica.Kinetica client, string table)
            => client.executeSql($"SELECT * FROM {table}").total_number_of_records;

        [Fact]
        public void ATempTableBelongsToTheObjectThatCreatedIt()
        {
            var (url, _, _) = TestContext.GetConnectionConfig();
            var table = TempTableName();
            using var owner = new kinetica.Kinetica(url, ConnectionOptions());
            using var other = new kinetica.Kinetica(url, ConnectionOptions());

            CreateTempTable(owner, table);

            Assert.Equal(1, CountRows(owner, table));
            var ex = Assert.Throws<KineticaException>(() => CountRows(other, table));
            Assert.Contains(table.TrimStart('#'), ex.Message);
        }

        [Fact]
        public void ObjectsGivenTheSameSessionIdShareTempTablesUntilTheCallerDropsTheSession()
        {
            var (url, _, _) = TestContext.GetConnectionConfig();
            var sessionId = Guid.NewGuid().ToString();
            var table = TempTableName();
            var first = new kinetica.Kinetica(url, ConnectionOptions(sessionId));
            using var second = new kinetica.Kinetica(url, ConnectionOptions(sessionId));

            CreateTempTable(first, table);
            Assert.Equal(1, CountRows(second, table));

            // Disposing an object does not drop a caller-supplied session
            first.Dispose();
            Assert.Equal(1, CountRows(second, table));

            // The caller drops it through the endpoint
            var dropped = second.dropSession();
            Assert.Equal(sessionId, dropped.session_id);
            Assert.Throws<KineticaException>(() => CountRows(second, table));
        }

        [Fact]
        public void DisposingAnObjectDropsItsOwnSession()
        {
            var (url, _, _) = TestContext.GetConnectionConfig();
            var table = TempTableName();
            var transport = new RecordingTransport(new HttpClientTransport(TimeSpan.FromSeconds(60)));
            var client = new kinetica.Kinetica(url, transport, ConnectionOptions());

            CreateTempTable(client, table);
            var createResponse = client.executeSql($"SELECT * FROM {table}");
            Assert.True(createResponse.info.TryGetValue("session_id_used", out var used) && used == "true", "server did not report the session as used");
            var sessionId = transport.Posts.Last().SessionId;

            client.Dispose();

            var drop = Assert.Single(transport.Posts.Where(p => p.Url.EndsWith("/drop/session")));
            Assert.Equal(sessionId, drop.SessionId);
            Assert.Equal(sessionId, drop.DroppedSessionId);
        }

        [Fact]
        public void DisposingAnObjectThatNeverUsedItsSessionSendsNoDrop()
        {
            var (url, _, _) = TestContext.GetConnectionConfig();
            var transport = new RecordingTransport(new HttpClientTransport(TimeSpan.FromSeconds(60)));
            var client = new kinetica.Kinetica(url, transport, ConnectionOptions());

            client.showSystemStatus();
            client.Dispose();

            Assert.DoesNotContain(transport.Posts, p => p.Url.EndsWith("/drop/session"));
        }

        /// <summary>
        /// Transport that forwards to a real one, recording each request's URL and session
        /// header and, for a drop-session request, the session id the server reports dropped.
        /// </summary>
        private sealed class RecordingTransport : IHttpTransport, IDisposable
        {
            public sealed record Posted(string Url, string? SessionId, string? DroppedSessionId);

            private readonly HttpClientTransport _inner;
            public List<Posted> Posts { get; } = new();

            public RecordingTransport(HttpClientTransport inner) => _inner = inner;

            public byte[] Post(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
            {
                var bytes = _inner.Post(url, body, contentType, authorization, clientHeader, sessionId, cancellationToken);
                Posts.Add(new Posted(url, sessionId, url.EndsWith("/drop/session") ? DroppedSessionId(bytes) : null));
                return bytes;
            }

            public async Task<byte[]> PostAsync(string url, byte[] body, string contentType, string? authorization, string? clientHeader, string? sessionId, CancellationToken cancellationToken)
            {
                var bytes = await _inner.PostAsync(url, body, contentType, authorization, clientHeader, sessionId, cancellationToken);
                Posts.Add(new Posted(url, sessionId, url.EndsWith("/drop/session") ? DroppedSessionId(bytes) : null));
                return bytes;
            }

            private static string DroppedSessionId(byte[] envelope)
            {
                var raw = Decode<RawKineticaResponse>(envelope);
                return Decode<DropSessionResponse>(raw.data).session_id;
            }

            private static T Decode<T>(byte[] bytes) where T : ISpecificRecord, new()
            {
                var record = new T();
                var reader = new SpecificDefaultReader(record.Schema, record.Schema);
                return (T)reader.Read(record, new BinaryDecoder(new MemoryStream(bytes)))!;
            }

            public void Dispose() => _inner.Dispose();
        }
    }
}
