import "@acton/io"
import "@acton/emulation/network"
import "@acton/emulation/scripts"

import "@contracts/types"
import "@wrappers/MarkWallet.gen"
import "@acton/types/big_array"

fun main() {
    val admin = scripts.wallet("admin");
    val buyer = scripts.wallet("buyer");
    val seller = scripts.wallet("seller");
    val referrer = scripts.wallet("referrer");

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

    val _ = wallet.deploy(admin.address, { value: ton("1") });

    // send purchase
    val res = wallet.sendPurchaseWithFees(buyer.address, {
        amount: 1000,
        destination: seller.address,
        response: buyer.address,
        referrer: referrer.address,
        forwardTon: ton("0.01"),
        forwardPayload: beginCell().endCell()
    }, { value: ton("0.5") });

    val trace = res.waitForTrace();
    println("TRACE:");
    println(trace);
    if (trace != null && trace.size() > 0) {
        val first = trace.at(0);
        println("FIRST TX:");
        println(first);
        println("gasUsed= {}", first.gasUsed);
        println("outMessages count= {}", first.outMessages.size());
    }
}
