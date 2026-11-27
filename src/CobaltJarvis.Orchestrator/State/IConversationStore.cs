using System.Collections.Concurrent;
using Microsoft.Extensions.AI;

namespace CobaltJarvis.Orchestrator.State;

public interface IConversationStore
{
    List<ChatMessage> GetOrCreateHistory(Guid sessionId);
    void TrimIfNeeded(Guid sessionId, int maxMessages = 24);
}

public sealed class InMemoryConversationStore : IConversationStore
{
    private readonly ConcurrentDictionary<Guid, List<ChatMessage>> _sessions = new();

    public List<ChatMessage> GetOrCreateHistory(Guid sessionId) =>
        _sessions.GetOrAdd(sessionId, _ => []);

    public void TrimIfNeeded(Guid sessionId, int maxMessages = 24)
    {
        if (!_sessions.TryGetValue(sessionId, out var history)) return;
        lock (history)
        {
            if (history.Count > maxMessages)
            {
                history.RemoveRange(0, history.Count - maxMessages);
            }
        }
    }
}