using System;
using Xunit;
using KineticaAdo;

namespace AdoDotnetDriver.Tests
{
    /// <summary>
    /// Integration tests for client sessions through the ADO.NET driver: a SQL "#name"
    /// temp table belongs to the connection that created it, and closing an unpooled
    /// connection ends its session, so a later connection does not see the table.
    /// These tests require a live Kinetica server, configured via the KINETICA_SERVER,
    /// KINETICA_USER and KINETICA_PASSWORD environment variables.
    /// </summary>
    [Trait("Category", "Integration")]
    public class SessionIntegrationTests
    {
        private static string UnpooledConnectionString()
        {
            var server = Environment.GetEnvironmentVariable("KINETICA_SERVER") ?? "http://localhost:9191";
            var username = Environment.GetEnvironmentVariable("KINETICA_USER") ?? "admin";
            var password = Environment.GetEnvironmentVariable("KINETICA_PASSWORD") ?? "secret";
            return $"Server={server};Username={username};Password={password};Pooling=false";
        }

        private static string TempTableName() => "#sess_ado_" + Guid.NewGuid().ToString("N").Substring(0, 12);

        private static void Execute(KineticaConnection connection, string sql)
        {
            using var command = new KineticaCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private static object? Scalar(KineticaConnection connection, string sql)
        {
            using var command = new KineticaCommand(sql, connection);
            return command.ExecuteScalar();
        }

        [Fact]
        public void ATempTableBelongsToTheConnectionThatCreatedIt()
        {
            var table = TempTableName();
            using var owner = new KineticaConnection(UnpooledConnectionString());
            using var other = new KineticaConnection(UnpooledConnectionString());
            owner.Open();
            other.Open();

            Execute(owner, $"CREATE TABLE {table} (i INT)");

            Assert.Equal(0L, Convert.ToInt64(Scalar(owner, $"SELECT COUNT(*) FROM {table}")));
            Assert.ThrowsAny<Exception>(() => Scalar(other, $"SELECT COUNT(*) FROM {table}"));
        }

        [Fact]
        public void ClosingAnUnpooledConnectionEndsItsSession()
        {
            var table = TempTableName();
            var connectionString = UnpooledConnectionString();
            using (var first = new KineticaConnection(connectionString))
            {
                first.Open();
                Execute(first, $"CREATE TABLE {table} (i INT)");
                first.Close();
            }

            using var second = new KineticaConnection(connectionString);
            second.Open();
            Assert.ThrowsAny<Exception>(() => Scalar(second, $"SELECT COUNT(*) FROM {table}"));
        }
    }
}
