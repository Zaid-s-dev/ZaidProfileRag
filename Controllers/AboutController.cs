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
    public async Task<IActionResult> Ask([FromBody] ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return BadRequest(new { error = "Question is required." });
        }

        var response = await _aboutService.GetChatAnswerAsync(request.Question, request.ConversationId);
        return Ok(response);
    }
}
