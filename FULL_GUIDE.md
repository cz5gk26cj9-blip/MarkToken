# Полный гайд по настройке mark-token и .NET клиента

Этот гайд проведет вас через весь процесс настройки и запуска системы покупки токенов.

## Шаг 1: Получите testnet TON

```bash
cd /Users/m.fomenko/Documents/TON/mark-token

# Создайте кошелек для деплоя
acton wallet new --name deployer --local

# Получите testnet TON
acton wallet airdrop deployer
```

## Шаг 2: Разверните контракт в testnet

```bash
# Разверните контракт с начальным балансом 1,000,000 токенов
acton script scripts/deploy-with-balance.tolk --net testnet
```

После успешного деплоя вы увидите:
```
Контракт успешно развернут!
Адрес контракта: kQAosxBCyvXu5qLWYgIYZY22Gq_xf1LeeA2rTMkQ5oyXFaQt
Владелец: EQDNOeXXkIc4U2VUZnA3GR_tki_G4m_1V-8-YvdTSWvCYKB4
Начальный баланс: 1000000 токенов
```

**Скопируйте адрес контракта** - он понадобится для .NET клиента.

## Шаг 3: Получите мнемонику кошелька

```bash
# Экспортируйте мнемоническую фразу
acton wallet export deployer
```

Скопируйте 24 слова - это ваш `WALLET_SEED`.

## Шаг 4: Получите TonCenter API ключ

Зайдите на https://testnet.toncenter.com и получите API ключ.

## Шаг 5: Настройте .NET клиент

```bash
cd /Users/m.fomenko/Documents/TON/dotnet-client

# Создайте файл конфигурации
cp .env.example .env
```

Отредактируйте `.env`:
```env
TONCENTER_API_KEY=860a8eae5b1c4f0e8f103970fad0fa5b2fd4430c9333582b7738c7278a61faf8
TONCENTER_BASE=https://testnet.toncenter.com
CONTRACT_ADDRESS=kQAosxBCyvXu5qLWYgIYZY22Gq_xf1LeeA2rTMkQ5oyXFaQt
WALLET_SEED=word1 word2 word3 ... word24
```

## Шаг 6: Запустите .NET клиент

```bash
dotnet run
```

Сервис запустится на `http://localhost:5000` и начнет опрашивать транзакции.

## Шаг 7: Проверьте работу

Отправьте тестовый запрос:

```bash
curl -X POST http://localhost:5000/api/purchase/send \
  -H "Content-Type: application/json" \
  -d '{
    "amount": 100,
    "destination": "EQB3K89HJPYnmEY0UOFHy6D2JYhPEWvhK1jnMpOa3MDQK21g",
    "response": "EQB3K89HJPYnmEY0UOFHy6D2JYhPEWvhK1jnMpOa3MDQK21g",
    "referrer": "EQDNOeXXkIc4U2VUZnA3GR_tki_G4m_1V-8-YvdTSWvCYKB4",
    "forwardTon": 10000000,
    "valueTon": 100000000
  }'
```

Ответ:
```json
{
  "success": true,
  "purchaseId": "guid-здесь",
  "queryId": 1,
  "transactionHash": "хеш-транзакции"
}
```

## Как работает покупка

```
1. Покупатель отправляет запрос на .NET клиент
2. .NET клиент создает сообщение OP_PURCHASE_WITH_FEES
3. Подписывает сообщение приватным ключом
4. Отправляет в блокчейн через TonCenter
5. Контракт проверяет баланс и списывает токены
6. Отправляет Internal Transfer покупателю
7. Через несколько секунд CallbackPoller обнаруживает колбек
8. Статус покупки обновляется на "completed"
```

## Проверка статуса

```bash
# Проверьте статус покупки
curl http://localhost:5000/api/purchase/status/{purchaseId}

# Посмотрите все ожидающие покупки
curl http://localhost:5000/api/purchase/pending
```

## Структура проекта

```
TON/
├── mark-token/          # Контракт Jetton Wallet
│   ├── contracts/       # Исходный код контракта
│   ├── scripts/         # Скрипты деплоя
│   └── wrappers/       # Генерированные обертки
│
└── dotnet-client/      # .NET REST API клиент
    ├── Controllers/     # API эндпоинты
    ├── Services/        # Сервисы кошелька и колбеков
    └── Helpers/         # Вспомогательные классы
```

## Следующие шаги

1. Протестируйте покупку токенов
2. Проверьте начисление комиссий
3. Проверьте получение колбеков
4. После тестирования в testnet - разверните в mainnet

## Возможные проблемы

### Ошибка "TONCENTER_API_KEY not set"
Убедитесь, что файл `.env` существует и содержит правильный API ключ.

### Ошибка "CONTRACT_ADDRESS not set"
Разверните контракт в testnet и скопируйте его адрес в `.env`.

### Колбек не приходит
Убедитесь, что:
- Контракт имеет достаточный баланс токенов
- Адрес destination существует и может принимать сообщения
- CallbackPoller работает (смотрите логи)

### Недостаточно TON для газа
Увеличьте `valueTon` в запросе (например, до 200000000 = 0.2 TON).
