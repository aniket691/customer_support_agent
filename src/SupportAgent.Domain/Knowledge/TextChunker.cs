namespace SupportAgent.Domain.Knowledge;

public static class TextChunker
{
    public static IReadOnlyList<string> Chunk(string text, int size = 500, int overlap = 80)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var normalized = text.Replace("\r\n", "\n").Trim();
        if (normalized.Length <= size)
        {
            return [normalized];
        }

        var chunks = new List<string>();
        var start = 0;
        while (start < normalized.Length)
        {
            var length = Math.Min(size, normalized.Length - start);
            var slice = normalized.Substring(start, length).Trim();
            if (slice.Length > 0)
            {
                chunks.Add(slice);
            }

            if (start + length >= normalized.Length)
            {
                break;
            }

            start += Math.Max(1, size - overlap);
        }

        return chunks;
    }
}
