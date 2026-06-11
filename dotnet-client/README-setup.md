# Настройка .NET клиента для mark-token

## Шаг 1: Получите API ключ TonCenter

Зайдите на https://testnet.toncenter.com и получите API ключ.

## Шаг 2: Создайте файл .env

```bash
cd /Users/m.fomenko/Documents/TON/dotnet-client
cp .env.example .env
```

## Шаг 3: Отредактируйте .env

```env
# TonCenter API Configuration
TONCENTER_API_KEY=860a8eae5b1c4f0e8f103970fad0fa5b2fd4430c9333582b7738c7278a61faf8
TONCENTER_BASE=https://testnet.toncenter.com

# Contract Configuration - вставьте адрес из деплоя
CONTRACT_ADDRESS=kQAosxBCyvXu5qLWYgIYZY22Gq_xf1LeeA2rTMkQ5oyXFaQt

# Wallet Configuration - мнемоника вашего deployer кошелька
WALLET_SEED=word1 word2 word3 ... word24
```

## Шаг 4: Получите мнемонику кошелька

```bash
cd /Users/m.fomenko/Documents/TON/mark-token
acton wallet export deployer
```

Скопируйте мнемоническую фразу (24 слова) в `WALLET_SEED`.

## Шаг 5: Запустите .NET клиент

```bash
cd /Users/m.fomenko/Documents/TON/dotnet-client
dotnet run
```

Сервис запустится на http://localhost:5000.
