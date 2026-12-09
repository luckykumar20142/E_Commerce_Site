using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ECB.Web.Data;

public class Category
{
    public int Id { get; set; }
    [MaxLength(80)] public string Name { get; set; } = "";
    [MaxLength(80)] public string Slug { get; set; } = "";
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class SellerProfile
{
    [Key] public string UserId { get; set; } = "";
    public ApplicationUser? User { get; set; }
    [MaxLength(120)] public string ShopName { get; set; } = "";
    public bool IsApproved { get; set; } = true;
}

public class Product
{
    public int Id { get; set; }
    public string SellerId { get; set; } = "";
    public ApplicationUser? Seller { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    [MaxLength(160)] public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    [MaxLength(80)] public string Brand { get; set; } = "";
    [MaxLength(500)] public string ImageUrl { get; set; } = "";
    [Column(TypeName = "decimal(18,2)")] public decimal Price { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? CompareAtPrice { get; set; }
    public int Stock { get; set; }
    public double Rating { get; set; }
    public int ReviewCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class PlatformSetting
{
    public int Id { get; set; }
    [Column(TypeName = "decimal(5,2)")] public decimal CommissionPercent { get; set; } = 10m;
}

public class CartItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
}

public class ShopOrder
{
    public int Id { get; set; }
    [MaxLength(24)] public string OrderNumber { get; set; } = "";
    public string UserId { get; set; } = "";
    public ApplicationUser? User { get; set; }
    [MaxLength(32)] public string Status { get; set; } = OrderStatuses.PendingPayment;
    [Column(TypeName = "decimal(18,2)")] public decimal Subtotal { get; set; }
    [Column(TypeName = "decimal(5,2)")] public decimal CommissionPercent { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal CommissionAmount { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Total { get; set; }
    [MaxLength(120)] public string ShippingName { get; set; } = "";
    [MaxLength(240)] public string Address { get; set; } = "";
    [MaxLength(80)] public string City { get; set; } = "";
    [MaxLength(80)] public string State { get; set; } = "";
    [MaxLength(12)] public string Pin { get; set; } = "";
    [MaxLength(20)] public string Phone { get; set; } = "";
    [MaxLength(64)] public string? RazorpayOrderId { get; set; }
    [MaxLength(64)] public string? RazorpayPaymentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    public DateTime? PackedAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? OutForDeliveryAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public ICollection<OrderLine> Lines { get; set; } = new List<OrderLine>();
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public ShopOrder? Order { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string SellerId { get; set; } = "";
    [MaxLength(160)] public string ProductName { get; set; } = "";
    [Column(TypeName = "decimal(18,2)")] public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal LineTotal { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal CommissionAmount { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal SellerEarning { get; set; }
}

public static class OrderStatuses
{
    public const string PendingPayment = "PendingPayment";
    public const string Paid = "Paid";
    public const string Packed = "Packed";
    public const string Shipped = "Shipped";
    public const string OutForDelivery = "OutForDelivery";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";
}
