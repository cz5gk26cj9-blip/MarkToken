using Microsoft.AspNetCore.Mvc;
using DotnetTonClient.Helpers;
using DotnetTonClient.Services;
using System.ComponentModel.DataAnnotations;

namespace DotnetTonClient.Controllers;

/// <summary>
/// API контроллер для создания и отправки запросов на покупку токенов.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class PurchaseController : ControllerBase
{
    private readonly WalletService _walletService;
    private readonly CallbackPoller _callbackPoller;
    private static readonly Dictionary<string, PendingPurchaseInfo> _pendingPurchases = new();
    private static ulong _nextQueryId = 1;

    public PurchaseController(WalletService walletService, CallbackPoller callbackPoller)
    {
        _walletService = walletService;
        _callbackPoller = callbackPoller;

        // Подписываемся на события колбеков
        _callbackPoller.CallbackDetected += OnCallbackDetected;
    }

    /// <summary>
    /// Создает запрос на покупку без отправки в блокчейн.
    /// </summary>
    /// <param name="request">Параметры покупки</param>
    /// <returns>Ответ с созданным сообщением</returns>
    [HttpPost("create")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreatePurchase([FromBody] PurchaseRequest request)
    {
        if (request == null)
            return BadRequest(new { error = "Некорректный запрос" });

        try
        {
            var queryId = _nextQueryId++;

            var parameters = new PurchaseParams
            {
                QueryId = queryId,
                Amount = request.Amount,
                Destination = request.Destination,
                Response = request.Response,
                Referrer = request.Referrer,
                ForwardTon = request.ForwardTon,
                ForwardPayload = request.ForwardPayload ?? Array.Empty<byte>()
            };

            // Строим тело сообщения
            var bodyCell = BocBuilder.BuildPurchaseBody(parameters);
            var bocBase64 = BocBuilder.SerializeToBase64(bodyCell);

            // Сохраняем информацию о покупке
            var purchaseId = Guid.NewGuid().ToString();
            _pendingPurchases[purchaseId] = new PendingPurchaseInfo
            {
                PurchaseId = purchaseId,
                QueryId = queryId,
                Request = request,
                CreatedAt = DateTime.UtcNow,
                Status = "created"
            };

            // Регистрируем для отслеживания колбеков
            _callbackPoller.RegisterPurchase(purchaseId, queryId, request.Response);

            return Ok(new PurchaseResponse
            {
                Success = true,
                PurchaseId = purchaseId,
                QueryId = queryId,
                MessageBody = bocBase64
            });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Создает и отправляет запрос на покупку в блокчейн.
    /// </summary>
    /// <param name="request">Параметры покупки</param>
    /// <returns>Ответ с хешем транзакции</returns>
    [HttpPost("send")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SendPurchase([FromBody] PurchaseRequest request)
    {
        if (request == null)
            return BadRequest(new { error = "Некорректный запрос" });

        var seed = Environment.GetEnvironmentVariable("WALLET_SEED");
        if (string.IsNullOrEmpty(seed))
            return StatusCode(500, new { error = "WALLET_SEED не установлен" });

        var contractAddress = Environment.GetEnvironmentVariable("CONTRACT_ADDRESS");
        if (string.IsNullOrEmpty(contractAddress))
            return StatusCode(500, new { error = "CONTRACT_ADDRESS не установлен" });

        try
        {
            var queryId = _nextQueryId++;

            var parameters = new PurchaseParams
            {
                QueryId = queryId,
                Amount = request.Amount,
                Destination = request.Destination,
                Response = request.Response,
                Referrer = request.Referrer,
                ForwardTon = request.ForwardTon,
                ForwardPayload = request.ForwardPayload ?? Array.Empty<byte>()
            };

            // Строим тело сообщения
            var bodyCell = BocBuilder.BuildPurchaseBody(parameters);

            // Создаем пару ключей из мнемонической фразы
            var mnemonicWords = seed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var keyPair = WalletService.CreateKeyPairFromMnemonic(mnemonicWords);

            // Создаем подписанное сообщение
            Console.WriteLine($"[SendPurchase] Creating signed message...");
            var signedBoc = WalletService.CreateSignedExternalMessage(
                keyPair.PrivateKey,
                contractAddress,
                bodyCell,
                request.ValueTon > 0 ? request.ValueTon : 100000000 // по умолчанию 0.1 TON
            );

            // Отправляем в блокчейн
            var result = await _walletService.SendBocAsync(signedBoc);

            if (!result.Success)
            {
                return StatusCode(500, new { error = result.Error });
            }

            // Сохраняем информацию о покупке
            var purchaseId = Guid.NewGuid().ToString();
            _pendingPurchases[purchaseId] = new PendingPurchaseInfo
            {
                PurchaseId = purchaseId,
                QueryId = queryId,
                Request = request,
                CreatedAt = DateTime.UtcNow,
                Status = "sent",
                TransactionHash = result.ResultHash
            };

            // Регистрируем для отслеживания колбеков
            _callbackPoller.RegisterPurchase(purchaseId, queryId, request.Response);

            return Ok(new PurchaseResponse
            {
                Success = true,
                PurchaseId = purchaseId,
                QueryId = queryId,
                TransactionHash = result.ResultHash
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Получает статус покупки по её идентификатору.
    /// </summary>
    /// <param name="purchaseId">Идентификатор покупки</param>
    /// <returns>Информация о статусе покупки</returns>
    [HttpGet("status/{purchaseId}")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetPurchaseStatus(string purchaseId)
    {
        if (!_pendingPurchases.TryGetValue(purchaseId, out var info))
        {
            return NotFound(new { error = "Покупка не найдена" });
        }

        return Ok(new
        {
            purchaseId = info.PurchaseId,
            queryId = info.QueryId,
            status = info.Status,
            createdAt = info.CreatedAt,
            transactionHash = info.TransactionHash,
            callbackReceived = info.CallbackReceivedAt != null,
            callbackReceivedAt = info.CallbackReceivedAt,
            actualAmount = info.ActualAmount
        });
    }

    /// <summary>
    /// Возвращает список всех ожидающих покупок.
    /// </summary>
    /// <returns>Список ожидающих покупок</returns>
    [HttpGet("pending")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult ListPendingPurchases()
    {
        return Ok(new
        {
            pending = _pendingPurchases.Values
                .Where(p => p.Status != "completed" && p.Status != "failed")
                .Select(p => new
                {
                    purchaseId = p.PurchaseId,
                    queryId = p.QueryId,
                    status = p.Status,
                    createdAt = p.CreatedAt
                })
                .ToList()
        });
    }

    // Обработчик события колбека
    private void OnCallbackDetected(object? sender, CallbackDetectedEventArgs e)
    {
        // Ищем покупку по queryId
        var purchase = _pendingPurchases.Values.FirstOrDefault(p => p.QueryId == e.QueryId);
        if (purchase != null)
        {
            purchase.Status = e.IsSuccess ? "completed" : "failed";
            purchase.CallbackReceivedAt = DateTime.UtcNow;
            purchase.ActualAmount = e.Amount;
            Console.WriteLine($"Покупка {purchase.PurchaseId} получила колбек: {purchase.Status}");
        }
    }
}

// Типы для запросов и ответов

/// <summary>
/// Запрос на покупку токенов.
/// </summary>
public class PurchaseRequest
{
    /// <summary>
    /// Количество токенов для покупки (в минимальных единицах).
    /// </summary>
    [Required]
    public ulong Amount { get; set; }

    /// <summary>
    /// Адрес получателя токенов.
    /// </summary>
    [Required]
    public string Destination { get; set; } = string.Empty;

    /// <summary>
    /// Адрес для получения колбека о статусе транзакции.
    /// </summary>
    [Required]
    public string Response { get; set; } = string.Empty;

    /// <summary>
    /// Адрес реферера для получения комиссии (опционально).
    /// </summary>
    public string? Referrer { get; set; }

    /// <summary>
    /// Количество TON для форварда вместе с токенами (в nanoTON).
    /// По умолчанию: 10000000 (0.01 TON).
    /// </summary>
    public ulong ForwardTon { get; set; } = 10000000;

    /// <summary>
    /// Количество TON для прикрепления к сообщению (в nanoTON).
    /// По умолчанию: 100000000 (0.1 TON).
    /// </summary>
    public ulong ValueTon { get; set; } = 100000000;

    /// <summary>
    /// Дополнительные данные для форварда (опционально).
    /// </summary>
    public byte[]? ForwardPayload { get; set; }
}

/// <summary>
/// Ответ на запрос создания/отправки покупки.
/// </summary>
public class PurchaseResponse
{
    /// <summary>
    /// Успешность операции.
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// Уникальный идентификатор покупки.
    /// </summary>
    public string? PurchaseId { get; set; }

    /// <summary>
    /// Идентификатор запроса для отслеживания.
    /// </summary>
    public ulong QueryId { get; set; }

    /// <summary>
    /// Хеш транзакции в блокчейне (только для send).
    /// </summary>
    public string? TransactionHash { get; set; }

    /// <summary>
    /// Сериализованное тело сообщения в base64 (только для create).
    /// </summary>
    public string? MessageBody { get; set; }
}

/// <summary>
/// Информация о ожидающей покупке.
/// </summary>
public class PendingPurchaseInfo
{
    /// <summary>
    /// Уникальный идентификатор покупки.
    /// </summary>
    public string PurchaseId { get; set; } = string.Empty;

    /// <summary>
    /// Идентификатор запроса.
    /// </summary>
    public ulong QueryId { get; set; }

    /// <summary>
    /// Исходный запрос покупки.
    /// </summary>
    public PurchaseRequest? Request { get; set; }

    /// <summary>
    /// Время создания покупки.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Текущий статус: created, sent, completed, failed.
    /// </summary>
    public string Status { get; set; } = "pending";

    /// <summary>
    /// Хеш транзакции (после отправки).
    /// </summary>
    public string? TransactionHash { get; set; }

    /// <summary>
    /// Время получения колбека.
    /// </summary>
    public DateTime? CallbackReceivedAt { get; set; }

    /// <summary>
    /// Фактическое количество токенов (из колбека).
    /// </summary>
    public string? ActualAmount { get; set; }
}
