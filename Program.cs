using ZaidProfileRag;
using ZaidProfileRag.Constants;
using ZaidProfileRag.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

if (args.Contains("--verify-chunker", StringComparer.OrdinalIgnoreCase))
{
    Environment.Exit(OfflineProfileVerification.Run(builder.Environment.ContentRootPath));
}

var chatRateLimitPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:Chat:PermitLimit") ?? 10;
var chatRateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Chat:WindowSeconds") ?? 60;
var transcribeRateLimitPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:Transcribe:PermitLimit") ?? 5;
var transcribeRateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Transcribe:WindowSeconds") ?? 60;
var warmupRateLimitPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:Warmup:PermitLimit") ?? 10;
var warmupRateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Warmup:WindowSeconds") ?? 60;

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Azure App Service terminates TLS and appends one client hop. Trust that single hop only so
    // caller-supplied X-Forwarded-For prefixes cannot rotate rate-limit partitions.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 1;
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = ChatLimits.MaxAudioMultipartBytes;
});

builder.Services.Configure<IISServerOptions>(options =>
{
    options.MaxRequestBodySize = ChatLimits.MaxAudioMultipartBytes;
});

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = ChatLimits.MaxAudioMultipartBytes;
});

var configuredOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var allowedOriginList = configuredOrigins
    .Concat([SiteOrigins.Production])
    .Where(static o => !string.IsNullOrWhiteSpace(o))
    .Select(AllowedOriginOptions.Normalize)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToList();

var allowLoopback = builder.Environment.IsDevelopment();
if (!allowLoopback)
{
    // Never honor localhost / loopback origins outside Development, even if present in config.
    allowedOriginList.RemoveAll(IsLoopbackOrigin);
}

var allowedOrigins = new AllowedOriginOptions(allowedOriginList, allowLoopback);
builder.Services.AddSingleton(allowedOrigins);
builder.Services.AddCors(options =>
{
    options.AddPolicy("Site", policy =>
        policy.SetIsOriginAllowed(allowedOrigins.Contains)
            .WithMethods("GET", "POST", "OPTIONS")
            .AllowAnyHeader());
});

builder.Services.AddControllers();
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
    options.AddPolicy("transcribe", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientIpAddress(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, transcribeRateLimitPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, transcribeRateLimitWindowSeconds)),
                QueueLimit = 0
            }));
    options.AddPolicy("warmup", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientIpAddress(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, warmupRateLimitPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, warmupRateLimitWindowSeconds)),
                QueueLimit = 0
            }));
});
builder.Services.AddSingleton<AboutService>();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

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
app.UseResponseCompression();
app.UseCors("Site");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errorApp =>
    {
        errorApp.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "Sorry, the assistant is temporarily unavailable. Please try again shortly.\n\n" +
                "Want to reach Zaid directly? " +
                "Email: zaid.s.dev@gmail.com · " +
                "WhatsApp: https://wa.me/923352996065 · " +
                "Phone: +923352996065 · " +
                "LinkedIn: https://linkedin.com/in/zaid-s-dev");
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
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(self), geolocation=()";
    await next();
});

var staticFileOptions = new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var name = ctx.File.Name;
        var headers = ctx.Context.Response.Headers;

        if (name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-cache";
            return;
        }

        if (name.EndsWith(".css", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
        {
            // Short cache so CSS/JS updates ship without hashed filenames.
            headers.CacheControl = "public,max-age=86400";
            return;
        }

        headers.CacheControl = "public,max-age=31536000,immutable";
    }
};

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    staticBranch =>
    {
        staticBranch.UseDefaultFiles();
        staticBranch.UseStaticFiles(staticFileOptions);
    });
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapGet("/error", () => Results.Problem(
    title: "Something went wrong",
    statusCode: StatusCodes.Status500InternalServerError));
app.MapControllers();

app.Run();

static bool IsLoopbackOrigin(string origin)
{
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        return false;

    return AllowedOriginOptions.IsLoopbackHost(uri.Host);
}

static string GetClientIpAddress(HttpContext httpContext)
{
    // Prefer RemoteIpAddress after UseForwardedHeaders (ForwardLimit=1) so rate limits
    // key off the proxy-validated client IP, not a spoofable raw header prefix.
    return httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
