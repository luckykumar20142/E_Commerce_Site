namespace ECB.Web.Services;

public class CookieForwardHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var context = accessor.HttpContext;
        if (context is not null && context.Request.Headers.TryGetValue("Cookie", out var cookie))
        {
            request.Headers.Remove("Cookie");
            request.Headers.TryAddWithoutValidation("Cookie", cookie.ToString());
        }
        return base.SendAsync(request, cancellationToken);
    }
}
