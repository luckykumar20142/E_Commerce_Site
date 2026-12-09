namespace ECB.Web.Data;

public static class AppRoles
{
    public const string Customer = "Customer";
    public const string Seller = "Seller";
    public const string Admin = "Admin";
    public const string Ops = "Ops";

    public static readonly string[] All = [Customer, Seller, Admin, Ops];
}
