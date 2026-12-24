using Framework.Application.Queries;
using Microsoft.EntityFrameworkCore;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.DataAccess.Queries;

/// <summary>
/// One page of a customer's orders, read straight into summaries without the aggregate (ADR-0006), with offset paging (R7):
/// <list type="bullet">
///   <item>The total is counted first. A page at or past it is answered without a second query, so a page far past the last
///   is an empty page with the right total, never an overflowed offset.</item>
///   <item>Newest first, then by id: the order must be unique, or rows would repeat or go missing between pages (SC-005).
///   It matches the columns and directions of <c>IX_Orders_CustomerId_CreatedAt_Id</c>.</item>
///   <item>The item count is a <c>count(*)</c> subquery in the same command; no item is loaded (R8).</item>
/// </list>
/// The count and the page are two commands, so the total can briefly disagree with the page (accepted in plan.md).
/// </summary>
public sealed class GetCustomerOrdersQueryHandler(OrderingDbContext context)
    : IQueryHandler<GetCustomerOrdersQuery, OrderSummaryPageDTO>
{
    public async Task<OrderSummaryPageDTO> HandleAsync(GetCustomerOrdersQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var orders = context.Set<OrderReadRow>()
            .AsNoTracking()
            .Where(o => o.CustomerId == query.CustomerId);

        var totalCount = await orders.CountAsync(cancellationToken);

        // long: page and size are each valid ints, their product is not (page=2147483647).
        var offset = (long)(query.Page - 1) * query.PageSize;
        if (offset >= totalCount)
            return new OrderSummaryPageDTO(query.Page, query.PageSize, totalCount, []);

        var items = await orders
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((int)offset)   // below totalCount, so it fits in an int
            .Take(query.PageSize)
            .Select(o => new OrderSummaryDTO(o.Id, o.Status, o.TotalAmount, o.Currency, o.Items.Count(), o.CreatedAt))
            .ToListAsync(cancellationToken);

        return new OrderSummaryPageDTO(query.Page, query.PageSize, totalCount, items);
    }
}
