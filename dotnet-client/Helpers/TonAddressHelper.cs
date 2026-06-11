using TonSdk.Core;

namespace DotnetTonClient.Helpers;

/// <summary>
/// Вспомогательный класс для парсинга TON адресов из разных форматов.
/// </summary>
public static class TonAddressHelper
{
    /// <summary>
    /// Парсит TON адрес из формата friendly (base64) или raw (workchain:hash).
    /// Использует встроенный конструктор TonSdk.Core.Address.
    /// </summary>
    public static Address ParseAddress(string input)
    {
        if (string.IsNullOrEmpty(input))
            throw new System.ArgumentNullException(nameof(input));

        return new Address(input);
    }
}
