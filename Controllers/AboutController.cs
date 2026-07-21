using GetToKnowZaid.Constants;
using GetToKnowZaid.Models;
using GetToKnowZaid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GetToKnowZaid.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AboutController : ControllerBase
{
    private readonly AboutService _aboutService;
    private readonly ILogger<AboutController> _logger;

    public AboutController(AboutService aboutService, ILogger<AboutController> logger)
    {
        _aboutService = aboutService;
        _logger = logger;
    }

    [HttpPost("ask")]
    [EnableRateLimiting("chat")]
    public async Task Ask([FromBody] ChatRequest? request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Question))
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            Response.ContentType = "text/plain; charset=utf-8";
            await Response.WriteAsync("Question is required.", cancellationToken);
            return;
        }

        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            Response.ContentType = "text/plain; charset=utf-8";
            await Response.WriteAsync(
                $"Question must be {ChatLimits.MaxQuestionLength} characters or fewer.",
                cancellationToken);
            return;
        }

        HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

        Response.ContentType = "text/plain; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";

        try
        {
            await foreach (var update in _aboutService.StreamChatAnswerAsync(
                request.Question.Trim(),
                request.ConversationId,
                cancellationToken))
            {
                if (update.ConversationId is not null)
                {
                    Response.Headers["X-Conversation-Id"] = update.ConversationId;
                }

                if (update.Delta is not null)
                {
                    await Response.WriteAsync(update.Delta, cancellationToken);
                    await Response.Body.FlushAsync(cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Chat request cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat request failed.");
            if (!Response.HasStarted)
            {
                Response.StatusCode = StatusCodes.Status500InternalServerError;
                await Response.WriteAsync(
                    "Sorry, the assistant is temporarily unavailable. Please try again shortly.\n\n" +
                    "Want to reach Zaid directly? " +
                    "Email: zaid.s.dev@gmail.com · " +
                    "WhatsApp: https://wa.me/923352996065 · " +
                    "Phone: +923352996065 · " +
                    "LinkedIn: https://linkedin.com/in/zaid-s-dev",
                    cancellationToken);
            }
        }
    }
}
