using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SmartCareer.Web.Security;

public sealed class InterestPilotGate(IWebHostEnvironment environment, IConfiguration configuration)
    : IAuthorizationFilter
{
    public bool Enabled(HttpContext context)
    {
        if (!environment.IsDevelopment() || !configuration.GetValue<bool>("SmartCareer:InterestPilot"))
            return false;
        var address = context.Connection.RemoteIpAddress;
        if (address == null || !IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address))
            return false;
        var host = context.Request.Host.Host;
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!Enabled(context.HttpContext)) context.Result = new NotFoundResult();
    }
}
