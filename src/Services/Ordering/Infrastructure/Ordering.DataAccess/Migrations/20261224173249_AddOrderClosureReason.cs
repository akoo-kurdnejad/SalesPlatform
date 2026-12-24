using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ordering.DataAccess.Migrations
{
    /// <summary>
    /// Adds the reason of a cancel or reject to the order and fills it for existing orders from their close event in the outbox
    /// (ADR-0011 Amendment 4). <c>Version</c> is not touched: moving existing data is no change to the order.
    /// </summary>
    public partial class AddOrderClosureReason : Migration
    {
        /// <summary>
        /// Fills <c>ClosureReason</c> from the oldest <c>OrderCancelledDomainEvent</c> of a Cancelled order or the oldest
        /// <c>OrderRejectedDomainEvent</c> of a Rejected order, normalised like <c>Order</c> does (trimmed, blank = none) and cut
        /// to the column. Only empty columns with a reason are written, so running it again changes no row.
        /// Depends on the payload of today's events (<c>orderId.value</c>, <c>reason</c>) and on their type names.
        /// <c>\s</c> trims ASCII whitespace for sure; other Unicode spaces depend on the database's <c>LC_CTYPE</c>, unlike
        /// <c>string.Trim</c>, and <c>LEFT</c> counts code points, not UTF-16 units. Accepted: existing reasons were already
        /// trimmed and limited by the cancel handler and validator, and no Reject has been written yet.
        /// </summary>
        public const string BackfillSql =
            """
            UPDATE "Ordering"."Orders" AS o
            SET "ClosureReason" = e."Reason"
            FROM (
                SELECT DISTINCT ON (m."OrderId", m."Status")
                       m."OrderId",
                       m."Status",
                       LEFT(NULLIF(regexp_replace(m."Payload" ->> 'reason', '^\s+|\s+$', '', 'g'), ''), 500) AS "Reason"
                FROM (
                    SELECT "Id",
                           "Payload",
                           "OccurredOnUtc",
                           "Payload" -> 'orderId' ->> 'value' AS "OrderId",
                           CASE "EventType"
                               WHEN 'Ordering.Domain.Models.Orders.DomainEvents.OrderCancelledDomainEvent' THEN 'Cancelled'
                               ELSE 'Rejected'
                           END AS "Status"
                    FROM "Ordering"."OutboxMessages"
                    WHERE "EventType" IN ('Ordering.Domain.Models.Orders.DomainEvents.OrderCancelledDomainEvent',
                                          'Ordering.Domain.Models.Orders.DomainEvents.OrderRejectedDomainEvent')
                ) AS m
                ORDER BY m."OrderId", m."Status", m."OccurredOnUtc", m."Id"
            ) AS e
            WHERE o."Id"::text = e."OrderId"
              AND o."Status" = e."Status"
              AND o."ClosureReason" IS NULL
              AND e."Reason" IS NOT NULL;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClosureReason",
                schema: "Ordering",
                table: "Orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.Sql(BackfillSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Loses the reasons; Up can fill them again only while the outbox still holds the close events.
            migrationBuilder.DropColumn(
                name: "ClosureReason",
                schema: "Ordering",
                table: "Orders");
        }
    }
}
