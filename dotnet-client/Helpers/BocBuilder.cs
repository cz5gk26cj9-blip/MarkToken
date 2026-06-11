using TonSdk.Core;
using TonSdk.Core.Boc;

namespace DotnetTonClient.Helpers;

public static class BocBuilder
{
    // Опкоды из контракта
    public const uint OP_PURCHASE_WITH_FEES = 0x851a3c7d;
    public const uint OP_INTERNAL_TRANSFER = 0x178d4519;
    public const uint OP_CALLBACK_FAIL = 0xCA11BACE;
    public const uint OP_CALLBACK_SUCCESS = 0xCA11BAC0;

    /// <summary>
    /// Строит тело сообщения для операции OP_PURCHASE_WITH_FEES.
    /// Формат соответствует ожидаемой структуре контракта.
    /// </summary>
    public static Cell BuildPurchaseBody(PurchaseParams parameters)
    {
        var builder = new CellBuilder();

        // Записываем опкод (32 бита)
        builder.StoreUInt(OP_PURCHASE_WITH_FEES, 32);

        // Записываем queryId (64 бита)
        builder.StoreUInt(parameters.QueryId, 64);

        // Записываем amount (coins - переменная длина, big-endian)
        // Coins.FromNano принимает long, не ulong
        var amountCoins = Coins.FromNano((long)parameters.Amount, 9);
        builder.StoreCoins(amountCoins);

        // Записываем адрес назначения
        var destAddress = TonAddressHelper.ParseAddress(parameters.Destination);
        builder.StoreAddress(destAddress);

        // Записываем адрес для ответа (callback)
        var responseAddress = TonAddressHelper.ParseAddress(parameters.Response);
        builder.StoreAddress(responseAddress);

        // Записываем адрес реферера
        if (!string.IsNullOrEmpty(parameters.Referrer))
        {
            var referrerAddress = TonAddressHelper.ParseAddress(parameters.Referrer);
            builder.StoreAddress(referrerAddress);
        }
        else
        {
            builder.StoreAddress(null!);
        }

        // Записываем количество TON для форварда
        var forwardTonCoins = Coins.FromNano((long)parameters.ForwardTon, 9);
        builder.StoreCoins(forwardTonCoins);

        // Записываем опциональный forwardPayload
        if (parameters.ForwardPayload != null && parameters.ForwardPayload.Length > 0)
        {
            var payloadBuilder = new CellBuilder();
            payloadBuilder.StoreBytes(parameters.ForwardPayload);
            var payloadCell = payloadBuilder.Build();
            builder.StoreRef(payloadCell);
        }
        else
        {
            builder.StoreOptRef(null);
        }

        return builder.Build();
    }

    /// <summary>
    /// Парсит сообщение колбека из тела транзакции.
    /// </summary>
    public static CallbackInfo? ParseCallback(byte[] messageBody)
    {
        if (messageBody.Length < 12) return null;

        var bits = new BitsBuilder();
        bits.StoreBytes(messageBody);
        var bitsResult = bits.Build();
        var slice = bitsResult.Parse();

        // Читаем опкод (32 бита)
        var opcodeBigInt = slice.ReadUInt(32);
        if (opcodeBigInt == null) return null;

        var opcode = (uint)opcodeBigInt;

        // Проверяем, что это колбек
        if (opcode != OP_CALLBACK_SUCCESS && opcode != OP_CALLBACK_FAIL)
            return null;

        var info = new CallbackInfo
        {
            Opcode = opcode,
            IsSuccess = opcode == OP_CALLBACK_SUCCESS
        };

        // Читаем queryId (64 бита)
        var queryIdBigInt = slice.ReadUInt(64);
        info.QueryId = queryIdBigInt != null ? (ulong)queryIdBigInt : 0;

        // Читаем статус (8 бит)
        var statusBigInt = slice.ReadUInt(8);
        info.Status = statusBigInt != null ? (int)statusBigInt : 0;

        // Читаем сумму jetton (coins)
        var amountCoins = slice.ReadCoins(9);
        info.Amount = amountCoins != null ? amountCoins.ToNano() ?? "0" : "0";

        return info;
    }

    /// <summary>
    /// Создает ячейку сообщения для внешнего сообщения.
    /// </summary>
    public static Cell CreateMessageCell(
        Address contractAddress,
        Cell bodyCell,
        ulong valueNano = 100000000)
    {
        var messageBuilder = new CellBuilder();

        // Структура CommonMsgInfo - IntMsgInfo
        messageBuilder.StoreBit(false); // ihr_skip
        messageBuilder.StoreBit(true);  // bounce
        messageBuilder.StoreBit(false); // bounced

        // Адрес источника (нет для external in)
        messageBuilder.StoreBit(false);
        messageBuilder.StoreAddress(null!);

        // Адрес назначения
        messageBuilder.StoreAddress(contractAddress);

        // Значение для прикрепления
        messageBuilder.StoreCoins(Coins.FromNano((long)valueNano, 9));

        // Нет fwd_fee
        messageBuilder.StoreBit(false);

        // Нет created_lt
        messageBuilder.StoreBit(false);

        // Нет state init
        messageBuilder.StoreBit(false);

        // Тело сообщения
        messageBuilder.StoreRef(bodyCell);

        return messageBuilder.Build();
    }

    /// <summary>
    /// Сериализует ячейку в формат base64 BOC.
    /// </summary>
    public static string SerializeToBase64(Cell cell)
    {
        var bocBytes = cell.Serialize(true, true).ToBytes(false);
        return Convert.ToBase64String(bocBytes);
    }
}

// Вспомогательные типы

/// <summary>
/// Параметры операции покупки.
/// </summary>
public class PurchaseParams
{
    public ulong QueryId { get; set; } = 0;
    public ulong Amount { get; set; }          // Количество jetton (в минимальных единицах)
    public required string Destination { get; set; }  // Адрес продавца
    public required string Response { get; set; }     // Адрес для колбека
    public string? Referrer { get; set; }      // Адрес реферера (опционально)
    public ulong ForwardTon { get; set; } = 10000000; // 0.01 TON по умолчанию (в nanoTON)
    public byte[] ForwardPayload { get; set; } = Array.Empty<byte>();
}

/// <summary>
/// Распарсенная информация колбека.
/// </summary>
public class CallbackInfo
{
    public uint Opcode { get; set; }
    public bool IsSuccess { get; set; }
    public ulong QueryId { get; set; }
    public int Status { get; set; }
    public string Amount { get; set; } = string.Empty; // NanoTON как строка
}
