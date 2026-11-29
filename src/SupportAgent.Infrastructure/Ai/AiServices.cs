using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Contracts;

namespace SupportAgent.Infrastructure.Ai;

public sealed class AiOptions
{
    public string LlmProvider { get; set; } = "Mock";
    public string SpeechToTextProvider { get; set; } = "Mock";
    public string TextToSpeechProvider { get; set; } = "Mock";
    public string EmbeddingsProvider { get; set; } = "Mock";
    public string? GroqApiKey { get; set; }
    public string GroqModel { get; set; } = "llama-3.3-70b-versatile";
    public string GroqWhisperModel { get; set; } = "whisper-large-v3-turbo";
    public string OllamaBaseUrl { get; set; } = "http://localhost:11434";
    public string OllamaEmbeddingModel { get; set; } = "nomic-embed-text";
}

public sealed class MockLlmService : ILLMService
{
    public Task<LlmCompletion> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        if (request.Tools.Count == 0)
        {
            var grounded = AnswerFromContext(request);
            return Task.FromResult(new LlmCompletion(grounded, null, Estimate(grounded), Estimate(grounded), "Mock", "mock-support-v1"));
        }

        var messages = request.Messages;
        var last = messages.Count == 0 ? null : messages[^1];
        LlmCompletion completion;
        if (last?.Role == "tool")
        {
            completion = new LlmCompletion(AnswerFromTool(last.Content), null, Estimate(last.Content), Estimate(last.Content), "Mock", "mock-support-v1");
        }
        else
        {
            var userText = messages.LastOrDefault(message => message.Role == "user")?.Content ?? string.Empty;
            if (IsAffirmation(userText) && TryFindPendingCancel(messages, out var token, out var orderNumber))
            {
                completion = Tool("cancel_order", $"{{\"orderNumber\":\"{orderNumber}\",\"confirmationToken\":\"{token}\"}}", userText);
            }
            else
            {
                var match = Regex.Match(userText, "ORD-\\d+", RegexOptions.IgnoreCase);
                var order = match.Success ? match.Value.ToUpperInvariant() : null;
                var lower = userText.ToLowerInvariant();
                if (order is not null && lower.Contains("refund"))
                {
                    completion = Tool("preview_refund", $"{{\"orderNumber\":\"{order}\"}}", userText);
                }
                else if (order is not null && (lower.Contains("track") || lower.Contains("delivery") || lower.Contains("where")))
                {
                    completion = Tool("get_tracking", $"{{\"orderNumber\":\"{order}\"}}", userText);
                }
                else if (order is not null && lower.Contains("cancel"))
                {
                    completion = Tool("preview_cancellation", $"{{\"orderNumber\":\"{order}\"}}", userText);
                }
                else if (order is not null)
                {
                    completion = Tool("get_order", $"{{\"orderNumber\":\"{order}\"}}", userText);
                }
                else if (lower.Contains("human") || lower.Contains("person") || lower.Contains("agent") || lower.Contains("representative"))
                {
                    completion = Tool("create_ticket", JsonSerializer.Serialize(new { reason = userText.Trim() }), userText);
                }
                else if (NeedsKnowledge(lower))
                {
                    completion = Tool("search_knowledge", JsonSerializer.Serialize(new { query = userText.Trim() }), userText);
                }
                else
                {
                    const string fallback = "I can help with orders, delivery, refunds, and company policies. I don't have that information in your account or the knowledge base.";
                    completion = new LlmCompletion(fallback, null, Estimate(userText), Estimate(fallback), "Mock", "mock-support-v1");
                }
            }
        }

