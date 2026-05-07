using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace DealSniper.Web.Services
{
    public class TelegramService
    {
        private readonly HttpClient _httpClient;
        private readonly string _botToken;
        private readonly string _chatId;
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public TelegramService(HttpClient httpClient, IConfiguration configuration)
        {
            _httpClient = httpClient;

            var telegramSection = configuration.GetSection("Telegram");
            _botToken = telegramSection["BotToken"] ?? string.Empty;
            _chatId = telegramSection["ChatId"] ?? string.Empty;

        }

        public string? ConfiguredChatId => string.IsNullOrWhiteSpace(_chatId) ? null : _chatId;

        public Task SendAlertAsync(string message, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_botToken) || string.IsNullOrWhiteSpace(_chatId))
            {
                return Task.CompletedTask;
            }

            return SendMessageAsync(_chatId, message, cancellationToken);
        }

        public async Task SendMessageAsync(string chatId, string message, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_botToken))
            {
                return;
            }

            var url = $"https://api.telegram.org/bot{_botToken}/sendMessage";
            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["chat_id"] = chatId,
                ["text"] = message
            });

            var response = await _httpClient.PostAsync(url, content, cancellationToken);
            response.EnsureSuccessStatusCode();
        }

        public async Task<IReadOnlyList<TelegramUpdate>> GetUpdatesAsync(long offset, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_botToken))
            {
                return Array.Empty<TelegramUpdate>();
            }

            var url = $"https://api.telegram.org/bot{_botToken}/getUpdates?offset={offset}&timeout=30";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var payload = JsonSerializer.Deserialize<TelegramGetUpdatesResponse>(responseBody, JsonOptions);

            if (payload is null || !payload.Ok || payload.Result is null)
            {
                return Array.Empty<TelegramUpdate>();
            }

            return payload.Result;
        }

        public sealed class TelegramUpdate
        {
            [JsonPropertyName("update_id")]
            public long UpdateId { get; set; }

            [JsonPropertyName("message")]
            public TelegramMessage? Message { get; set; }
        }

        public sealed class TelegramMessage
        {
            [JsonPropertyName("message_id")]
            public long MessageId { get; set; }

            [JsonPropertyName("chat")]
            public TelegramChat? Chat { get; set; }

            [JsonPropertyName("text")]
            public string? Text { get; set; }
        }

        public sealed class TelegramChat
        {
            [JsonPropertyName("id")]
            public long Id { get; set; }
        }

        private sealed class TelegramGetUpdatesResponse
        {
            [JsonPropertyName("ok")]
            public bool Ok { get; set; }

            [JsonPropertyName("result")]
            public List<TelegramUpdate> Result { get; set; } = new();
        }
    }
}
