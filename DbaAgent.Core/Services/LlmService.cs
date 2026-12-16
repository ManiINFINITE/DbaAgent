using System.ClientModel;
using System.Diagnostics;
using DbaAgent.Core.Models;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel.Primitives;

namespace DbaAgent.Core.Services;

public sealed class LlmService : ILlmService
{
    private const int RateLimitStatusCode = 429;
    private const int BaseRetryDelaySeconds = 1;
    private const int BaseRateLimitDelaySeconds = 15;
    private const int MaxRateLimitDelaySeconds = 60;
    private const int NetworkTimeoutSeconds = 45;
    private const int ServiceUnavailableStatusCode = 503;

    readonly private ChatClient _chatClient;
    readonly private LlmConfig _config;
    readonly private LlmCallLogger _logger;

    public LlmService(LlmConfig config, LlmCallLogger logger)
    {
        _config = config;
        _logger = logger;

        var clientOptions = new OpenAIClientOptions
        {
            Endpoint = new Uri(config.BaseUrl),
            NetworkTimeout = TimeSpan.FromSeconds(NetworkTimeoutSeconds),
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0)
        };

        var client = new OpenAIClient(new ApiKeyCredential(config.ApiKey), clientOptions);
        _chatClient = client.GetChatClient(config.ModelName);
    }

    public async Task<string> GenerateAsync(string stageName, string systemPrompt, string userPrompt)
    {
        var attempts = _config.MaxAttempts;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var stopwatch = Stopwatch.StartNew();

            try
            {
                var options = new ChatCompletionOptions
                {
                    Temperature = _config.Temperature
                };

                var messages = new ChatMessage[]
                {
                    new SystemChatMessage(systemPrompt),
                    new UserChatMessage(userPrompt)
                };

                var completion = await _chatClient.CompleteChatAsync(messages, options);
                stopwatch.Stop();

                var rawText = completion.Value.Content.FirstOrDefault()?.Text;

                if (string.IsNullOrWhiteSpace(rawText))
                {
                    throw new InvalidOperationException($"Model '{_config.ModelName}' returned an empty response.");
                }

                var responseText = TextSanitizer.StripThinkingBlocks(rawText);

                await _logger.LogAsync(new LlmCallLog(
                    Timestamp: DateTime.UtcNow,
                    Stage: stageName,
                    Attempt: attempt,
                    SystemPrompt: systemPrompt,
                    UserPrompt: userPrompt,
                    Response: responseText,
                    DurationMs: stopwatch.ElapsedMilliseconds,
                    Success: true,
                    ErrorMessage: null
                ));

                return responseText;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                await _logger.LogAsync(new LlmCallLog(
                    Timestamp: DateTime.UtcNow,
                    Stage: stageName,
                    Attempt: attempt,
                    SystemPrompt: systemPrompt,
                    UserPrompt: userPrompt,
                    Response: string.Empty,
                    DurationMs: stopwatch.ElapsedMilliseconds,
                    Success: false,
                    ErrorMessage: ex.Message
                ));

                if (attempt == attempts)
                {
                    throw new InvalidOperationException(
                        $"LLM call failed at stage '{stageName}' after {attempts} attempts. Error: {ex.Message}",
                        ex);
                }

                await Task.Delay(GetRetryDelay(ex, attempt));
            }
        }

        throw new InvalidOperationException($"Exhausted retry attempts for stage '{stageName}'.");
    }

    private static TimeSpan GetRetryDelay(Exception ex, int attempt)
    {
        if (ex is not ClientResultException { Status: RateLimitStatusCode } clientEx)
        {
            return TimeSpan.FromSeconds(5 * attempt);
        }

        var rawResponse = clientEx.GetRawResponse();

        if (rawResponse is not null &&
            rawResponse.Headers.TryGetValue("Retry-After", out var retryAfter) &&
            int.TryParse(retryAfter, out var retryAfterSeconds) &&
            retryAfterSeconds > 0)
        {
            return TimeSpan.FromSeconds(Math.Min(retryAfterSeconds, MaxRateLimitDelaySeconds));
        }

        var backoffSeconds = Math.Min(BaseRateLimitDelaySeconds * attempt, MaxRateLimitDelaySeconds);
        return TimeSpan.FromSeconds(backoffSeconds);
    }
}