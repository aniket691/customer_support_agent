using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SupportAgent.API.Security;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;

namespace SupportAgent.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth, IAntiforgery antiforgery, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("xsrf")]
    [IgnoreAntiforgeryToken]
    public IActionResult Xsrf()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
    }

    [HttpPost("register")]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<CurrentUserDto>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        await auth.RegisterAsync(request, cancellationToken);
        var (user, session) = await auth.LoginAsync(new LoginRequest(request.Email, request.Password), cancellationToken);
        AuthCookies.Set(Response, session);
        antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(user);
    }

    [HttpPost("login")]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<CurrentUserDto>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var (user, session) = await auth.LoginAsync(request, cancellationToken);
        AuthCookies.Set(Response, session);
        antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(user);
    }

    [HttpPost("refresh")]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<CurrentUserDto>> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh))
        {
            return Unauthorized();
        }

        var (user, session) = await auth.RefreshAsync(refresh, cancellationToken);
        AuthCookies.Set(Response, session);
        return Ok(user);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await auth.LogoutAsync(currentUser.UserId, cancellationToken);
        AuthCookies.Clear(Response);
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken cancellationToken) =>
        Ok(await auth.MeAsync(cancellationToken));
}

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/customers")]
public sealed class CustomersController(IAuthService auth) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken cancellationToken) =>
        Ok(await auth.MeAsync(cancellationToken));
}

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/orders")]
public sealed class OrdersController(IOrderService orders) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> List(CancellationToken cancellationToken) =>
        Ok(await orders.GetMineAsync(cancellationToken));

    [HttpGet("{orderNumber}")]
    public async Task<ActionResult<OrderDto>> Get(string orderNumber, CancellationToken cancellationToken) =>
        Ok(await orders.GetAsync(orderNumber, cancellationToken));

    [HttpGet("{orderNumber}/tracking")]
    public async Task<ActionResult<TrackingDto>> Tracking(string orderNumber, CancellationToken cancellationToken) =>
        Ok(await orders.GetTrackingAsync(orderNumber, cancellationToken));

    [HttpPost("{orderNumber}/cancellation-preview")]
    public async Task<ActionResult<CancellationPreviewDto>> Preview(string orderNumber, CancellationToken cancellationToken) =>
        Ok(await orders.PreviewCancellationAsync(orderNumber, cancellationToken));

    [HttpPost("{orderNumber}/cancel")]
    public async Task<ActionResult<OrderDto>> Cancel(string orderNumber, CancelOrderRequest request, CancellationToken cancellationToken) =>
        Ok(await orders.CancelAsync(orderNumber, request.ConfirmationToken, cancellationToken));
}

[ApiController]
[Authorize]
[Route("api/conversations")]
public sealed class ConversationsController(
    IConversationService conversations,
    ISupportTurnService turns,
    IEscalationService escalations,
    ICurrentUser currentUser) : ControllerBase
{
    [Authorize(Roles = "Customer")]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConversationDto>>> List(CancellationToken cancellationToken) =>
        Ok(await conversations.ListMineAsync(cancellationToken));

    [Authorize(Roles = "Customer")]
    [HttpPost]
    public async Task<ActionResult<ConversationDto>> Create(CreateConversationRequest request, CancellationToken cancellationToken) =>
        Ok(await conversations.CreateAsync(request, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ConversationDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await conversations.GetAsync(id, cancellationToken));

    [HttpGet("{id:guid}/messages")]
    public async Task<ActionResult<IReadOnlyList<MessageDto>>> Messages(Guid id, CancellationToken cancellationToken) =>
        Ok(await conversations.ListMessagesAsync(id, cancellationToken));

    [Authorize(Roles = "Customer")]
    [HttpPost("{id:guid}/messages")]
    public async Task<ActionResult<AssistantTurnDto>> Send(Guid id, SendMessageRequest request, CancellationToken cancellationToken) =>
        Ok(await turns.SendAsync(id, request.Text, cancellationToken));

    [Authorize(Roles = "Customer")]
    [HttpPost("{id:guid}/escalate")]
    public async Task<ActionResult<TicketDto>> Escalate(Guid id, EscalateRequest request, CancellationToken cancellationToken) =>
        Ok(await escalations.EscalateAsync(id, request.Reason, cancellationToken));

    [Authorize(Roles = "Customer")]
    [HttpGet("mine-check")]
    public ActionResult<Guid?> Customer() => Ok(currentUser.CustomerId);
}

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/voice")]
[RequestSizeLimit(8_000_000)]
public sealed class VoiceController(ISpeechToTextService speechToText, ITextToSpeechService textToSpeech) : ControllerBase
{
    [HttpPost("transcriptions")]
    public async Task<ActionResult<TranscriptionResult>> Transcribe(IFormFile? audio, [FromForm] string? draftTranscript, CancellationToken cancellationToken)
    {
        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new { title = "An audio recording is required.", status = 400 });
        }

        await using var stream = audio.OpenReadStream();
        return Ok(await speechToText.TranscribeAsync(stream, audio.FileName, draftTranscript, cancellationToken));
    }

    [HttpPost("speech")]
    public async Task<ActionResult<SpeechResult>> Speak(SpeechRequest request, CancellationToken cancellationToken) =>
        Ok(await textToSpeech.SynthesizeAsync(request.Text, cancellationToken));
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin")]
public sealed class AdminController(
    IAdminMetricsService metrics,
    IConversationService conversations,
    IEscalationService tickets,
    IKnowledgeBaseService knowledge,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("metrics")]
    public async Task<ActionResult<AdminMetricsDto>> Metrics(CancellationToken cancellationToken) =>
        Ok(await metrics.GetOverviewAsync(cancellationToken));

    [HttpGet("queries/common")]
    public async Task<ActionResult<IReadOnlyList<IntentCountDto>>> Queries(CancellationToken cancellationToken)
    {
        var overview = await metrics.GetOverviewAsync(cancellationToken);
        return Ok(overview.CommonQueries);
    }

    [HttpGet("conversations")]
    public async Task<ActionResult<IReadOnlyList<ConversationDto>>> Conversations(CancellationToken cancellationToken) =>
        Ok(await conversations.ListAllAsync(cancellationToken));

    [HttpGet("tickets")]
    public async Task<ActionResult<IReadOnlyList<TicketDto>>> Tickets(CancellationToken cancellationToken) =>
        Ok(await tickets.ListAsync(cancellationToken));

    [HttpPatch("tickets/{id:guid}")]
    public async Task<ActionResult<TicketDto>> UpdateTicket(Guid id, UpdateTicketRequest request, CancellationToken cancellationToken) =>
        Ok(await tickets.UpdateStatusAsync(id, request.Status, cancellationToken));

    [HttpGet("knowledge/documents")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeDocumentDto>>> Documents(CancellationToken cancellationToken) =>
        Ok(await knowledge.ListAsync(cancellationToken));

    [HttpPost("knowledge/documents")]
    [RequestSizeLimit(12_000_000)]
    public async Task<ActionResult<KnowledgeDocumentDto>> Upload([FromForm] string title, [FromForm] string? category, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await knowledge.UploadAsync(currentUser.UserId, title, category ?? "general", file.FileName, file.ContentType, stream, cancellationToken));
    }

    [HttpPost("knowledge/documents/{id:guid}/reindex")]
    public async Task<IActionResult> Reindex(Guid id, CancellationToken cancellationToken)
    {
        await knowledge.ReindexAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpDelete("knowledge/documents/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await knowledge.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
