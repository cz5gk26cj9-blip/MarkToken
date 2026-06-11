import "@tolk/core.tolk";

// Глобальные переменные для хранения состояния контракта
var balance: int;
var owner_address: slice;
var admin_address: slice; // Адрес администратора платформы
var is_frozen: bool;      // Флаг заморозки

// Вспомогательная функция для получения адреса отправителя из контекста
fun getSender(): slice {
    // В реальном контракте адрес отправителя берется из регистра c7 (context)
    return contractLoadC7().loadAddress();
}

fun onInternalMessage(msg: slice) {
    var op: int = msg.loadUint(32);
    var query_id: int = msg.loadUint(64);
    var sender: slice = getSender();

    // --- БЛОК АДМИНИСТРАТИВНЫХ ОПЕРАЦИЙ ---
    // Проверка прав администратора для критических операций
    if (op == 0x8e2e2c1a || op == 0x9f3f3d2b || op == 0xa4b5c6d7) {
        // Сравниваем отправителя с сохраненным адресом админа
        if (sender != admin_address) {
            return; // Если не админ, прерываем выполнение
        }
    }

    // Операция заморозки кошелька
    if (op == 0x8e2e2c1a) { св
        is_frozen = true;
        saveData();
        return;
    }

    // Операция разморозки кошелька
    if (op == 0x9f3f3d2b) { 
        is_frozen = false;
        saveData();
        return;
    }

    // Операция принудительного изъятия токенов
    if (op == 0xa4b5c6d7) { ;; force_withdraw
        var withdraw_amount: int = msg.loadCoins(); // Сколько забрать
        var destination_address: slice = msg.loadAddress(); // Куда отправить

        // Проверяем, что баланс покрывает изъятие
        if (balance >= withdraw_amount) {
            balance -= withdraw_amount;
            // Отправляем токены на указанный адрес
            sendJettonInternal(destination_address, withdraw_amount, query_id);
            saveData();
        }
        return;
    }

    // --- БЛОК ПОЛЬЗОВАТЕЛЬСКИХ ОПЕРАЦИЙ ---
    // Проверка заморозки перед любыми переводами
    if (is_frozen) {
        return; // Если кошелек заморожен, любые переводы запрещены
    }

    // ... далее идет обработка обычного transfer и purchase_with_fees
}