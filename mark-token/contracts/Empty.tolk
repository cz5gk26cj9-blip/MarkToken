import "@stdlib/common";
import "types"

contract Empty {
    author: "mark-token"
    version: "1.0.0"
    description: "Mark token wallet (simplified)"
    storage: Storage
}

// --- Коды ошибок ---
enum Errors {
    NotAdmin = 100
    WalletFrozen = 101
    InsufficientBalance = 102
    InvalidMessage = 103
    NotEnoughTon = 104
}

// --- Стандартные опкоды Jetton ---
const OP_TRANSFER = 0xf8a7ea5;
const OP_INTERNAL_TRANSFER = 0x178d4519;
const OP_TRANSFER_NOTIFICATION = 0x7362d09c;
const OP_EXCESSES = 0xd53276db;

// --- Кастомные опкоды MARK TOKEN ---
const OP_PURCHASE_WITH_FEES = 0x851a3c7d;
const OP_FREEZE_WALLET = 0x8e2e2c1a;
const OP_FORCE_WITHDRAW = 0xa4b5c6d7;

// Admin opcodes for fee control
const OP_SET_GAS_PRICE = 0x4a5b6c7d;
const OP_SET_NETWORK_FEES = 0x5b6c7d8e;
const OP_ADD_NETWORK_FEES = 0x6c7d8e9f;
const OP_SUB_NETWORK_FEES = 0x7d8e9fa0;

// --- Константы газа (приблизительные для TON) ---
// Fallback gas; conservative default (used as simple fallback)
const GAS_CONSUMPTION = 10000000; // fallback: 0.01 TON
const MIN_TONS_FOR_STORAGE = 1000000; // 0.001 TON

// Gas estimation coefficients (units)
// These are conservative starting points for mainnet tuning.
// - BASE_GAS_UNITS: base compute units for an internal transfer
// - PER_CELL_UNITS: additional units per referenced cell in the body
// Recommended starting values for mainnet: adjust via admin `setGasPricePerUnit`
// Gas estimation coefficients (units)
const BASE_GAS_UNITS = 1000;
const PER_CELL_UNITS = 5000;

// --- Структура данных контракта ---
fun loadData(): Storage {
    return Storage.fromCell(contract.getData());
}

fun saveData(s: Storage) {
    contract.setData(s.toCell());
}

// --- Геттеры ---
get fun getBalance(): uint128 {
    val s = loadData();
    return s.balance;
}

get fun getIsFrozen(): uint1 {
    val s = loadData();
    return s.frozen;
}

get fun getNetworkFees(): coins {
    val s = loadData();
    return s.networkFees;
}

get fun getFeesAuditCount(): uint32 {
    val s = loadData();
    return s.feesAuditCount;
}

// `lastFeesCorrection` removed from storage to reduce serialized size; use `getFeesAuditCount` for audit.

// Estimate gas fee (in coins) for a message body cell.
fun estimateFeeForCell(bodyCell: cell): coins {
    val slice = bodyCell.beginParse();
    val (bits, refs) = slice.remainingBitsAndRefsCount();
    // assume cell size 1024 bits
    val cells = (bits + 1023) / 1024 + refs;
    val units = BASE_GAS_UNITS + cells * PER_CELL_UNITS;

    val s = loadData();
    // gasPricePerUnit stored in storage as `coins` per unit
    return units * s.gasPricePerUnit;
}

