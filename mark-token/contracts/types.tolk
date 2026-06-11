import "@stdlib/common"

struct Storage {
    balance: uint128
    owner: address
    admin: address
    platform: address
    platformFee: uint8
    referrerFee: uint8
    frozen: uint1
    networkFees: coins
    gasPricePerUnit: coins
    feesAuditCount: uint32
}

fun Storage.toCell(self): cell {
    // Pack variable-length fields into a single reference cell to avoid main cell overflow.
    val aux = beginCell()
        .storeUint(self.platformFee, 8)
        .storeUint(self.referrerFee, 8)
        .storeUint(self.frozen, 1)
        .storeCoins(self.networkFees)
        .storeCoins(self.gasPricePerUnit)
        .storeUint(self.feesAuditCount, 32)
        .endCell();

    return beginCell()
        .storeUint(self.balance, 128)
        .storeAddress(self.owner)
        .storeAddress(self.admin)
        .storeAddress(self.platform)
        .storeMaybeRef(aux)
        .endCell();
}

fun Storage.fromCell(c: cell): Storage {
    var s = c.beginParse();
    val mainBalance = s.loadUint(128) as uint128;
    val mainOwner = s.loadAddress();
    val mainAdmin = s.loadAddress();
    val mainPlatform = s.loadAddress();

    // Optional aux cell with remaining fields
    val maybeAux = s.loadMaybeRef();
    if (maybeAux == null) {
        return Storage {
            balance: mainBalance,
            owner: mainOwner,
            admin: mainAdmin,
            platform: mainPlatform,
            platformFee: 0,
            referrerFee: 0,
            frozen: 0,
            networkFees: ton("0"),
            gasPricePerUnit: ton("0"),
            feesAuditCount: 0,
        };
    }

    var aux = maybeAux.beginParse();
    return Storage {
        balance: mainBalance,
        owner: mainOwner,
        admin: mainAdmin,
        platform: mainPlatform,
        platformFee: aux.loadUint(8) as uint8,
        referrerFee: aux.loadUint(8) as uint8,
        frozen: aux.loadUint(1) as uint1,
        networkFees: aux.loadCoins(),
        gasPricePerUnit: aux.loadCoins(),
        feesAuditCount: aux.loadUint(32) as uint32,
    };
}
