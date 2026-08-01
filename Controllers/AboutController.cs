using ZaidProfileRag.Constants;
using ZaidProfileRag.Models;
using ZaidProfileRag.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ZaidProfileRag.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AboutController : ControllerBase
{
    private readonly AboutService _aboutService;
    private readonly AllowedOriginOptions _allowedOrigins;
    private readonly ILogger<AboutController> _logger;

    public AboutController(
        AboutService aboutService,
        AllowedOriginOptions allowedOrigins,
        ILogger<AboutController> logger)
    {
        _aboutService = aboutService;
        _allowedOrigins = allowedOrigins;
        _logger = logger;
    }

    [HttpGet("warmup")]
    [HttpPost("warmup")]
    [EnableRateLimiting("warmup")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Warmup(CancellationToken cancellationToken)
    {
        if (!AudioUploadValidator.IsAllowedOrigin(Request, _allowedOrigins))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Forbidden." });
        }

        try
        {
            await _aboutService.WarmupAsync(cancellationToken);
            return Ok(new { ready = true });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return NoContent();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Chat warmup failed.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { ready = false });
        }
    }

    [HttpPost("ask")]
    [EnableRateLimiting("chat")]
    public async Task Ask([FromBody] ChatRequest? request, CancellationToken cancellationToken)
    {
        if (!AudioUploadValidator.IsAllowedOrigin(Request, _allowedOrigins))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            Response.ContentType = "text/plain; charset=utf-8";
            await Response.WriteAsync("Forbidden.", cancellationToken);
            return;
        }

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
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Chat request timed out.");
            if (!Response.HasStarted)
            {
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await Response.WriteAsync(
                    "Sorry, that took too long. Please try a shorter question.\n\n" +
                    ContactInfo.PlainReachOut,
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat request failed.");
            if (!Response.HasStarted)
            {
                Response.StatusCode = StatusCodes.Status500InternalServerError;
                await Response.WriteAsync(
                    "Sorry, the assistant is temporarily unavailable. Please try again shortly.\n\n" +
                    ContactInfo.PlainReachOut,
                    cancellationToken);
            }
        }
    }

    [HttpPost("transcribe")]
    [EnableRateLimiting("transcribe")]
    [RequestSizeLimit(ChatLimits.MaxAudioMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ChatLimits.MaxAudioMultipartBytes)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Transcribe(CancellationToken cancellationToken)
    {
        if (!AudioUploadValidator.IsAllowedOrigin(Request, _allowedOrigins))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Forbidden." });
        }

        if (!Request.HasFormContentType)
        {
            return BadRequest(new { error = "Expected multipart audio upload." });
        }

        IFormFile? audio;
        try
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            audio = form.Files.GetFile("audio");
        }
        catch (InvalidDataException)
        {
            return BadRequest(new { error = "Invalid or oversized upload." });
        }
        catch (BadHttpRequestException)
        {
            return BadRequest(new { error = "Invalid or oversized upload." });
        }

        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new { error = "Audio file is required." });
        }

        if (audio.Length < ChatLimits.MinAudioUploadBytes)
        {
            return BadRequest(new { error = "Audio clip is too short." });
        }

        if (audio.Length > ChatLimits.MaxAudioUploadBytes)
        {
            return BadRequest(new { error = "Audio clip is too large." });
        }

        var declaredType = audio.ContentType;
        if (!AudioUploadValidator.IsAllowedContentType(declaredType))
        {
            return BadRequest(new { error = "Unsupported audio type." });
        }

        var contentType = AudioUploadValidator.NormalizeContentType(declaredType);
        byte[] bytes;
        try
        {
            bytes = await ReadUploadInMemoryAsync(audio, ChatLimits.MaxAudioUploadBytes, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return BadRequest(new { error = "Audio clip is too large." });
        }

        if (!AudioUploadValidator.MatchesMagicBytes(bytes, contentType))
        {
            return BadRequest(new { error = "Unsupported audio type." });
        }

        try
        {
            var text = await _aboutService.TranscribeAudioAsync(bytes, contentType, cancellationToken);
            if (string.IsNullOrWhiteSpace(text))
            {
                return BadRequest(new { error = "Could not understand that audio. Try again." });
            }

            return Ok(new TranscribeResponse(text));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return NoContent();
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Transcription timed out.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Transcription timed out. Please try again." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Transcription failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "Transcription is temporarily unavailable. Please try again." });
        }
    }

    private static async Task<byte[]> ReadUploadInMemoryAsync(
        IFormFile file,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        await using var upload = file.OpenReadStream();
        using var buffer = new MemoryStream(capacity: (int)Math.Min(file.Length, maxBytes));
        var chunk = new byte[8192];
        long total = 0;

        while (true)
        {
            var read = await upload.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken);
            if (read == 0)
                break;

            total += read;
            if (total > maxBytes)
                throw new InvalidDataException("Upload exceeds size limit.");

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }
}
