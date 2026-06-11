using Microsoft.Extensions.Hosting;
using System.Text.Json;
using DotnetTonClient.Helpers;

namespace DotnetTonClient.Services;

/// <summary>
/// Фоновый сервис для опроса TonCenter и обработки сообщений колбека.
/// </summary>
public class CallbackPoller : BackgroundService
{
    private readonly HttpClient _http = new();
    private readonly HashSet<string> _seenTransactions = new();
    private readonly Dictionary<string, PendingPurchase> _pendingPurchases = new();

    // Событие при обнаружении колбека
    public event EventHandler<CallbackDetectedEventArgs>? CallbackDetected;

    public CallbackPoller()
    {
        var apiKey = Environment.GetEnvironmentVariable("TONCENTER_API_KEY");
        var baseUrl = Environment.GetEnvironmentVariable("TONCENTER_BASE") ?? "https://testnet.toncenter.com";

        if (!string.IsNullOrEmpty(apiKey))
        {
            _http.BaseAddress = new Uri(baseUrl);
        }
    }

    /// <summary>
    /// Регистрирует покупку для отслеживания колбека.
    /// </summary>
    public void RegisterPurchase(string purchaseId, ulong queryId, string responseAddress)
    {
        _pendingPurchases[queryId.ToString()] = new PendingPurchase
        {
            PurchaseId = purchaseId,
            QueryId = queryId,
            ResponseAddress = responseAddress,
            RegisteredAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Получает ожидающую покупку по query ID.
    /// </summary>
    public PendingPurchase? GetPendingPurchase(ulong queryId)
    {
        return _pendingPurchases.TryGetValue(queryId.ToString(), out var purchase) ? purchase : null;
    }

    /// <summary>
    /// Удаляет ожидающую покупку из отслеживания.
    /// </summary>
    public void RemovePendingPurchase(ulong queryId)
    {
        _pendingPurchases.Remove(queryId.ToString());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var apiKey = Environment.GetEnvironmentVariable("TONCENTER_API_KEY");
        var contract = Environment.GetEnvironmentVariable("CONTRACT_ADDRESS");

        if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(contract))
        {
            Console.Error.WriteLine("CallbackPoller: Не установлен TONCENTER_API_KEY или CONTRACT_ADDRESS");
            return;
        }

        Console.WriteLine($"CallbackPoller: Начинаем мониторинг контракта {contract}");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PollTransactionsAsync(contract, apiKey, stoppingToken);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"CallbackPoller: Ошибка опроса: {ex.Message}");
            }

            await Task.Delay(3000, stoppingToken);
        }
    }

    private async Task PollTransactionsAsync(string contractAddress, string apiKey, CancellationToken ct)
    {
        var url = $"/api/v2/getTransactions?address={Uri.EscapeDataString(contractAddress)}&limit=50&api_key={apiKey}";
        var resp = await _http.GetAsync(url, ct);

        if (!resp.IsSuccessStatusCode)
            return;

        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        if (!doc.RootElement.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array)
            return;

        foreach (var tx in result.EnumerateArray())
        {
            string? txId = null;
            if (tx.TryGetProperty("transaction_id", out var txIdProp))
            {
                txId = txIdProp.GetString();
            }

            if (txId == null || _seenTransactions.Contains(txId))
                continue;

            _seenTransactions.Add(txId);

            // Проверяем исходящие сообщения на наличие колбеков
            if (tx.TryGetProperty("out_msgs", out var outMsgs) && outMsgs.ValueKind == JsonValueKind.Array)
            {
                await ProcessOutMessagesAsync(outMsgs, txId, ct);
            }
        }

        // Очищаем старые транзакции (храняем последние 1000)
        if (_seenTransactions.Count > 1000)
        {
            var toRemove = _seenTransactions.Take(_seenTransactions.Count - 1000);
            foreach (var id in toRemove)
            {
                _seenTransactions.Remove(id);
            }
        }
    }

    private async Task ProcessOutMessagesAsync(JsonElement outMsgs, string txId, CancellationToken ct)
    {
        foreach (var outMsg in outMsgs.EnumerateArray())
        {
            // Пытаемся получить тело сообщения
            string? bodyB64 = null;

            // Проверяем разные пути где может быть тело
            if (outMsg.TryGetProperty("msg_data", out var msgData) && msgData.ValueKind == JsonValueKind.Object)
            {
                bodyB64 = msgData.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
            }
            else if (outMsg.TryGetProperty("body", out var bodyEl2))
            {
                bodyB64 = bodyEl2.GetString();
            }

            if (string.IsNullOrEmpty(bodyB64))
                continue;

            try
            {
                var bytes = Convert.FromBase64String(bodyB64);
                var callbackInfo = BocBuilder.ParseCallback(bytes);

                if (callbackInfo != null)
                {
                    await HandleCallbackAsync(callbackInfo, txId, outMsg, ct);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"CallbackPoller: Не удалось распарсить колбек: {ex.Message}");
            }
        }
    }

    private async Task HandleCallbackAsync(CallbackInfo callback, string txId, JsonElement outMsg, CancellationToken ct)
    {
        Console.WriteLine($"CallbackPoller: Обнаружен колбек tx={txId} opcode=0x{callback.Opcode:X8} success={callback.IsSuccess} amount={callback.Amount}");

        // Ищем ожидающую покупку
        var pending = GetPendingPurchase(callback.QueryId);
        if (pending != null)
        {
            // Обновляем статус покупки
            pending.Status = callback.IsSuccess ? "completed" : "failed";
            pending.CompletedAt = DateTime.UtcNow;
            pending.ActualAmount = callback.Amount;

            Console.WriteLine($"CallbackPoller: Покупка {pending.PurchaseId} {pending.Status} (queryId={callback.QueryId})");

            // Вызываем событие
            CallbackDetected?.Invoke(this, new CallbackDetectedEventArgs
            {
                PurchaseId = pending.PurchaseId,
                QueryId = callback.QueryId,
                IsSuccess = callback.IsSuccess,
                Amount = callback.Amount,
                TransactionId = txId
            });

            // Удаляем из ожидающих после успешного колбека
            if (callback.IsSuccess)
            {
                RemovePendingPurchase(callback.QueryId);
            }
        }
        else
        {
            // Колбек для неизвестной покупки
            Console.WriteLine($"CallbackPoller: Неизвестный колбек для queryId={callback.QueryId}");

            CallbackDetected?.Invoke(this, new CallbackDetectedEventArgs
            {
                QueryId = callback.QueryId,
                IsSuccess = callback.IsSuccess,
                Amount = callback.Amount,
                TransactionId = txId
            });
        }
    }
}

// Вспомогательные типы

/// <summary>
/// Информация о ожидающей покупке.
/// </summary>
public class PendingPurchase
{
    public string PurchaseId { get; set; } = string.Empty;
    public ulong QueryId { get; set; }
    public string ResponseAddress { get; set; } = string.Empty;
    public DateTime RegisteredAt { get; set; }
    public string Status { get; set; } = "pending";
    public DateTime? CompletedAt { get; set; }
    public string? ActualAmount { get; set; }
}

/// <summary>
/// Аргументы события для обнаружения колбека.
/// </summary>
public class CallbackDetectedEventArgs : EventArgs
{
    public string? PurchaseId { get; set; }
    public ulong QueryId { get; set; }
    public bool IsSuccess { get; set; }
    public string Amount { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
}