        return Task.FromResult(completion);
    }

    private static LlmCompletion Tool(string name, string args, string userText) =>
        new(null, new LlmToolCall($"call_{name}", name, args), Estimate(userText), Estimate(args), "Mock", "mock-support-v1");

    private static string AnswerFromTool(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var action = root.TryGetProperty("action", out var actionValue) ? actionValue.GetString() : null;
        if (root.TryGetProperty("found", out var found) && found.ValueKind == JsonValueKind.False)
        {
            var number = root.TryGetProperty("orderNumber", out var order) ? order.GetString() : "that order";
            return $"I couldn't find order {number} on your account.";
        }

        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
        {
            return error.GetString() ?? "I could not complete that request.";
        }

        return action switch
        {
            "get_order" => $"Order {Text(root, "orderNumber")} is {Text(root, "status")}. The total is {Text(root, "total")}.",
            "get_tracking" => $"Order {Text(root, "orderNumber")} is {Text(root, "status")}. {Text(root, "detail")}",
            "preview_cancellation" when root.TryGetProperty("eligible", out var eligible) && eligible.GetBoolean() =>
                $"Order {Text(root, "orderNumber")} can be cancelled. Reply yes to confirm. I have not cancelled it yet.",
            "preview_cancellation" => Text(root, "reason"),
            "cancel_order" => $"Order {Text(root, "orderNumber")} is now {Text(root, "status")}.",
            "preview_refund" => Text(root, "reason"),
            "search_knowledge" => AnswerFromKnowledge(root),
            "create_ticket" => "I've opened a support ticket and a person will follow up.",
            _ => "I don't have that information in your account or the knowledge base."
        };
    }

    private static string AnswerFromContext(LlmRequest request)
    {
        var user = request.Messages.LastOrDefault(message => message.Role == "user")?.Content ?? string.Empty;
        var match = Regex.Match(user, @"\[(?<title>[^|\r\n]+)\| chunk \d+ \| page [^\]]+\]\s*(?<body>.*?)(?=\r?\n\[|\z)", RegexOptions.Singleline);
        if (!match.Success)
        {
            return "The knowledge base does not contain the answer.";
        }

        return $"From {match.Groups["title"].Value.Trim()}: {match.Groups["body"].Value.Trim()}";
    }

    private static string AnswerFromKnowledge(JsonElement root)
    {
        if (!root.TryGetProperty("citations", out var citations) || citations.GetArrayLength() == 0)
        {
            return "I don't have that in the knowledge base.";
        }

        var first = citations[0];
        return $"From {Text(first, "title")}: {Text(first, "excerpt")}";
    }

    private static bool TryFindPendingCancel(IReadOnlyList<LlmMessage> messages, out string token, out string orderNumber)
    {
        token = string.Empty;
        orderNumber = string.Empty;
        foreach (var message in messages.Where(item => item.Role == "tool"))
        {
            try
            {
                using var doc = JsonDocument.Parse(message.Content);
                var root = doc.RootElement;
                var action = root.TryGetProperty("action", out var actionValue) ? actionValue.GetString() : message.ToolName;
                if (action == "cancel_order" && root.TryGetProperty("success", out var success) && success.GetBoolean())
                {
                    token = string.Empty;
                }
                else if (action == "preview_cancellation" && root.TryGetProperty("eligible", out var eligible) && eligible.GetBoolean())
                {
                    token = Text(root, "confirmationToken");
                    orderNumber = Text(root, "orderNumber");
                }
            }
            catch (JsonException)
            {
                continue;
            }
        }

        return token.Length > 0 && orderNumber.Length > 0;
    }

    private static bool IsAffirmation(string text)
    {
        var value = text.Trim().ToLowerInvariant();
        return value is "yes" or "yes." or "yes!" or "confirm" or "go ahead" or "yes, cancel it"
            || (value.StartsWith("yes") && value.Length < 48);
    }

    private static bool NeedsKnowledge(string text) =>
        text.Contains("policy") || text.Contains("return") || text.Contains("warranty") || text.Contains("faq")
        || text.Contains("troubleshoot") || text.Contains("not working") || text.Contains("password") || text.Contains("account");

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) ? value.ToString() : string.Empty;

    private static int Estimate(string text) => Math.Max(1, text.Length / 4);
}

public sealed class MockSpeechToTextService : ISpeechToTextService
{
    public Task<TranscriptionResult> TranscribeAsync(Stream audio, string fileName, string? draftTranscript, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(draftTranscript))
        {
            return Task.FromResult(new TranscriptionResult(draftTranscript.Trim(), false, "Mock"));
        }

        return Task.FromResult(new TranscriptionResult(null, true, "Mock"));
    }
}

public sealed class MockTextToSpeechService : ITextToSpeechService
{
    public Task<SpeechResult> SynthesizeAsync(string text, CancellationToken cancellationToken) =>
        Task.FromResult(new SpeechResult("browser", text, "Mock"));
}

