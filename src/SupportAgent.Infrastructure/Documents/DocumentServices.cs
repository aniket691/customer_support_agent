using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Contracts;

namespace SupportAgent.Infrastructure.Documents;

public sealed class DocumentOptions
{
    public string StoragePath { get; set; } = "App_Data/knowledge";
}

public sealed class LocalDocumentStorage(IOptions<DocumentOptions> options) : IDocumentStorage
{
    public async Task<string> SaveAsync(Guid documentId, string fileName, Stream content, CancellationToken cancellationToken)
    {
        var directory = Path.GetFullPath(options.Value.StoragePath);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{documentId}{Path.GetExtension(fileName)}");
        await using var file = File.Create(path);
        await content.CopyToAsync(file, cancellationToken);
        return path;
    }

    public Task<Stream> OpenAsync(string storagePath, CancellationToken cancellationToken) =>
        Task.FromResult<Stream>(File.OpenRead(storagePath));

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken)
    {
        if (File.Exists(storagePath))
        {
            File.Delete(storagePath);
        }

        return Task.CompletedTask;
    }
}

public sealed class DocumentTextExtractor : IDocumentTextExtractor
{
    public IReadOnlyList<ExtractedPage> ExtractPages(string fileName, Stream content)
    {
        if (fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            using var document = PdfDocument.Open(content);
            return document.GetPages()
                .Select(page => new ExtractedPage(page.Number, page.Text ?? string.Empty))
                .Where(page => !string.IsNullOrWhiteSpace(page.Text))
                .ToList();
        }

        using var reader = new StreamReader(content, leaveOpen: true);
        return [new ExtractedPage(null, reader.ReadToEnd())];
    }
}
