using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Interfaces;

namespace StudyGraph.API.Endpoints;

public sealed record TopicChatMessage(string Role, string Content);
public sealed record TopicChatRequest(TopicChatMessage[] Messages);
public sealed record TopicChatResponse(string Content);
internal sealed record OllamaResponse(TopicChatMessage? Message);

public static class TopicChatEndpoints
{
    public static IEndpointRouteBuilder MapTopicChatEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/topics/{topicId:guid}/chat", Send)
            .RequireAuthorization().WithTags("Topic chat");
        return app;
    }

    private static async Task<IResult> Send(Guid topicId, TopicChatRequest request, HttpContext context,
        [FromHeader(Name = "X-StudyGraph-Share-Token")] string? shareToken,
        ITopicAccessService access, IGraphTopicRepository topics, IHttpClientFactory clients,
        IConfiguration configuration, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        Guid? token = null;
        if (shareToken is not null)
        {
            if (!Guid.TryParse(shareToken, out var value) || value == Guid.Empty) return Results.BadRequest();
            token = value;
        }
        var permission = await access.CheckAsync(topicId, context.User, TopicAccessOperation.Read, token, ct);
        if (permission == TopicAccessResult.NotFound) return Results.NotFound();
        if (permission != TopicAccessResult.Allowed) return Results.Forbid();
        if (request.Messages is not { Length: > 0 and <= 20 } ||
            request.Messages.Any(m => m is null || m.Role is not ("user" or "assistant") ||
                string.IsNullOrWhiteSpace(m.Content) || m.Content.Length > 4000) ||
            request.Messages[^1].Role != "user")
            return Results.BadRequest();
        var topic = await topics.FindTopicAsync(topicId, ct);
        if (topic is null) return Results.NotFound();

        var messages = new List<TopicChatMessage>
        {
            new("system", $"Ты учебный помощник. Отвечай на вопросы ученика на русском языке, ясно и по существу. Текущая тема: {topic.Title}. Описание темы: {topic.Description ?? "нет"}.")
        };
        messages.AddRange(request.Messages);
        var endpoint = configuration["Ollama:Url"] ?? "http://127.0.0.1:11434";
        var model = configuration["Ollama:Model"] ?? "qwen2.5:1.5b";
        try
        {
            using var response = await clients.CreateClient("Ollama").PostAsJsonAsync(
                $"{endpoint.TrimEnd('/')}/api/chat", new { model, messages, stream = false }, ct);
            if (!response.IsSuccessStatusCode) return Results.Problem(statusCode: 503, title: "Учебный помощник недоступен.");
            var answer = await response.Content.ReadFromJsonAsync<OllamaResponse>(cancellationToken: ct);
            if (string.IsNullOrWhiteSpace(answer?.Message?.Content)) return Results.Problem(statusCode: 503, title: "Не удалось получить ответ.");
            return Results.Ok(new TopicChatResponse(answer.Message.Content));
        }
        catch (HttpRequestException) { return Results.Problem(statusCode: 503, title: "Учебный помощник недоступен."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem(statusCode: 504, title: "Превышено время ожидания ответа."); }
    }
}
