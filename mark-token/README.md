# mark-token

Контракт Jetton кошелька с функцией покупки токенов за TON с комиссиями.

## Структура контракта

Контракт реализует Jetton кошелек с дополнительной операцией покупки:

- `OP_PURCHASE_WITH_FEES` (0x851a3c7d) - покупка токенов с комиссиями
- `OP_TRANSFER` (0xf8a7ea5) - стандартный трансфер
- Административные операции: freeze, force_withdraw, управление комиссиями

## Комиссии

- Platform fee: 10% (настраивается)
- Referrer fee: 5% (настраивается)

## Развертывание

### В тестовой сети

```bash
# Создаем кошелек
acton wallet new --name deployer --local --airdrop

# Развертываем контракт с начальным балансом
acton script scripts/deploy-with-balance.tolk --net testnet
```

После деплоя скопируйте адрес контракта - он понадобится для .NET клиента.

## Тесты

```bash
acton test
```