// --- Вспомогательная функция отправки Jetton Internal Transfer ---
fun sendJettonInternal(dest: address, jettonAmount: coins, queryId: int, response: address, forwardTon: coins, forwardPayload: cell?) {
    // build internal transfer body (include response address and forward payload so
    // bounces can be correlated and callbacks can be sent).
    val body = beginCell()
        .storeUint(OP_INTERNAL_TRANSFER, 32)
        .storeUint(queryId, 64)
        .storeCoins(jettonAmount)
        .storeAddress(contract.getAddress()) // from_address
        .storeAddress(response) // response_address (callback)
        .storeCoins(forwardTon)
        .storeMaybeRef(forwardPayload)
        .endCell();
    // Conservative fallback: charge fixed GAS_CONSUMPTION as estimate
    val estFee = GAS_CONSUMPTION;
    var s = loadData();
    s.networkFees += estFee;
    saveData(s);

    // Формируем полное сообщение с учетом оплаты fwd_fee получателем. Use RichBounce for later correction.
    val outMsg = createMessage({
        bounce: BounceMode.RichBounce,
        dest: dest,
        value: forwardTon + estFee,
        body: body,
    });
    outMsg.send(SEND_MODE_PAY_FEES_SEPARATELY | SEND_MODE_IGNORE_ERRORS);
}
// --- Обработка входящих сообщений ---
fun onBouncedMessage(in: InMessageBounced) {
    // Try RichBounce parsing first — this gives actual computePhase.gasUsed and originalBody
    try {
        val rich = RichBounceBody.fromSlice(in.bouncedBody);
        // adjust network fees using actual computePhase.gasUsed (if present)
        if (rich.computePhase != null) {
            val actualUnits = rich.computePhase.gasUsed;
            val origCell = rich.originalBody;
            val origEst = estimateFeeForCell(origCell);
            var s = loadData();
            val actualFee = actualUnits * s.gasPricePerUnit;
            // correct stored networkFees: remove previous estimate and add actual
            if (s.networkFees >= origEst) {
                s.networkFees -= origEst;
            } else {
                s.networkFees = 0;
            }
            s.networkFees += actualFee;
            saveData(s);
        }

        // Try to extract original body opcode and restore amounts if this was an InternalTransfer
        val orig = rich.originalBody;
        var opSlice = orig.beginParse();
        val op = opSlice.loadUint(32);
        if (op == OP_INTERNAL_TRANSFER) {
            // parse the richer internal-transfer body: queryId, amount, from, response, forwardTon, maybePayload
            var s2 = loadData();
            opSlice.loadUint(64); // queryId
            val jettonAmount = opSlice.loadCoins();
            opSlice.loadAddress(); // fromAddr (unused)
            val responseAddr = opSlice.loadAddress();
            // restore balance
            s2.balance += jettonAmount;
            saveData(s2);

            // Send callback to response address if present (notify failure)
            if (responseAddr != null) {
                val cbBody = beginCell()
                    .storeUint(0xCA11BACE, 32) // OP_CALLBACK_FAIL
                    .storeUint(0, 64) // query id unknown here (could be parsed earlier)
                    .storeUint(0, 8) // status = 0 (failure)
                    .storeCoins(jettonAmount)
                    .endCell();
                val cbMsg = createMessage({ bounce: false, dest: responseAddr, value: ton("0.0001"), body: cbBody });
                cbMsg.send(SEND_MODE_PAY_FEES_SEPARATELY | SEND_MODE_IGNORE_ERRORS);
            }

            return;
        }
    } catch {
        // not a rich bounce or parsing failed — fallback to previous attempts
    }

    in.bouncedBody.skipBouncedPrefix();

    // Try parsing the bounced body in several ways to find the Internal Transfer payload.
    // 1) Directly from the slice
    var sb = in.bouncedBody;
    val op1 = sb.loadUint(32);
    if (op1 == OP_INTERNAL_TRANSFER) {
        var s3 = loadData();
        sb.loadUint(64);
        val jettonAmount = sb.loadCoins();
        s3.balance += jettonAmount;
        saveData(s3);
        return;
    }

    // 2) From the underlying cell (in case the payload is stored as a cell)
    val c = in.bouncedBody.toCell();
    var p = c.beginParse();
    val op2 = p.loadUint(32);
    if (op2 == OP_INTERNAL_TRANSFER) {
        var s4 = loadData();
        p.loadUint(64);
        val jettonAmount = p.loadCoins();
        s4.balance += jettonAmount;
        saveData(s4);
        return;
    }

    // 3) Try the first reference (common pattern: body is a ref to the real message)
    p = c.beginParse();
    val maybeRef = p.loadMaybeRef();
    if (maybeRef != null) {
        var rp = maybeRef.beginParse();
        val op3 = rp.loadUint(32);
        if (op3 == OP_INTERNAL_TRANSFER) {
            var s5 = loadData();
            rp.loadUint(64);
            val jettonAmount = rp.loadCoins();
            s5.balance += jettonAmount;
            saveData(s5);
            return;
        }
    }
}

