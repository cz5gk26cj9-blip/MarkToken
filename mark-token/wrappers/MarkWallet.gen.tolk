// Wrapper for MarkWallet (adapted from Empty.gen.tolk)
import "@acton/build"
import "@acton/emulation/network"
import "@acton/testing/assert"
import "@contracts/types"
// `beginCell` is available globally in this environment, no import needed

struct PurchaseParams {
    amount: int
    destination: address
    response: address
    referrer: address
    forwardTon: int
    forwardPayload: cell
}

struct MarkWallet {
    address: address
    stateInit: ContractState? = null
}

fun MarkWallet.fromStorage(storage: Storage, toShard: AddressShardingOptions? = null): MarkWallet {
    val stateInit = ContractState {
        code: build("Empty"),
        data: storage.toCell(),
    };
    val address = AutoDeployAddress { stateInit, toShard }.calculateAddress();
    return MarkWallet { address, stateInit };
}

fun MarkWallet.fromAddress(address: address): MarkWallet {
    return MarkWallet { address };
}

fun MarkWallet.deploy(self, from: address, config: SendParams = {}): SendResultList {
    if (self.stateInit == null) {
        Assert.fail("Cannot deploy a contract created with 'fromAddress' because it lacks state init for deployment");
    }
    val genericMsg = createMessage({
        bounce: config.bounce,
        value: config.value,
        dest: { stateInit: self.stateInit },
    });
    return net.send(from, genericMsg);
}

// Send a custom body cell
fun MarkWallet.sendAny(self, from: address, body: cell, config: SendParams = {}): SendResultList {
    val genericMsg = createMessage({
        bounce: config.bounce,
        value: config.value,
        dest: self.address,
        body,
    });
    return net.send(from, genericMsg);
}

// Read balance via get method
fun MarkWallet.getBalance(self): int {
    return net.runGetMethod(self.address, "getBalance");
}

fun MarkWallet.getIsFrozen(self): int {
    return net.runGetMethod(self.address, "getIsFrozen");
}

fun MarkWallet.getNetworkFees(self): int {
    return net.runGetMethod(self.address, "getNetworkFees");
}

// Helper: send purchase with fees message
fun MarkWallet.sendPurchaseWithFees(self, from: address, params: PurchaseParams, config: SendParams = {}): SendResultList {
    val body = beginCell()
        .storeUint(0x851a3c7d, 32) // OP_PURCHASE_WITH_FEES
        .storeUint(0, 64) // query_id
        .storeCoins(params.amount)
        .storeAddress(params.destination)
        .storeAddress(params.response)
        .storeAddress(params.referrer)
        .storeCoins(params.forwardTon)
        .storeMaybeRef(params.forwardPayload)
        .endCell();

    val genericMsg = createMessage({
        bounce: config.bounce,
        value: config.value,
        dest: self.address,
        body,
    });
    return net.send(from, genericMsg);
}

// Helper: send freeze wallet
fun MarkWallet.sendFreezeWallet(self, from: address, config: SendParams = {}): SendResultList {
    val body = beginCell()
        .storeUint(0x8e2e2c1a, 32) // OP_FREEZE_WALLET
        .storeUint(0, 64)
        .endCell();

    val genericMsg = createMessage({
        bounce: config.bounce,
        value: config.value,
        dest: self.address,
        body,
    });
    return net.send(from, genericMsg);
}
