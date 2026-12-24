using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Ordering.DataAccess;
using Ordering.DataAccess.Migrations;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.MigrationTests;

/// <summary>
/// Migration <c>AddOrderClosureReason</c> on a database that already holds closed orders (ADR-0011 Amendment 4).
/// The orders and their outbox rows are written by the real write path (domain, interceptors) in the shared database, copied
/// into a second database of the same container that stands at the previous migration, and then that database is migrated.
/// </summary>
public sealed class ClosureReasonBackfillTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string PreviousMigration = "20261224131138_AddOrdersCustomerListIndex";

    private static readonly string[] CopiedTables = ["Orders", "OrderItems", "OutboxMessages"];

    [Fact]
    public async Task Reasons_come_from_the_cancel_and_reject_events_and_the_version_stays()
    {
        var orders = await StoreClosedOrdersAsync();
        await using var old = await OldDatabase.CreateAsync(Fixture.ConnectionString);
        await old.MigrateToAsync(PreviousMigration);
        await old.CopyFromAsync(Fixture.ConnectionString, CopiedTables);
        await old.SetReasonInPayloadAsync(orders.BlankInPayload, "  \t ");
        await old.SetReasonInPayloadAsync(orders.PaddedInPayload, "  padded reason \n");
        await old.SetReasonInPayloadAsync(orders.TooLongInPayload, new string('x', 600));
        await old.AddLaterCancelEventAsync(orders.TwoCancelEvents, "second");
        var versionsBefore = await old.VersionsAsync();

        await old.MigrateToAsync(old.NewMigration());

        var stored = await old.ReasonsAsync();
        Assert.Equal("Customer changed their mind.", stored[orders.CancelledWithReason]);
        Assert.Null(stored[orders.CancelledWithoutReason]);
        Assert.Equal("Too slow.", stored[orders.CancelledAfterConfirm]);
        Assert.Equal("Out of stock.", stored[orders.RejectedWithReason]);
        Assert.Null(stored[orders.RejectedWithoutReason]);
        Assert.Null(stored[orders.Pending]);
        Assert.Null(stored[orders.Confirmed]);
        Assert.Null(stored[orders.CancelledWithoutEvent]);
        Assert.Null(stored[orders.BlankInPayload]);                         // blank means no reason, as in the domain
        Assert.Equal("padded reason", stored[orders.PaddedInPayload]);      // trimmed, as in the domain
        Assert.Equal(new string('x', Order.MaxClosureReasonLength), stored[orders.TooLongInPayload]);   // cut to the column
        Assert.Null(stored[orders.CancelEventButPending]);                  // the event must match the current status
        Assert.Null(stored[orders.RejectEventButCancelled]);
        Assert.Equal("first", stored[orders.TwoCancelEvents]);              // the oldest close event wins
        Assert.Equal(14, stored.Count);                                     // every order, and nothing else
        Assert.Equal(versionsBefore, await old.VersionsAsync());            // a backfill is no change to the order
    }

    [Fact]
    public async Task Backfill_run_again_changes_nothing_and_never_overwrites_a_stored_reason()
    {
        var orders = await StoreClosedOrdersAsync();
        await using var old = await OldDatabase.CreateAsync(Fixture.ConnectionString);
        await old.MigrateToAsync(PreviousMigration);
        await old.CopyFromAsync(Fixture.ConnectionString, CopiedTables);
        await old.MigrateToAsync(old.NewMigration());
        await old.ExecuteAsync(
            """UPDATE "Ordering"."Orders" SET "ClosureReason" = 'edited later' WHERE "Id" = @id""", orders.RejectedWithReason);
        var reasons = await old.ReasonsAsync();
        var versions = await old.VersionsAsync();

        var changed = await old.ExecuteAsync(AddOrderClosureReason.BackfillSql);

        Assert.Equal(0, changed);
        Assert.Equal(reasons, await old.ReasonsAsync());
        Assert.Equal("edited later", reasons[orders.RejectedWithReason]);
        Assert.Equal(versions, await old.VersionsAsync());
    }

    [Fact]
    public async Task Down_removes_the_column_and_Up_again_fills_it_the_same_way()
    {
        var orders = await StoreClosedOrdersAsync();
        await using var old = await OldDatabase.CreateAsync(Fixture.ConnectionString);
        await old.MigrateToAsync(PreviousMigration);
        await old.CopyFromAsync(Fixture.ConnectionString, CopiedTables);
        var migration = old.NewMigration();
        await old.MigrateToAsync(migration);
        var first = await old.ReasonsAsync();

        await old.MigrateToAsync(PreviousMigration);
        Assert.False(await old.HasClosureReasonColumnAsync());
        await old.MigrateToAsync(migration);

        Assert.Equal(first, await old.ReasonsAsync());
        Assert.Equal("Customer changed their mind.", first[orders.CancelledWithReason]);
    }

    // ---- data -----------------------------------------------------------------------------------------------------

    private sealed record ClosedOrders(
        Guid CancelledWithReason,
        Guid CancelledWithoutReason,
        Guid CancelledAfterConfirm,
        Guid RejectedWithReason,
        Guid RejectedWithoutReason,
        Guid Pending,
        Guid Confirmed,
        Guid CancelledWithoutEvent,
        Guid BlankInPayload,
        Guid PaddedInPayload,
        Guid TooLongInPayload,
        Guid CancelEventButPending,
        Guid RejectEventButCancelled,
        Guid TwoCancelEvents);

    /// <summary>Orders in every relevant shape, saved through the real host so their outbox rows are the real ones.</summary>
    private async Task<ClosedOrders> StoreClosedOrdersAsync()
    {
        var cancelledWithReason = NewOrder();
        cancelledWithReason.Cancel("Customer changed their mind.");
        var cancelledWithoutReason = NewOrder();
        cancelledWithoutReason.Cancel();
        var cancelledAfterConfirm = NewOrder();
        cancelledAfterConfirm.Confirm();
        cancelledAfterConfirm.Cancel("Too slow.");
        var rejectedWithReason = NewOrder();
        rejectedWithReason.Reject("Out of stock.");
        var rejectedWithoutReason = NewOrder();
        rejectedWithoutReason.Reject();
        var pending = NewOrder();
        var confirmed = NewOrder();
        confirmed.Confirm();
        var cancelledWithoutEvent = NewOrder();   // status set below by SQL, as by a hand fix: no cancel event exists
        var blank = NewOrder();
        blank.Cancel("replaced in the payload");
        var padded = NewOrder();
        padded.Cancel("replaced in the payload");
        var tooLong = NewOrder();
        tooLong.Reject("replaced in the payload");
        var cancelEventButPending = NewOrder();       // status set back below by SQL, as by a hand fix
        cancelEventButPending.Cancel("not this one");
        var rejectEventButCancelled = NewOrder();
        rejectEventButCancelled.Reject("not this one");
        var twoCancelEvents = NewOrder();             // a later second cancel event is added in the old database
        twoCancelEvents.Cancel("first");

        await StoreAsync(Factory, cancelledWithReason, cancelledWithoutReason, cancelledAfterConfirm, rejectedWithReason,
            rejectedWithoutReason, pending, confirmed, cancelledWithoutEvent, blank, padded, tooLong,
            cancelEventButPending, rejectEventButCancelled, twoCancelEvents);
        await SetStatusAsync(Factory, cancelledWithoutEvent.Id.Value, OrderStatus.Cancelled);
        await SetStatusAsync(Factory, cancelEventButPending.Id.Value, OrderStatus.Pending);
        await SetStatusAsync(Factory, rejectEventButCancelled.Id.Value, OrderStatus.Cancelled);

        return new ClosedOrders(
            cancelledWithReason.Id.Value, cancelledWithoutReason.Id.Value, cancelledAfterConfirm.Id.Value,
            rejectedWithReason.Id.Value, rejectedWithoutReason.Id.Value, pending.Id.Value, confirmed.Id.Value,
            cancelledWithoutEvent.Id.Value, blank.Id.Value, padded.Id.Value, tooLong.Id.Value,
            cancelEventButPending.Id.Value, rejectEventButCancelled.Id.Value, twoCancelEvents.Id.Value);
    }

    /// <summary>A second, throwaway database in the collection's container, migrated step by step.</summary>
    private sealed class OldDatabase : IAsyncDisposable
    {
        private readonly string _serverConnectionString;
        private readonly string _name;

        private OldDatabase(string serverConnectionString, string name)
        {
            _serverConnectionString = serverConnectionString;
            _name = name;
            ConnectionString = new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = name, Pooling = false }.ConnectionString;
        }

        public string ConnectionString { get; }

        public static async Task<OldDatabase> CreateAsync(string serverConnectionString)
        {
            var database = new OldDatabase(serverConnectionString, $"backfill_{Guid.NewGuid():N}");
            await using var connection = new NpgsqlConnection(serverConnectionString);
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"""CREATE DATABASE "{database._name}" """, connection);
            await create.ExecuteNonQueryAsync();
            return database;
        }

        private OrderingDbContext Context() => new(new DbContextOptionsBuilder<OrderingDbContext>()
            .UseNpgsql(ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "Ordering"))
            .Options);

        public async Task MigrateToAsync(string migration)
        {
            await using var context = Context();
            await context.GetService<IMigrator>().MigrateAsync(migration);
        }

        /// <summary>The full id of the migration under test, so its timestamp is not written twice.</summary>
        public string NewMigration()
        {
            using var context = Context();
            return Assert.Single(context.Database.GetMigrations(), m => m.EndsWith("_AddOrderClosureReason", StringComparison.Ordinal));
        }

        /// <summary>Copies the rows of <paramref name="tables"/>, but only the columns that this database has, with COPY.</summary>
        public async Task CopyFromAsync(string sourceConnectionString, IEnumerable<string> tables)
        {
            await using var source = new NpgsqlConnection(sourceConnectionString);
            await source.OpenAsync();
            await using var target = new NpgsqlConnection(ConnectionString);
            await target.OpenAsync();

            foreach (var table in tables)
            {
                var columns = string.Join(", ", (await ColumnsAsync(target, table)).Select(c => $"\"{c}\""));
                string rows;
                using (var reader = await source.BeginTextExportAsync($"""COPY "Ordering"."{table}" ({columns}) TO STDOUT"""))
                    rows = await reader.ReadToEndAsync();

                await using var writer = await target.BeginTextImportAsync($"""COPY "Ordering"."{table}" ({columns}) FROM STDIN""");
                await writer.WriteAsync(rows);
            }
        }

        private static async Task<List<string>> ColumnsAsync(NpgsqlConnection connection, string table)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT column_name FROM information_schema.columns
                WHERE table_schema = 'Ordering' AND table_name = @table
                ORDER BY ordinal_position
                """, connection);
            command.Parameters.AddWithValue("table", table);
            var columns = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                columns.Add(reader.GetString(0));
            return columns;
        }

        /// <summary>Puts another reason into the order's close event, as an older writer or the saga might have stored it.</summary>
        public async Task SetReasonInPayloadAsync(Guid orderId, string reason)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                UPDATE "Ordering"."OutboxMessages"
                SET "Payload" = jsonb_set("Payload", '{reason}', to_jsonb(@reason::text))
                WHERE "Payload" -> 'orderId' ->> 'value' = @id
                  AND ("EventType" LIKE '%.OrderCancelledDomainEvent' OR "EventType" LIKE '%.OrderRejectedDomainEvent')
                """, connection);
            command.Parameters.AddWithValue("reason", reason);
            command.Parameters.AddWithValue("id", orderId.ToString());
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        /// <summary>A second cancel event for the order, a minute after the first and with another reason.</summary>
        public async Task AddLaterCancelEventAsync(Guid orderId, string reason)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO "Ordering"."OutboxMessages" ("Id", "EventType", "Payload", "OccurredOnUtc", "RetryCount")
                SELECT gen_random_uuid(), "EventType", jsonb_set("Payload", '{reason}', to_jsonb(@reason::text)),
                       "OccurredOnUtc" + interval '1 minute', 0
                FROM "Ordering"."OutboxMessages"
                WHERE "Payload" -> 'orderId' ->> 'value' = @id AND "EventType" LIKE '%.OrderCancelledDomainEvent'
                """, connection);
            command.Parameters.AddWithValue("reason", reason);
            command.Parameters.AddWithValue("id", orderId.ToString());
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        public async Task<int> ExecuteAsync(string sql, Guid? id = null)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            if (id is not null)
                command.Parameters.AddWithValue("id", id.Value);
            return await command.ExecuteNonQueryAsync();
        }

        public Task<Dictionary<Guid, string?>> ReasonsAsync() =>
            ReadAsync("""SELECT "Id", "ClosureReason" FROM "Ordering"."Orders" """, r => r.IsDBNull(1) ? null : r.GetString(1));

        public Task<Dictionary<Guid, long>> VersionsAsync() =>
            ReadAsync("""SELECT "Id", "Version" FROM "Ordering"."Orders" """, r => r.GetInt64(1));

        public async Task<bool> HasClosureReasonColumnAsync()
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            return (await ColumnsAsync(connection, "Orders")).Contains("ClosureReason");
        }

        private async Task<Dictionary<Guid, T>> ReadAsync<T>(string sql, Func<NpgsqlDataReader, T> value)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new Dictionary<Guid, T>();
            while (await reader.ReadAsync())
                rows.Add(reader.GetGuid(0), value(reader));
            return rows;
        }

        public async ValueTask DisposeAsync()
        {
            await using var connection = new NpgsqlConnection(_serverConnectionString);
            await connection.OpenAsync();
            await using var drop = new NpgsqlCommand($"""DROP DATABASE IF EXISTS "{_name}" WITH (FORCE)""", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
