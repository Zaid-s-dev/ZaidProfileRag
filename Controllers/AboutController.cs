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

    public AboutController(AboutService aboutService)
    {
        _aboutService = aboutService;
    }

    [HttpPost("ask")]
    [EnableRateLimiting("chat")]
    public async Task Ask([FromBody] ChatRequest request, CancellationToken cancellationToken)
    {
        HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

        Response.ContentType = "text/plain; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";

        await foreach (var update in _aboutService.StreamChatAnswerAsync(
            request.Question,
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
}
