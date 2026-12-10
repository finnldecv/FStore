using FStore.Common.Models;
using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FStore.Order.Application.Features.Orders.Queries.GetOrders;

public class GetOrdersQueryHandler : IRequestHandler<GetOrdersQuery, PagedResult<OrderSummaryDto>>
{
  private readonly OrderDbContext _db;

  public GetOrdersQueryHandler(OrderDbContext db) => _db = db;

  public async Task<PagedResult<OrderSummaryDto>> Handle(GetOrdersQuery request, CancellationToken ct)
  {
    var pageSize = Math.Min(request.PageSize, GetOrdersQuery.MaxPageSize);

    var query = _db.Orders.AsNoTracking().AsQueryable();

    if (request.Status is { } status)
    {
      // The legacy Confirmed status means Paid, so the Paid filter shows both.
      query = status == OrderStatus.Paid
        ? query.Where(o => o.Status == OrderStatus.Paid || o.Status == OrderStatus.Confirmed)
        : query.Where(o => o.Status == status);
    }

    var total = await query.CountAsync(ct);
    var offset = ((long)request.PageNumber - 1) * pageSize;

    if (offset >= total)
    {
      return new PagedResult<OrderSummaryDto>
      {
        Items = new(),
        TotalCount = total,
        PageNumber = request.PageNumber,
        PageSize = pageSize
      };
    }

    // Id breaks ties so paging is stable when several orders share a timestamp.
    var orders = await query
      .OrderByDescending(o => o.CreatedAt)
      .ThenByDescending(o => o.Id)
      .Skip((int)offset)
      .Take(pageSize)
      .Include(o => o.Items)
      .ToListAsync(ct);

    return new PagedResult<OrderSummaryDto>
    {
      Items = orders.Select(o => new OrderSummaryDto(
        o.Id, o.UserId, o.Status.ToString(), o.TotalAmount, o.Items.Sum(i => i.Quantity), o.CreatedAt)).ToList(),
      TotalCount = total,
      PageNumber = request.PageNumber,
      PageSize = pageSize
    };
  }
}
