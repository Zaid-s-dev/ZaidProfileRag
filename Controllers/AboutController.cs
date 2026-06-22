using GetToKnowZaid.Models;
using GetToKnowZaid.Services;
using Microsoft.AspNetCore.Mvc;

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
    public async Task<IActionResult> Ask([FromBody] QuestionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return BadRequest(new { error = "Question is required." });
        }

        var answer = await _aboutService.GetAnswerAsync(request.Question);
        return Ok(new { answer });
    }
}
