namespace ECB.Web.Client.Models;

public record CategoryDto(int Id, string Name, string Slug);
public record FilterOptionsDto(List<CategoryDto> Categories, List<string> Brands, decimal MinPrice, decimal MaxPrice, decimal CommissionPercent);
public record ProductCardDto(int Id, string Name, string Brand, string ImageUrl, decimal Price, decimal? CompareAtPrice, int Stock, double Rating, int ReviewCount, int CategoryId, string CategoryName);
public record PagedProductsDto(List<ProductCardDto> Items, int Total, int Page, int PageSize);
public record ProductDetailDto(int Id, string Name, string Description, string Brand, string ImageUrl, decimal Price, decimal? CompareAtPrice, int Stock, double Rating, int ReviewCount, int CategoryId, string CategoryName, string ShopName, DateTime CreatedAt);
public record CartItemDto(int Id, int ProductId, string Name, string ImageUrl, decimal Price, int Quantity, int Stock);
public record CheckoutRequestDto(string ShippingName, string Address, string City, string State, string Pin, string Phone);
public record CheckoutStartDto(int OrderId, string OrderNumber, decimal Amount, string RazorpayKey, string RazorpayOrderId, bool RazorpayConfigured);
public record OrderSummaryDto(int Id, string OrderNumber, string Status, decimal Total, DateTime CreatedAt, int ItemCount);
public record OrderLineDto(int ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal, decimal CommissionAmount, decimal SellerEarning);
public record OrderDetailDto(
    int Id, string OrderNumber, string Status, decimal Subtotal, decimal CommissionPercent, decimal CommissionAmount, decimal Total,
    string ShippingName, string Address, string City, string State, string Pin, string Phone,
    DateTime CreatedAt, DateTime? PaidAt, DateTime? PackedAt, DateTime? ShippedAt, DateTime? OutForDeliveryAt, DateTime? DeliveredAt, DateTime? CancelledAt,
    List<OrderLineDto> Lines);
public record SellerProductDto(int CategoryId, string Name, string Description, string Brand, string ImageUrl, decimal Price, decimal? CompareAtPrice, int Stock, bool IsActive);
public record SellerEarningsDto(decimal GrossSales, decimal Commission, decimal NetPayout, int OrderCount);
public record CommissionDto(decimal Percent);
public record SellerListDto(string UserId, string ShopName, string Email, bool IsApproved, int ProductCount);

public class ErrorMessageDto
{
    public string? Message { get; set; }
}
