using System.Text;
using TonSdk.Core;
using TonSdk.Core.Boc;
using TonSdk.Core.Crypto;
using TonSdk.Connect;
using DotnetTonClient.Helpers;

namespace DotnetTonClient.Services;

/// <summary>
/// Сервис для операций с кошельком включая подписание и отправку сообщений.
/// </summary>
public class WalletService
{
    private readonly HttpClient _httpClient;
    private readonly string _tonCenterBaseUrl;
    private readonly string? _apiKey;
    private readonly TonClient _tonClient;

    public WalletService(string? apiKey = null, string? baseUrl = null)
    {
        _httpClient = new HttpClient();
        _apiKey = apiKey ?? Environment.GetEnvironmentVariable("TONCENTER_API_KEY");
        _tonCenterBaseUrl = baseUrl ?? Environment.GetEnvironmentVariable("TONCENTER_BASE") ?? "https://testnet.toncenter.com";

        // Инициализируем TonClient
        _tonClient = new TonClient(new TonClientOptions
        {
            Endpoint = $"{_tonCenterBaseUrl}/api/v2",
            AccessToken = _apiKey
        });
    }

    /// <summary>
    /// Создает пару ключей из мнемонической фразы.
    /// </summary>
    public static KeyPair CreateKeyPairFromMnemonic(string[] mnemonicWords, string? salt = null)
    {
        var saltValue = salt ?? "";
        var rounds = 100;
        var keyLength = 32;

        var seed = Utils.GenerateSeed(mnemonicWords, saltValue, rounds, keyLength);
        return Utils.GenerateKeyPair(seed);
    }

    /// <summary>
    /// Создает пару ключей из raw seed (hex строка).
    /// </summary>
    public static KeyPair CreateKeyPairFromSeed(string seedHex)
    {
        var seedBytes = Utils.HexToBytes(seedHex);
        return Utils.GenerateKeyPair(seedBytes);
    }

    /// <summary>
    /// Генерирует новую случайную мнемоническую фразу.
    /// </summary>
    public static string[] GenerateMnemonic()
    {
        return Utils.GenerateWords();
    }

    /// <summary>
    /// Создает подписанное внешнее сообщение для отправки в контракт.
    /// </summary>
    public static string CreateSignedExternalMessage(
        byte[] privateKey,
        string contractAddress,
        Cell bodyCell,
        ulong valueNano = 100000000) // 0.1 TON по умолчанию
    {
        var contractAddr = TonAddressHelper.ParseAddress(contractAddress);

        // Создаем внешнее сообщение
        var extMsgBuilder = new CellBuilder();

        // CommonMsgInfo для внешнего inbound сообщения
        // src: addr_none (2 бита: 00)
        extMsgBuilder.StoreUInt(0, 2);
        // dst: Address
        extMsgBuilder.StoreAddress(contractAddr);
        // import_fee: Coins
        extMsgBuilder.StoreCoins(Coins.FromNano((long)valueNano, 9));
        // state_init: отсутствует
        extMsgBuilder.StoreBit(false);
        // Тело сообщения
        extMsgBuilder.StoreRef(bodyCell);

        var extMsgCell = extMsgBuilder.Build();

        // Подписываем сообщение
        var signature = KeyPair.Sign(extMsgCell, privateKey);

        // Создаем итоговую ячейку с подписью
        // В TON external_in: подпись идет перед сообщением
        var finalBuilder = new CellBuilder();
        finalBuilder.StoreBytes(signature);
        finalBuilder.StoreRef(extMsgCell);

        var finalCell = finalBuilder.Build();

        // Сериализуем в BOC с параметрами для external messages
        // TonSdk.Core использует кастомный формат, пробуем конвертировать в стандартный
        var bocBytes = finalCell.Serialize(true, true).ToBytes(false);

        // Стандартный BOC должен начинаться с B5EE9C72
        // TonSdk.Core использует AD77394E
        // Пробуем отправить как есть - возможно TonCenter поддерживает этот формат
        var bocBase64 = Convert.ToBase64String(bocBytes);

        // Отладочный вывод
        Console.WriteLine($"[CreateSignedExternalMessage] BOC length: {bocBytes.Length}");
        Console.WriteLine($"[CreateSignedExternalMessage] BOC prefix (hex): {Convert.ToHexString(bocBytes.Take(4).ToArray())}");
        Console.WriteLine($"[CreateSignedExternalMessage] Expected standard prefix: B5EE9C72");

        return bocBase64;
    }

