import "@acton/io"
import "@acton/emulation/network"
import "@acton/emulation/scripts"

import "@contracts/types"
import "@wrappers/MarkWallet.gen"

// Развертывает контракт с начальным балансом токенов для продажи
fun main() {
    val deployer = scripts.wallet("deployer");

    // Начальный баланс токенов на контракте
    val initialBalance = 1000000; // 1 миллион токенов

    // Создаем контракт с начальным балансом
    val contract = MarkWallet.fromStorage({
        balance: initialBalance,
        owner: deployer.address,      // Владелец токенов
        admin: deployer.address,       // Администратор
        platform: deployer.address,    // Платформа для получения комиссии
        platformFee: 10,               // Комиссия платформы 10%
        referrerFee: 5,                // Комиссия реферера 5%
        frozen: 0,
        networkFees: ton("0"),
        gasPricePerUnit: ton("0"),
        feesAuditCount: 0,
    });

    // Деплой с достаточным количеством TON для газа
    val res = contract.deploy(deployer.address, { value: ton("0.5") });
    if (res.waitForFirstTransaction() == null) {
        println("Не удалось развернуть контракт");
        return;
    }

    println("Контракт успешно развернут!");
    println("Адрес контракта: {}", contract.address);
    println("Владелец: {}", deployer.address);
    println("Начальный баланс: {} токенов", initialBalance);

    // Проверяем баланс через get метод
    val balance = MarkWallet.fromAddress(contract.address).getBalance();
    println("Проверенный баланс: {}", balance);
}
