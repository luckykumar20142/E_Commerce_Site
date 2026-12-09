using System.Net.Http.Json;
using ECB.Web.Client.Models;
using Microsoft.AspNetCore.Components;

namespace ECB.Web.Client.Services;

public class ShopApiClient
{
    private readonly HttpClient http;

    public ShopApiClient(HttpClient http, NavigationManager navigation)
    {
        this.http = http;
        http.BaseAddress ??= new Uri(navigation.BaseUri);
    }
    public Task<FilterOptionsDto?> GetFiltersAsync() =>
        http.GetFromJsonAsync<FilterOptionsDto>("api/catalog/filters");

    public Task<PagedProductsDto?> SearchAsync(string queryString) =>
        http.GetFromJsonAsync<PagedProductsDto>($"api/catalog/products{queryString}");

    public Task<ProductDetailDto?> GetProductAsync(int id) =>
        http.GetFromJsonAsync<ProductDetailDto>($"api/catalog/products/{id}");

    public Task<List<CartItemDto>?> GetCartAsync() =>
        http.GetFromJsonAsync<List<CartItemDto>>("api/cart");

    public async Task<(List<CartItemDto>? Cart, string? Error)> AddToCartAsync(int productId, int qty)
    {
        var response = await http.PostAsJsonAsync("api/cart", new { productId, quantity = qty });
        return await ReadCart(response);
    }

    public async Task<(List<CartItemDto>? Cart, string? Error)> UpdateCartAsync(int itemId, int qty)
    {
        var response = await http.PutAsJsonAsync($"api/cart/{itemId}", new { quantity = qty });
        return await ReadCart(response);
    }

    public async Task<(CheckoutStartDto? Data, string? Error)> CheckoutAsync(CheckoutRequestDto body)
    {
        var response = await http.PostAsJsonAsync("api/checkout", body);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadError(response));
        }
        return (await response.Content.ReadFromJsonAsync<CheckoutStartDto>(), null);
    }

    public async Task<(OrderDetailDto? Data, string? Error)> VerifyAsync(int orderId, string rzpOrder, string payment, string signature)
    {
        var response = await http.PostAsJsonAsync("api/checkout/verify", new
        {
            orderId,
            razorpayOrderId = rzpOrder,
            razorpayPaymentId = payment,
            razorpaySignature = signature
        });
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadError(response));
        }
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(), null);
    }

    public async Task<(OrderDetailDto? Data, string? Error)> DemoPayAsync(int orderId)
    {
        var response = await http.PostAsync($"api/checkout/demo-pay/{orderId}", null);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadError(response));
        }
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(), null);
    }

    public Task<List<OrderSummaryDto>?> GetOrdersAsync() =>
        http.GetFromJsonAsync<List<OrderSummaryDto>>("api/orders");

    public Task<OrderDetailDto?> GetOrderAsync(int id) =>
        http.GetFromJsonAsync<OrderDetailDto>($"api/orders/{id}");

    public Task<List<ProductCardDto>?> GetSellerProductsAsync() =>
        http.GetFromJsonAsync<List<ProductCardDto>>("api/seller/products");

    public Task<SellerProductDto?> GetSellerProductAsync(int id) =>
        http.GetFromJsonAsync<SellerProductDto>($"api/seller/products/{id}");

    public async Task<string?> SaveSellerProductAsync(int? id, SellerProductDto body)
    {
        var response = id is null
            ? await http.PostAsJsonAsync("api/seller/products", body)
            : await http.PutAsJsonAsync($"api/seller/products/{id}", body);
        return response.IsSuccessStatusCode ? null : await ReadError(response);
    }

    public Task<SellerEarningsDto?> GetEarningsAsync() =>
        http.GetFromJsonAsync<SellerEarningsDto>("api/seller/earnings");

    public async Task<string?> UpdateStatusAsync(int orderId, string status)
    {
        var response = await http.PostAsJsonAsync($"api/seller/orders/{orderId}/status", new { status });
        return response.IsSuccessStatusCode ? null : await ReadError(response);
    }

    public Task<CommissionDto?> GetAdminCommissionAsync() =>
        http.GetFromJsonAsync<CommissionDto>("api/admin/commission");

    public async Task<string?> SaveCommissionAsync(decimal percent)
    {
        var response = await http.PutAsJsonAsync("api/admin/commission", new CommissionDto(percent));
        return response.IsSuccessStatusCode ? null : await ReadError(response);
    }

    public Task<CommissionDto?> GetOpsCommissionAsync() =>
        http.GetFromJsonAsync<CommissionDto>("api/ops/commission");

    public Task<List<SellerListDto>?> GetSellersAsync() =>
        http.GetFromJsonAsync<List<SellerListDto>>("api/ops/sellers");

    private static async Task<(List<CartItemDto>? Cart, string? Error)> ReadCart(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadError(response));
        }
        return (await response.Content.ReadFromJsonAsync<List<CartItemDto>>(), null);
    }

    private static async Task<string> ReadError(HttpResponseMessage response)
    {
        try
        {
            var dto = await response.Content.ReadFromJsonAsync<ErrorMessageDto>();
            if (!string.IsNullOrWhiteSpace(dto?.Message))
            {
                return dto.Message;
            }
        }
        catch
        {
            // ignore parse errors
        }
        return $"Request failed ({(int)response.StatusCode}).";
    }
}
