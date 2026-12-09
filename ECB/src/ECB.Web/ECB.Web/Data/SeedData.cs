using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ECB.Web.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (db.Database.IsSqlite())
        {
            await db.Database.EnsureCreatedAsync();
        }
        else
        {
            await db.Database.MigrateAsync();
        }

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AppRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var who in new[] { "admin", "ops", "seller", "customer" })
        {
            await RenameDemoUser(users, $"{who}@ecb.local", $"{who}@quickshoppingkart.local");
        }
        await EnsureUser(users, db, "admin@quickshoppingkart.local", "QuickShoppingKart Admin", AppRoles.Admin, null);
        await EnsureUser(users, db, "ops@quickshoppingkart.local", "Platform Ops", AppRoles.Ops, null);
        var seller = await EnsureUser(users, db, "seller@quickshoppingkart.local", "Demo Seller", AppRoles.Seller, "QuickShoppingKart Official Store");
        await EnsureUser(users, db, "customer@quickshoppingkart.local", "Demo Customer", AppRoles.Customer, null);

        // Rebrand data created by earlier versions
        foreach (var profile in await db.SellerProfiles.Where(s => s.ShopName == "ECB Official Store").ToListAsync())
        {
            profile.ShopName = "QuickShoppingKart Official Store";
        }
        foreach (var product in await db.Products.Where(p => p.Brand == "ECB Press").ToListAsync())
        {
            product.Brand = "QSK Press";
        }
        await db.SaveChangesAsync();

        if (!await db.PlatformSettings.AnyAsync())
        {
            db.PlatformSettings.Add(new PlatformSetting { CommissionPercent = 10m });
        }

        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new Category { Name = "Electronics", Slug = "electronics" },
                new Category { Name = "Fashion", Slug = "fashion" },
                new Category { Name = "Home & Kitchen", Slug = "home-kitchen" },
                new Category { Name = "Beauty", Slug = "beauty" },
                new Category { Name = "Sports", Slug = "sports" },
                new Category { Name = "Books", Slug = "books" });
            await db.SaveChangesAsync();
        }

        if (!await db.Products.AnyAsync())
        {
            var cats = await db.Categories.ToDictionaryAsync(c => c.Slug);
            db.Products.AddRange(
                P(seller.Id, cats["electronics"].Id, "Noise-cancelling headphones", "Over-ear wireless headphones with 30-hour battery.", "SoundPeak", 7999, 9999, 24, 4.6, 128),
                P(seller.Id, cats["electronics"].Id, "6.7\" 5G smartphone", "AMOLED display, 128GB storage, dual SIM.", "NexTel", 24999, 28999, 18, 4.4, 340),
                P(seller.Id, cats["electronics"].Id, "USB-C power bank 20000mAh", "Fast charge power bank for phones and tablets.", "VoltGo", 1899, 2499, 80, 4.3, 91),
                P(seller.Id, cats["fashion"].Id, "Cotton crew-neck tee", "Breathable everyday t-shirt, unisex fit.", "PlainThread", 599, 899, 120, 4.2, 64),
                P(seller.Id, cats["fashion"].Id, "Running sneakers", "Cushioned sole, knit upper, sizes 6–11.", "StrideLab", 3499, 4299, 40, 4.5, 210),
                P(seller.Id, cats["home-kitchen"].Id, "Stainless steel kettle 1.7L", "Auto shut-off, boil-dry protection.", "HomeBrew", 1299, null, 35, 4.1, 48),
                P(seller.Id, cats["home-kitchen"].Id, "Non-stick cookware set", "5-piece set with glass lids.", "ChefNest", 4599, 5999, 22, 4.0, 77),
                P(seller.Id, cats["beauty"].Id, "Vitamin C serum 30ml", "Brightening daily serum for all skin types.", "GlowNote", 899, 1199, 60, 4.7, 155),
                P(seller.Id, cats["sports"].Id, "Yoga mat 6mm", "Non-slip TPE mat with carry strap.", "FlexForm", 1099, 1499, 50, 4.4, 88),
                P(seller.Id, cats["sports"].Id, "Adjustable dumbbells 20kg", "Pair of adjustable home gym dumbbells.", "IronDaily", 6999, 8499, 12, 4.3, 39),
                P(seller.Id, cats["books"].Id, "The Marketplace Playbook", "Practical guide to selling online.", "QSK Press", 499, null, 200, 4.8, 22),
                P(seller.Id, cats["books"].Id, "Home cooking in 30 minutes", "Weeknight recipes with pantry staples.", "Kitchen Press", 399, 499, 150, 4.2, 17)
            );
        }

        await db.SaveChangesAsync();
    }

    private static Product P(string sellerId, int categoryId, string name, string description, string brand,
        decimal price, decimal? compare, int stock, double rating, int reviews) => new()
    {
        SellerId = sellerId,
        CategoryId = categoryId,
        Name = name,
        Description = description,
        Brand = brand,
        ImageUrl = $"https://picsum.photos/seed/{Uri.EscapeDataString(name)}/640/640",
        Price = price,
        CompareAtPrice = compare,
        Stock = stock,
        Rating = rating,
        ReviewCount = reviews,
        IsActive = true,
        CreatedAt = DateTime.UtcNow.AddDays(-Random.Shared.Next(2, 40))
    };

    private static async Task RenameDemoUser(UserManager<ApplicationUser> users, string oldEmail, string newEmail)
    {
        var user = await users.FindByEmailAsync(oldEmail);
        if (user is null || await users.FindByEmailAsync(newEmail) is not null)
        {
            return;
        }
        user.Email = newEmail;
        user.UserName = newEmail;
        if (user.FullName == "ECB Admin") user.FullName = "QuickShoppingKart Admin";
        await users.UpdateAsync(user);
    }

    private static async Task<ApplicationUser> EnsureUser(UserManager<ApplicationUser> users, ApplicationDbContext db,
        string email, string name, string role, string? shop)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = name
            };
            var result = await users.CreateAsync(user, "Demo@12345");
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }

        if (!await users.IsInRoleAsync(user, role))
        {
            await users.AddToRoleAsync(user, role);
        }

        if (role == AppRoles.Seller && !await db.SellerProfiles.AnyAsync(s => s.UserId == user.Id))
        {
            db.SellerProfiles.Add(new SellerProfile
            {
                UserId = user.Id,
                ShopName = shop ?? $"{name} Shop",
                IsApproved = true
            });
            await db.SaveChangesAsync();
        }

        return user;
    }
}
