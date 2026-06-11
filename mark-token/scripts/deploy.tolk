import "@acton/io"
import "@acton/emulation/network"
import "@acton/emulation/scripts"

import "@contracts/types"
import "@wrappers/Empty.gen"

fun main() {
    val deployer = scripts.wallet("wallet");

    val contract = Empty.fromStorage({
        balance: 0,
        owner: deployer.address,
        admin: deployer.address,
        platform: deployer.address,
        platformFee: 0,
        referrerFee: 0,
        frozen: 0,
        networkFees: ton("0"),
        gasPricePerUnit: ton("0"),
        feesAuditCount: 0,
    });
    val res = contract.deploy(deployer.address, { value: ton("0.05") });
    if (res.waitForFirstTransaction() == null) {
        return;
    }

    println("Deployed starter contract to {}", contract.address);
    println("Owner is {}", contract.owner());
}
