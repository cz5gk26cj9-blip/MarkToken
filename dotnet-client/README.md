# .NET клиент для mark-token

REST API сервис для работы с контрактом mark-token в сети TON. Позволяет создавать запросы на покупку токенов и отслеживать колбеки.

## Требования

- .NET 8 SDK
- TonCenter API ключ для testnet

## Установка

```bash
cd /Users/m.fomenko/Documents/TON/dotnet-client
dotnet restore
```

## Конфигурация

1. Получите API ключ на https://testnet.toncenter.com

2. Создайте файл `.env`:
```bash
cp .env.example .env
```

3. Отредактируйте `.env`:
```env
TONCENTER_API_KEY=ваш_ключ
TONCENTER_BASE=https://testnet.toncenter.com
CONTRACT_ADDRESS=адрес_вашего_контракта
WALLET_SEED=ваши_24_слова
```

## Запуск

```bash
dotnet run
```

Сервис запустится на `http://localhost:5000`.

## API эндпоинты

### POST /api/purchase/create
Создает запрос на покупку без отправки в блокчейн.

```json
{
  "amount": 1000,
  "destination": "EQ...",
  "response": "EQ...",
  "referrer": "EQ...",
  "forwardTon": 10000000,
  "valueTon": 100000000
}
```

### POST /api/purchase/send
Создает и отправляет запрос на покупку в блокчейн.

### GET /api/purchase/status/{purchaseId}
Получает статус покупки.

### GET /api/purchase/pending
Список ожидающих покупок.
