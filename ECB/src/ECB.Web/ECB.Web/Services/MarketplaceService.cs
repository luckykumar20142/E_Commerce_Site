using System.Security.Claims;
using ECB.Web.Client.Models;
using ECB.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ECB.Web.Services;

public class MarketplaceService(ApplicationDbContext db, RazorpayService razorpay)
{
    public async Task<FilterOptionsDto> GetFiltersAsync(CancellationToken ct)
    {
        var categories = await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug))
            .ToListAsync(ct);
        var brands = await db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => p.Brand)
            .Distinct()
            .OrderBy(b => b)
            .ToListAsync(ct);
        var prices = await db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .GroupBy(_ => 1)
            .Select(g => new { Min = g.Min(p => p.Price), Max = g.Max(p => p.Price) })
            .FirstOrDefaultAsync(ct);
        var setting = await db.PlatformSettings.AsNoTracking().FirstAsync(ct);
        return new FilterOptionsDto(categories, brands, prices?.Min ?? 0, prices?.Max ?? 0, setting.CommissionPercent);
    }

    public async Task<PagedProductsDto> SearchAsync(ProductQuery query, CancellationToken ct)
    {
        var products = db.Products.AsNoTracking().Include(p => p.Category).Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var q = query.Q.Trim();
            products = products.Where(p => p.Name.Contains(q) || p.Description.Contains(q) || p.Brand.Contains(q));
        }
        if (query.CategoryId is int cat)
        {
            products = products.Where(p => p.CategoryId == cat);
        }
        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            products = products.Where(p => p.Brand == query.Brand);
        }
        if (query.MinPrice is decimal minP)
        {
            products = products.Where(p => p.Price >= minP);
        }
        if (query.MaxPrice is decimal maxP)
        {
            products = products.Where(p => p.Price <= maxP);
        }
        if (query.MinRating is double minR)
        {
            products = products.Where(p => p.Rating >= minR);
        }
        if (query.InStock == true)
        {
            products = products.Where(p => p.Stock > 0);
        }

        products = query.Sort switch
        {
            "price_asc" => products.OrderBy(p => p.Price),
            "price_desc" => products.OrderByDescending(p => p.Price),
            "newest" => products.OrderByDescending(p => p.CreatedAt),
            "rating" => products.OrderByDescending(p => p.Rating).ThenByDescending(p => p.ReviewCount),
            _ => products.OrderByDescending(p => p.ReviewCount).ThenByDescending(p => p.Rating)
        };

        var page = Math.Max(1, query.Page <= 0 ? 1 : query.Page);
        var size = Math.Clamp(query.PageSize <= 0 ? 12 : query.PageSize, 8, 48);
        var total = await products.CountAsync(ct);
        var items = await products.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedProductsDto(items.Select(ToCard).ToList(), total, page, size);
    }

    public async Task<ProductDetailDto?> GetProductAsync(int id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking()
            .Include(x => x.Category)
            .FirstOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (p is null)
        {
            return null;
        }

        var shop = await db.SellerProfiles.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == p.SellerId, ct);
        return new ProductDetailDto(
            p.Id, p.Name, p.Description, p.Brand, p.ImageUrl, p.Price, p.CompareAtPrice, p.Stock,
            p.Rating, p.ReviewCount, p.CategoryId, p.Category?.Name ?? "", shop?.ShopName ?? "Seller", p.CreatedAt);
    }

    public async Task<List<CartItemDto>> GetCartAsync(string userId, CancellationToken ct)
    {
        return await db.CartItems.AsNoTracking()
            .Include(c => c.Product)
            .Where(c => c.UserId == userId)
            .Select(c => new CartItemDto(c.Id, c.ProductId, c.Product!.Name, c.Product.ImageUrl, c.Product.Price, c.Quantity, c.Product.Stock))
            .ToListAsync(ct);
    }

    public async Task<List<CartItemDto>> AddToCartAsync(string userId, int productId, int qty, CancellationToken ct)
    {
        qty = Math.Max(1, qty);
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId && p.IsActive, ct)
            ?? throw new InvalidOperationException("Product not found.");
        var item = await db.CartItems.FirstOrDefaultAsync(c => c.UserId == userId && c.ProductId == productId, ct);
        var next = (item?.Quantity ?? 0) + qty;
        if (next > product.Stock)
        {
            throw new InvalidOperationException("Not enough stock.");
        }

        if (item is null)
        {
            db.CartItems.Add(new CartItem { UserId = userId, ProductId = productId, Quantity = qty });
        }
        else
        {
            item.Quantity = next;
        }

        await db.SaveChangesAsync(ct);
        return await GetCartAsync(userId, ct);
    }

    public async Task<List<CartItemDto>> UpdateCartAsync(string userId, int itemId, int qty, CancellationToken ct)
    {
        var item = await db.CartItems.Include(c => c.Product)
            .FirstOrDefaultAsync(c => c.Id == itemId && c.UserId == userId, ct)
            ?? throw new InvalidOperationException("Cart item not found.");
        if (qty <= 0)
        {
            db.CartItems.Remove(item);
        }
        else
        {
            if (item.Product is not null && qty > item.Product.Stock)
            {
                throw new InvalidOperationException("Not enough stock.");
            }
            item.Quantity = qty;
        }

        await db.SaveChangesAsync(ct);
        return await GetCartAsync(userId, ct);
    }

    public async Task<CheckoutStartDto> StartCheckoutAsync(string userId, CheckoutRequestDto request, CancellationToken ct)
    {
        var cart = await db.CartItems.Include(c => c.Product).Where(c => c.UserId == userId).ToListAsync(ct);
        if (cart.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty.");
        }

        foreach (var line in cart)
        {
            if (line.Product is null || !line.Product.IsActive || line.Product.Stock < line.Quantity)
            {
                throw new InvalidOperationException($"'{line.Product?.Name}' is out of stock.");
            }
        }

        var setting = await db.PlatformSettings.AsNoTracking().FirstAsync(ct);
        var rate = setting.CommissionPercent;
        var order = new ShopOrder
        {
            OrderNumber = $"QSK{DateTime.UtcNow:yyMMddHHmmss}{Random.Shared.Next(10, 99)}",
            UserId = userId,
            Status = OrderStatuses.PendingPayment,
            CommissionPercent = rate,
            ShippingName = request.ShippingName,
            Address = request.Address,
            City = request.City,
            State = request.State,
            Pin = request.Pin,
            Phone = request.Phone
        };

        foreach (var line in cart)
        {
            var total = line.Product!.Price * line.Quantity;
            var commission = Math.Round(total * rate / 100m, 2, MidpointRounding.AwayFromZero);
            order.Lines.Add(new OrderLine
            {
                ProductId = line.ProductId,
                SellerId = line.Product.SellerId,
                ProductName = line.Product.Name,
                UnitPrice = line.Product.Price,
                Quantity = line.Quantity,
                LineTotal = total,
                CommissionAmount = commission,
                SellerEarning = total - commission
            });
        }

        order.Subtotal = order.Lines.Sum(l => l.LineTotal);
        order.CommissionAmount = order.Lines.Sum(l => l.CommissionAmount);
        order.Total = order.Subtotal;
        db.Orders.Add(order);
        db.CartItems.RemoveRange(cart);
        await db.SaveChangesAsync(ct);

        var rzpOrderId = await razorpay.CreateOrderAsync(order.OrderNumber, order.Total, ct)
            ?? throw new InvalidOperationException("Could not start Razorpay order. Check API keys.");
        order.RazorpayOrderId = rzpOrderId;
        await db.SaveChangesAsync(ct);

        return new CheckoutStartDto(
            order.Id,
            order.OrderNumber,
            order.Total,
            razorpay.KeyId,
            rzpOrderId,
            razorpay.IsConfigured);
    }

    public async Task MarkPaidAsync(ShopOrder order, string? paymentId, CancellationToken ct)
    {
        if (order.Status != OrderStatuses.PendingPayment)
        {
            return;
        }

        foreach (var line in order.Lines)
        {
            var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
            if (product.Stock < line.Quantity)
            {
                throw new InvalidOperationException($"'{product.Name}' is out of stock.");
            }
            product.Stock -= line.Quantity;
        }

        order.Status = OrderStatuses.Paid;
        order.PaidAt = DateTime.UtcNow;
        order.RazorpayPaymentId = paymentId;
        await db.SaveChangesAsync(ct);
    }

    public async Task<OrderDetailDto?> GetOrderAsync(int id, ClaimsPrincipal user, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
        {
            return null;
        }

        if (!CanSeeOrder(user, order))
        {
            return null;
        }

        return ToDetail(order, user);
    }

    public async Task<List<OrderSummaryDto>> GetOrdersForUserAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
        IQueryable<ShopOrder> query = db.Orders.AsNoTracking().Include(o => o.Lines);
        if (user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Ops))
        {
            // all
        }
        else if (user.IsInRole(AppRoles.Seller))
        {
            query = query.Where(o => o.Lines.Any(l => l.SellerId == userId));
        }
        else
        {
            query = query.Where(o => o.UserId == userId);
        }

        var orders = await query.OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync(ct);
        return orders.Select(o => ToSummary(o, user)).ToList();
    }

    public bool CanSeeOrder(ClaimsPrincipal user, ShopOrder order)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Ops))
        {
            return true;
        }
        if (order.UserId == userId)
        {
            return true;
        }
        return user.IsInRole(AppRoles.Seller) && order.Lines.Any(l => l.SellerId == userId);
    }

    public static ProductCardDto ToCard(Product p) => new(
        p.Id, p.Name, p.Brand, p.ImageUrl, p.Price, p.CompareAtPrice, p.Stock, p.Rating, p.ReviewCount,
        p.CategoryId, p.Category?.Name ?? "");

    public static OrderSummaryDto ToSummary(ShopOrder o, ClaimsPrincipal user)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var lines = user.IsInRole(AppRoles.Seller) && !user.IsInRole(AppRoles.Admin)
            ? o.Lines.Where(l => l.SellerId == userId).ToList()
            : o.Lines.ToList();
        return new OrderSummaryDto(o.Id, o.OrderNumber, o.Status, lines.Sum(l => l.LineTotal), o.CreatedAt, lines.Count);
    }

    public static OrderDetailDto ToDetail(ShopOrder o, ClaimsPrincipal user)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var isSellerOnly = user.IsInRole(AppRoles.Seller) && !user.IsInRole(AppRoles.Admin) && o.UserId != userId;
        var lines = isSellerOnly ? o.Lines.Where(l => l.SellerId == userId) : o.Lines;
        var showCommission = user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Ops) || user.IsInRole(AppRoles.Seller);
        return new OrderDetailDto(
            o.Id, o.OrderNumber, o.Status, o.Subtotal, o.CommissionPercent,
            showCommission ? o.CommissionAmount : 0,
            o.Total, o.ShippingName, o.Address, o.City, o.State, o.Pin, o.Phone,
            o.CreatedAt, o.PaidAt, o.PackedAt, o.ShippedAt, o.OutForDeliveryAt, o.DeliveredAt, o.CancelledAt,
            lines.Select(l => new OrderLineDto(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal,
                showCommission ? l.CommissionAmount : 0,
                showCommission ? l.SellerEarning : 0)).ToList());
    }
}

public class ProductQuery
{
    public string? Q { get; set; }
    public int? CategoryId { get; set; }
    public string? Brand { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public double? MinRating { get; set; }
    public bool? InStock { get; set; }
    public string? Sort { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}
