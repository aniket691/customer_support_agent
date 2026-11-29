using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;

namespace SupportAgent.API.Realtime;

[Authorize]
public sealed class SupportHub(IConversationService conversations, ITurnCancellation turns) : Hub
{
    public async Task JoinConversation(Guid conversationId)
    {
        try
        {
            await conversations.GetAsync(conversationId, Context.ConnectionAborted);
        }
        catch (NotFoundException)
        {
            throw new HubException("Conversation was not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, Group(conversationId));
    }

    public Task Interrupt(Guid conversationId)
    {
        turns.Cancel(conversationId);
        return Task.CompletedTask;
    }

    public static string Group(Guid conversationId) => $"conversation:{conversationId}";
}

public sealed class SignalRConversationNotifier(IHubContext<SupportHub> hub) : IConversationNotifier
{
    public Task StateChangedAsync(Guid conversationId, string state, CancellationToken cancellationToken) =>
        hub.Clients.Group(SupportHub.Group(conversationId)).SendAsync("StateChanged", state, cancellationToken);

    public Task DeltaAsync(Guid conversationId, string delta, CancellationToken cancellationToken) =>
        hub.Clients.Group(SupportHub.Group(conversationId)).SendAsync("AssistantDelta", delta, cancellationToken);

    public Task CompletedAsync(Guid conversationId, AssistantTurnDto turn, CancellationToken cancellationToken) =>
        hub.Clients.Group(SupportHub.Group(conversationId)).SendAsync("TurnCompleted", turn, cancellationToken);
}
