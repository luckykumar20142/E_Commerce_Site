using Microsoft.AspNetCore.Identity;

namespace ECB.Web.Data;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = "";
}
