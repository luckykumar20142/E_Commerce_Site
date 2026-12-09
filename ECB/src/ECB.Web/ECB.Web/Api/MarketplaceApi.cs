using System.Security.Claims;
using ECB.Web.Client.Models;
using ECB.Web.Data;
using ECB.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECB.Web.Api;

public static class MarketplaceApi
{
    public static void MapMarketplaceApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/catalog/filters", async (MarketplaceService shop, CancellationToken ct) =>
            Results.Ok(await shop.GetFiltersAsync(ct)));

        api.MapGet("/catalog/products", async (MarketplaceService shop, [AsParameters] ProductQuery query, CancellationToken ct) =>
            Results.Ok(await shop.SearchAsync(query, ct)));

        api.MapGet("/catalog/products/{id:int}", async (int id, MarketplaceService shop, CancellationToken ct) =>
        {
            var product = await shop.GetProductAsync(id, ct);
            return product is null ? Results.NotFound() : Results.Ok(product);
        });

        api.MapGet("/cart", async (MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
            Results.Ok(await shop.GetCartAsync(user.UserId(), ct))).RequireAuthorization();

        api.MapPost("/cart", async (AddCartDto body, MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await shop.AddToCartAsync(user.UserId(), body.ProductId, body.Quantity, ct));
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization();

        api.MapPut("/cart/{id:int}", async (int id, UpdateCartDto body, MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await shop.UpdateCartAsync(user.UserId(), id, body.Quantity, ct));
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization();

        api.MapPost("/checkout", async (CheckoutRequestDto body, MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await shop.StartCheckoutAsync(user.UserId(), body, ct));
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization();

        api.MapPost("/checkout/verify", async (VerifyPaymentDto body, MarketplaceService shop, ApplicationDbContext db, RazorpayService razorpay, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == body.OrderId && o.UserId == user.UserId(), ct);
            if (order is null)
            {
                return Results.NotFound();
            }
            if (order.RazorpayOrderId != body.RazorpayOrderId || !razorpay.VerifySignature(body.RazorpayOrderId, body.RazorpayPaymentId, body.RazorpaySignature))
            {
                return Results.BadRequest(new { message = "Payment verification failed." });
            }
            await shop.MarkPaidAsync(order, body.RazorpayPaymentId, ct);
            return Results.Ok(MarketplaceService.ToDetail(order, user));
        }).RequireAuthorization();

        api.MapPost("/checkout/demo-pay/{orderId:int}", async (int orderId, MarketplaceService shop, ApplicationDbContext db, RazorpayService razorpay, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (razorpay.IsConfigured)
            {
                return Results.BadRequest(new { message = "Demo pay is disabled when Razorpay keys are set." });
            }
            var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == user.UserId(), ct);
            if (order is null)
            {
                return Results.NotFound();
            }
            await shop.MarkPaidAsync(order, "demo_payment", ct);
            return Results.Ok(MarketplaceService.ToDetail(order, user));
        }).RequireAuthorization();

        api.MapGet("/orders", async (MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
            Results.Ok(await shop.GetOrdersForUserAsync(user, ct))).RequireAuthorization();

        api.MapGet("/orders/{id:int}", async (int id, MarketplaceService shop, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var order = await shop.GetOrderAsync(id, user, ct);
            return order is null ? Results.NotFound() : Results.Ok(order);
        }).RequireAuthorization();

        var seller = api.MapGroup("/seller").RequireAuthorization(policy => policy.RequireRole(AppRoles.Seller));
        seller.MapGet("/products", async (ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var items = await db.Products.AsNoTracking().Include(p => p.Category)
                .Where(p => p.SellerId == user.UserId())
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(ct);
            return Results.Ok(items.Select(MarketplaceService.ToCard));
        });
        seller.MapGet("/products/{id:int}", async (int id, ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.SellerId == user.UserId(), ct);
            return p is null
                ? Results.NotFound()
                : Results.Ok(new SellerProductDto(p.CategoryId, p.Name, p.Description, p.Brand, p.ImageUrl, p.Price, p.CompareAtPrice, p.Stock, p.IsActive));
        });
        seller.MapPost("/products", async (SellerProductDto body, ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var product = new Product
            {
                SellerId = user.UserId(),
                CategoryId = body.CategoryId,
                Name = body.Name,
                Description = body.Description,
                Brand = body.Brand,
                ImageUrl = string.IsNullOrWhiteSpace(body.ImageUrl)
                    ? $"https://picsum.photos/seed/{Uri.EscapeDataString(body.Name)}/640/640"
                    : body.ImageUrl,
                Price = body.Price,
                CompareAtPrice = body.CompareAtPrice,
                Stock = body.Stock,
                Rating = 0,
                ReviewCount = 0,
                IsActive = body.IsActive
            };
            db.Products.Add(product);
            await db.SaveChangesAsync(ct);
            return Results.Ok(product.Id);
        });
        seller.MapPut("/products/{id:int}", async (int id, SellerProductDto body, ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id && p.SellerId == user.UserId(), ct);
            if (product is null)
            {
                return Results.NotFound();
            }
            product.CategoryId = body.CategoryId;
            product.Name = body.Name;
            product.Description = body.Description;
            product.Brand = body.Brand;
            product.ImageUrl = body.ImageUrl;
            product.Price = body.Price;
            product.CompareAtPrice = body.CompareAtPrice;
            product.Stock = body.Stock;
            product.IsActive = body.IsActive;
            await db.SaveChangesAsync(ct);
            return Results.Ok();
        });
        seller.MapGet("/earnings", async (ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var lines = await db.OrderLines.AsNoTracking()
                .Include(l => l.Order)
                .Where(l => l.SellerId == user.UserId() && l.Order!.Status != OrderStatuses.PendingPayment && l.Order.Status != OrderStatuses.Cancelled)
                .ToListAsync(ct);
            var dto = new SellerEarningsDto(
                lines.Sum(l => l.LineTotal),
                lines.Sum(l => l.CommissionAmount),
                lines.Sum(l => l.SellerEarning),
                lines.Select(l => l.OrderId).Distinct().Count());
            return Results.Ok(dto);
        });
        seller.MapPost("/orders/{id:int}/status", async (int id, UpdateStatusDto body, ApplicationDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct);
            if (order is null || order.Lines.All(l => l.SellerId != user.UserId()))
            {
                return Results.NotFound();
            }
            if (!TryAdvance(order, body.Status))
            {
                return Results.BadRequest(new { message = "That status change is not allowed." });
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok();
        });

        var admin = api.MapGroup("/admin").RequireAuthorization(policy => policy.RequireRole(AppRoles.Admin));
        admin.MapGet("/commission", async (ApplicationDbContext db, CancellationToken ct) =>
        {
            var setting = await db.PlatformSettings.AsNoTracking().FirstAsync(ct);
            return Results.Ok(new CommissionDto(setting.CommissionPercent));
        });
        admin.MapPut("/commission", async (CommissionDto body, ApplicationDbContext db, CancellationToken ct) =>
        {
            if (body.Percent is < 0 or > 50)
            {
                return Results.BadRequest(new { message = "Commission must be between 0 and 50%." });
            }
            var setting = await db.PlatformSettings.FirstAsync(ct);
            setting.CommissionPercent = body.Percent;
            await db.SaveChangesAsync(ct);
            return Results.Ok(body);
        });

        var ops = api.MapGroup("/ops").RequireAuthorization(policy => policy.RequireRole(AppRoles.Admin, AppRoles.Ops));
        ops.MapGet("/commission", async (ApplicationDbContext db, CancellationToken ct) =>
        {
            var setting = await db.PlatformSettings.AsNoTracking().FirstAsync(ct);
            return Results.Ok(new CommissionDto(setting.CommissionPercent));
        });
        ops.MapGet("/sellers", async (ApplicationDbContext db, CancellationToken ct) =>
        {
            var sellers = await db.SellerProfiles.AsNoTracking().Include(s => s.User)
                .Select(s => new SellerListDto(s.UserId, s.ShopName, s.User!.Email ?? "", s.IsApproved,
                    db.Products.Count(p => p.SellerId == s.UserId)))
                .ToListAsync(ct);
            return Results.Ok(sellers);
        });
    }

    private static bool TryAdvance(ShopOrder order, string status)
    {
        var next = status.Trim();
        var allowed = order.Status switch
        {
            OrderStatuses.Paid => OrderStatuses.Packed,
            OrderStatuses.Packed => OrderStatuses.Shipped,
            OrderStatuses.Shipped => OrderStatuses.OutForDelivery,
            OrderStatuses.OutForDelivery => OrderStatuses.Delivered,
            _ => null
        };
        if (allowed != next)
        {
            return false;
        }

        order.Status = next;
        switch (next)
        {
            case OrderStatuses.Packed: order.PackedAt = DateTime.UtcNow; break;
            case OrderStatuses.Shipped: order.ShippedAt = DateTime.UtcNow; break;
            case OrderStatuses.OutForDelivery: order.OutForDeliveryAt = DateTime.UtcNow; break;
            case OrderStatuses.Delivered: order.DeliveredAt = DateTime.UtcNow; break;
        }
        return true;
    }
}

public static class ClaimsExtensions
{
    public static string UserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("User is not signed in.");
}

public record AddCartDto(int ProductId, int Quantity);
public record UpdateCartDto(int Quantity);
public record VerifyPaymentDto(int OrderId, string RazorpayOrderId, string RazorpayPaymentId, string RazorpaySignature);
public record UpdateStatusDto(string Status);