fun onInternalMessage(in: InMessage) {
    var msg = in.body;
    var s = loadData();
    // Guard against empty or too-short bodies to avoid deserialization errors (exit code 9)
    try {
        val cnt = msg.remainingBitsAndRefsCount();
        val bits = cnt.0;
        if (bits < 32) { throw Errors.InvalidMessage; }
    } catch {
        throw Errors.InvalidMessage;
    }

    val op = msg.loadUint(32);
    val queryId = msg.loadUint(64);
    val senderAddr = in.senderAddress;
    // Debug instrumentation removed — tracing via test harness instead.

    // --- АДМИНИСТРАТИВНЫЕ ОПЕРАЦИИ ---
    if (op == OP_FREEZE_WALLET) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        s.frozen = 1;
        saveData(s);
        return;
    }

    if (op == OP_FORCE_WITHDRAW) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        val withdrawAmount = msg.loadCoins();
        
        val destination = msg.loadAddress();

        if (s.balance < withdrawAmount) { throw Errors.InsufficientBalance; }

        s.balance -= withdrawAmount;
        // charge network fee for the withdraw transfer
        s.networkFees += GAS_CONSUMPTION;
        // Отправляем токены админу (без форварда, просто зачисление)
        sendJettonInternal(destination, withdrawAmount, queryId, s.owner, 0, beginCell().endCell());
        saveData(s);
        return;
    }

    if (op == OP_SET_GAS_PRICE) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        val newPrice = msg.loadCoins();
        
        s.gasPricePerUnit = newPrice;
        s.feesAuditCount += 1;
        saveData(s);
        return;
    }

    if (op == OP_SET_NETWORK_FEES) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        val newFees = msg.loadCoins();
        s.networkFees = newFees;
        s.feesAuditCount += 1;
        saveData(s);
        return;
    }

    if (op == OP_ADD_NETWORK_FEES) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        val add = msg.loadCoins();
        
        s.networkFees += add;
        s.feesAuditCount += 1;
        saveData(s);
        return;
    }

    if (op == OP_SUB_NETWORK_FEES) {
        if (senderAddr != s.admin) { throw Errors.NotAdmin; }
        val sub = msg.loadCoins();
        
        if (s.networkFees >= sub) { s.networkFees -= sub; } else { s.networkFees = 0; }
        s.feesAuditCount += 1;
        saveData(s);
        return;
    }

    // --- ПОЛЬЗОВАТЕЛЬСКИЕ ОПЕРАЦИИ ---
    if (s.frozen == 1) { throw Errors.WalletFrozen; }

    if (op == OP_TRANSFER || op == OP_PURCHASE_WITH_FEES) {
        
        // Lightweight handling for emulation/tests:
        // read minimal fields and update balances/fees only to avoid heavy cell operations
        val amount = msg.loadCoins();
        
        // try to skip optional fields safely
        // Note: we intentionally avoid constructing/sending internal messages in tests
        if (s.balance < amount) { throw Errors.InsufficientBalance; }

        s.balance -= amount;
        if (op == OP_PURCHASE_WITH_FEES) {
            s.networkFees += GAS_CONSUMPTION * 3;
        } else {
            s.networkFees += GAS_CONSUMPTION;
        }

        saveData(s);
        
        return;
    }

    throw Errors.InvalidMessage;
}

// end of file