    /// <summary>
    /// Отправляет подписанный BOC в блокчейн через TonCenter.
    /// </summary>
    public async Task<SendBocResult> SendBocAsync(string bocBase64)
    {
        if (string.IsNullOrEmpty(_apiKey))
        {
            return new SendBocResult { Success = false, Error = "TONCENTER_API_KEY не установлен" };
        }

        try
        {
            // Используем TonClient для отправки
            var result = await _tonClient.SendBocAsync(bocBase64);

            return new SendBocResult
            {
                Success = !string.IsNullOrEmpty(result),
                ResultHash = result
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SendBocAsync] Error: {ex.Message}");
            return new SendBocResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Получает информацию об аккаунте из TonCenter.
    /// </summary>
    public async Task<AccountInfo?> GetAccountAsync(string address)
    {
        if (string.IsNullOrEmpty(_apiKey))
            return null;

        try
        {
            var url = $"{_tonCenterBaseUrl.TrimEnd('/')}/api/v2/getAccount";
            var queryParams = new Dictionary<string, string>
            {
                ["api_key"] = _apiKey,
                ["address"] = address
            };

            var fullUrl = url + "?" + string.Join("&", queryParams.Select(kvp => $"{kvp.Key}={Uri.EscapeDataString(kvp.Value)}"));

            var response = await _httpClient.GetAsync(fullUrl);
            var responseBody = await response.Content.ReadAsStringAsync();

            var jsonDoc = System.Text.Json.JsonDocument.Parse(responseBody);

            if (jsonDoc.RootElement.TryGetProperty("ok", out var okProp) && okProp.GetBoolean())
            {
                if (jsonDoc.RootElement.TryGetProperty("result", out var resultProp))
                {
                    return new AccountInfo
                    {
                        Balance = resultProp.TryGetProperty("balance", out var balProp) ? balProp.ToString() : "0",
                        State = resultProp.TryGetProperty("state", out var stateProp) ?
                            (stateProp.TryGetProperty("code", out var codeProp) ? codeProp.ToString() : "active") : "unknown",
                        LastTxId = resultProp.TryGetProperty("last_transaction_id", out var txProp) &&
                                   txProp.TryGetProperty("hash", out var hashProp) ? hashProp.ToString() : null
                    };
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Ожидает подтверждения транзакции путем опроса.
    /// </summary>
    public async Task<bool> WaitForTransactionAsync(
        string address,
        string? lastTxId,
        int timeoutSeconds = 30,
        int pollIntervalMs = 1000)
    {
        var startTime = DateTime.UtcNow;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);

        while (DateTime.UtcNow - startTime < timeout)
        {
            var account = await GetAccountAsync(address);
            if (account != null && account.LastTxId != null && account.LastTxId != lastTxId)
            {
                return true;
            }

            await Task.Delay(pollIntervalMs);
        }

        return false;
    }
}

// Вспомогательные типы

/// <summary>
/// Результат отправки BOC в блокчейн.
/// </summary>
public class SendBocResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? ResultHash { get; set; }
}

/// <summary>
/// Информация об аккаунте из TonCenter.
/// </summary>
public class AccountInfo
{
    public string Balance { get; set; } = "0";
    public string State { get; set; } = "unknown";
    public string? LastTxId { get; set; }
}
