using GetToKnowZaid.Services;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

var chatRateLimitPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:Chat:PermitLimit") ?? 10;
var chatRateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Chat:WindowSeconds") ?? 60;

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = null;
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHealthChecks();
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

OpenAiApiKeyResolver.LogConfigurationPresence(builder.Configuration, app.Logger);

if (string.IsNullOrWhiteSpace(OpenAiApiKeyResolver.Resolve(builder.Configuration)))
{
    if (OpenAiApiKeyResolver.HasUnresolvedKeyVaultReference(builder.Configuration))
    {
        app.Logger.LogWarning(
            "OpenAI API key Key Vault reference could not be resolved. " +
            "Enable a system-assigned managed identity on the App Service and grant it Key Vault secret Get permission, " +
            "or use Pull reference values in Environment variables.");
    }
    else
    {
        app.Logger.LogWarning(
            "OpenAI API key is not configured. Set App Service application setting OpenAI_ApiKey or OpenAI__ApiKey.");
    }
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errorApp =>
    {
        errorApp.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "Sorry, the assistant is temporarily unavailable. Please try again shortly.");
        });
    });
    app.UseHsts();
}

// Azure App Service terminates TLS at the front-end proxy and forwards HTTP to Kestrel.
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME")))
{
    app.UseHttpsRedirection();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    staticBranch =>
    {
        staticBranch.UseDefaultFiles();
        staticBranch.UseStaticFiles();
    });
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapGet("/error", () => Results.Problem(
    title: "Something went wrong",
    statusCode: StatusCodes.Status500InternalServerError));
app.MapControllers();

app.Run();

static string GetClientIpAddress(HttpContext httpContext)
{
    var forwardedFor = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(forwardedFor))
    {
        return forwardedFor.Split(',')[0].Trim();
    }

    return httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
