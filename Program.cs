using GetToKnowZaid.Services;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

var chatRateLimitPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:Chat:PermitLimit") ?? 10;
var chatRateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Chat:WindowSeconds") ?? 60;

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("chat", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientIpAddress(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, chatRateLimitPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, chatRateLimitWindowSeconds)),
                QueueLimit = 0
            }));
});
builder.Services.AddSingleton<AboutService>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.MapControllers();

app.Run();

static string GetClientIpAddress(HttpContext httpContext)
{
    return httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}