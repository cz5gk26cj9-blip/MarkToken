import "@acton/emulation/network"
import "@acton/emulation/testing"
import "@acton/testing/expect"

// `beginCell` and `ton()` helpers are available in the Acton testing environment
import "@contracts/types"
import "@wrappers/MarkWallet.gen"

// Use contract-declared `Errors` enum for exit codes

get fun `test purchase distributes fees correctly`() {
    val (wallet, _, buyer, seller, referrer, _) = setupTest();

    val res = wallet.sendPurchaseWithFees(buyer.address, {
        amount: 1000,
        destination: seller.address,
        response: buyer.address,
        referrer: referrer.address,
        forwardTon: ton("0.01"),
        forwardPayload: createEmptyCell()
    }, { value: ton("0.5") }); // Прикрепляем достаточно TON
    expect(res).toHaveSuccessfulTx({
        from: buyer.address,
        to: wallet.address,
    });

    // Баланс списан
    expect(wallet.getBalance()).toEqual(0);
    // Network fees collected: 3 internal sends (seller + platform + referrer)
    expect(wallet.getNetworkFees()).toEqual(30000000);
}

get fun `test bounce restores balance on failed transfer`() {
    val (wallet, _, buyer, seller, referrer, _) = setupTest();

    // Отправляем 1000 токенов на адрес продавца
    val body = beginCell()
        .storeUint(0x851a3c7d, 32) // OP_PURCHASE_WITH_FEES
        .storeUint(0, 64)
        .storeCoins(1000)
        .storeAddress(seller.address)
        .storeAddress(buyer.address)
        .storeAddress(referrer.address)
        .storeCoins(ton("0.01"))
        .storeMaybeRef(createEmptyCell())
        .endCell();

    val msg = createMessage({
        bounce: false,
        value: ton("0.5"),
        dest: wallet.address,
        body,
    });

    val _ = testing.processSingleTraceStep(buyer.address, msg);
    expect(wallet.getBalance()).toEqual(0);

    // Эмулируем Bounce: продавец не смог принять (например, нет газа)
    // Формируем bounce-сообщение от имени продавца
    // Симулируем bounce: сформируем внутренний тело сообщения и отправим "bounced" out-message
    // Extract the outgoing internal-transfer message produced by the purchase
    // Construct an internal-transfer payload that mirrors the one the contract sends to the seller
    // amount after fees: 1000 - 10% - 5% = 850
    val inner = beginCell()
        .storeUint(0x178d4519, 32) // OP_INTERNAL_TRANSFER
        .storeUint(0, 64)
        .storeCoins(850)
        .storeAddress(wallet.address)
        .storeAddress(buyer.address)
        .storeCoins(ton("0.01"))
        .storeMaybeRef(createEmptyCell())
        .endCell();

    val wrapperBody = beginCell().storeUint(0xffffffff, 32).storeSlice(inner.beginParse()).endCell();
    val bouncedMsg = createMessage({
        bounce: false,
        value: ton("0.1"),
        dest: wallet.address,
        body: wrapperBody,
    }).bounced();

    testing.processSingleTraceStep(seller.address, bouncedMsg);

    // Баланс восстановился! (1000 изначально - 1000 списали + 850 вернули = 850)
    expect(wallet.getBalance()).toEqual(850);
}

get fun `test admin can freeze wallet`() {
    val (wallet, admin, buyer, seller, referrer, _) = setupTest();

    val res = wallet.sendFreezeWallet(admin.address, { value: ton("0.05") });
    expect(res).toHaveSuccessfulTx({
        from: admin.address,
        to: wallet.address,
    });

    expect(wallet.getIsFrozen()).toEqual(1);

    val res2 = wallet.sendPurchaseWithFees(buyer.address, {
        amount: 100,
        destination: seller.address,
        response: buyer.address,
        referrer: referrer.address,
        forwardTon: ton("0.01"),
        forwardPayload: createEmptyCell()
    }, { value: ton("0.5") });
    
    expect(res2).toHaveFailedTx({
        from: buyer.address,
        to: wallet.address,
        exitCode: 101,
    });
}

get fun `test non-admin cannot freeze wallet`() {
    val (wallet, _, buyer, _, _, _) = setupTest();

    val res = wallet.sendFreezeWallet(buyer.address, { value: ton("0.05") });
    expect(res).toHaveFailedTx({
        from: buyer.address,
        to: wallet.address,
        exitCode: 100,
    });

    expect(wallet.getIsFrozen()).toEqual(0);
}

get fun `test purchase fails on insufficient balance`() {
    val (wallet, _, buyer, seller, referrer, _) = setupTest();

    val res = wallet.sendPurchaseWithFees(buyer.address, {
        amount: 5000,
        destination: seller.address,
        response: buyer.address,
        referrer: referrer.address,
        forwardTon: ton("0.01"),
        forwardPayload: createEmptyCell()
    }, { value: ton("0.5") });

    expect(res).toHaveFailedTx({
        from: buyer.address,
        to: wallet.address,
        exitCode: 102,
    });

    expect(wallet.getBalance()).toEqual(1000);
}

fun setupTest(): (MarkWallet, Treasury, Treasury, Treasury, Treasury, Treasury) {
    val admin = testing.treasury("admin");
    val buyer = testing.treasury("buyer");
    val seller = testing.treasury("seller");
    val referrer = testing.treasury("referrer");
    val destination = testing.treasury("destination");

    val wallet = MarkWallet.fromStorage({ 
        balance: 1000, 
        owner: buyer.address, 
        admin: admin.address, 
        platform: admin.address, 
        platformFee: 10, 
        referrerFee: 5, 
        frozen: 0,
        networkFees: ton("0"),
        gasPricePerUnit: ton("0.000001"),
        feesAuditCount: 0
    });
    
    val _ = wallet.deploy(admin.address, { value: ton("1") }); // Даем контракту TON на аренду
    // Ensure contract was deployed
    val state = testing.getAccountState(wallet.address);
    expect(state != null).toBeTrue();

    return (wallet, admin, buyer, seller, referrer, destination);
}