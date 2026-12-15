using Microsoft.AspNetCore.Http;

namespace Aizen.Core.Starter.Abstraction.Middleware;

public class AizenRequestResponseMiddleware
{
    private readonly RequestDelegate next;

    public AizenRequestResponseMiddleware(RequestDelegate Next)
    {
        next = Next;
    }

    public Task Invoke(HttpContext httpContext)
    {
        return next.Invoke(httpContext);
    }
}