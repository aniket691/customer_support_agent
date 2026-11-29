using SupportAgent.Application.Abstractions;
using SupportAgent.Infrastructure.Persistence;

namespace SupportAgent.API.Knowledge;

public static class SampleKnowledgeSeed
{
    public static async Task EnsureAsync(IKnowledgeBaseService knowledge, CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "KnowledgeSamples");
        if (!Directory.Exists(folder))
        {
            return;
        }

        var existing = await knowledge.ListAsync(cancellationToken);
        foreach (var path in Directory.GetFiles(folder))
        {
            var title = Path.GetFileNameWithoutExtension(path);
            if (existing.Any(document => string.Equals(document.Title, title, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            await using var stream = File.OpenRead(path);
            var contentType = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "text/plain";
            await knowledge.UploadAsync(DemoIds.AdminUserId, title, "policy", Path.GetFileName(path), contentType, stream, cancellationToken);
        }
    }
}