public sealed class MockEmbeddingService : IEmbeddingService
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "this", "that", "what", "how", "our", "are", "was", "you", "your", "can", "not"
    };

    public int Dimensions => 768;

    public float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (var token in Regex.Split(text.ToLowerInvariant(), "[^a-z0-9]+").Where(item => item.Length > 2 && !StopWords.Contains(item)))
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            var bucket = BitConverter.ToUInt16(hash, 0) % Dimensions;
            var sign = (hash[2] & 1) == 0 ? 1f : -1f;
            vector[bucket] += sign;
        }

        var norm = Math.Sqrt(vector.Sum(value => value * value));
        if (norm == 0)
        {
            return vector;
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= (float)norm;
        }

        return vector;
    }
}

public sealed class GroqLlmService(HttpClient http, IOptions<AiOptions> options) : ILLMService
{
    public async Task<LlmCompletion> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.GroqApiKey))
        {
            throw new InvalidOperationException("Llm__ApiKey is empty. Set it or switch Ai:LlmProvider back to Mock.");
        }

        var messages = new List<object> { new { role = "system", content = request.SystemPrompt } };
        messages.AddRange(request.Messages.Select(message => message.ToolCallId is null
            ? (object)new { role = message.Role, content = message.Content }
            : new { role = message.Role, content = message.Content, tool_call_id = message.ToolCallId }));
        var body = new Dictionary<string, object?>
        {
            ["model"] = settings.GroqModel,
            ["messages"] = messages
        };
        if (request.Tools.Count > 0)
        {
            body["tools"] = request.Tools.Select(tool => new
            {
                type = "function",
                function = new { name = tool.Name, description = tool.Description, parameters = JsonSerializer.Deserialize<JsonElement>(tool.ParametersJson) }
            });
        }
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GroqApiKey);
        httpRequest.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(httpRequest, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Groq request failed ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(json);
        var choice = doc.RootElement.GetProperty("choices")[0].GetProperty("message");
        var usage = doc.RootElement.GetProperty("usage");
        var prompt = usage.GetProperty("prompt_tokens").GetInt32();
        var completion = usage.GetProperty("completion_tokens").GetInt32();
        if (choice.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.GetArrayLength() > 0)
        {
            var call = toolCalls[0];
            return new LlmCompletion(null, new LlmToolCall(call.GetProperty("id").GetString() ?? "call", call.GetProperty("function").GetProperty("name").GetString() ?? string.Empty, call.GetProperty("function").GetProperty("arguments").GetString() ?? "{}"), prompt, completion, "Groq", settings.GroqModel);
        }

        var content = choice.TryGetProperty("content", out var contentValue) ? contentValue.GetString() : null;
        return new LlmCompletion(content, null, prompt, completion, "Groq", settings.GroqModel);
    }
}

public sealed class GroqSpeechToTextService(HttpClient http, IOptions<AiOptions> options) : ISpeechToTextService
{
    public async Task<TranscriptionResult> TranscribeAsync(Stream audio, string fileName, string? draftTranscript, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(draftTranscript))
        {
            return new TranscriptionResult(draftTranscript.Trim(), false, "Groq");
        }

        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.GroqApiKey))
        {
            throw new InvalidOperationException("Llm__ApiKey is empty. Set it or switch speech-to-text back to Mock.");
        }

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(settings.GroqWhisperModel), "model");
        var file = new StreamContent(audio);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", string.IsNullOrWhiteSpace(fileName) ? "audio.webm" : fileName);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/audio/transcriptions") { Content = form };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GroqApiKey);
        using var response = await http.SendAsync(httpRequest, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Groq transcription failed ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(json);
        return new TranscriptionResult(doc.RootElement.GetProperty("text").GetString(), false, "Groq");
    }
}

public sealed class OllamaEmbeddingService(HttpClient http, IOptions<AiOptions> options) : IEmbeddingService
{
    public int Dimensions => 768;

    public float[] Embed(string text)
    {
        var settings = options.Value;
        var body = new { model = settings.OllamaEmbeddingModel, prompt = text };
        using var response = http.PostAsJsonAsync(new Uri(new Uri(settings.OllamaBaseUrl), "/api/embeddings"), body).GetAwaiter().GetResult();
        var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Ollama embeddings are unavailable. Start Ollama or switch EmbeddingsProvider to Mock.");
        }

        using var doc = JsonDocument.Parse(json);
        var values = doc.RootElement.GetProperty("embedding").EnumerateArray().Select(item => item.GetSingle()).ToArray();
        if (values.Length != Dimensions)
        {
            throw new InvalidOperationException($"Expected a {Dimensions}-dimension embedding and received {values.Length}.");
        }

        return values;
    }
}
