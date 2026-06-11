// Minimal helper utilities for callbacks and polling TonCenter
// Usage notes: these are small convenience helpers. TonCenter API responses vary;
// adjust field access according to the actual API response shape you get.

import fetch from 'node-fetch';

export function decodeCallbackMessage(data: string, isBase64 = true) {
  // data: base64 or hex containing raw message body where first 4 bytes = opcode (big-endian)
  const buf = isBase64 ? Buffer.from(data, 'base64') : Buffer.from(data, 'hex');
  if (buf.length < 4) throw new Error('Body too small to contain opcode');
  const opcode = buf.readUInt32BE(0);
  const payload = buf.slice(4);
  return { opcode, payload };
}

export async function pollTonCenterForCallback(options: {
  apiKey: string;
  address: string; // address to watch for out messages (contract or wallet)
  opcodes: number[]; // list of opcodes to match (e.g., [0xCA11BAC0, 0xCA11BACE])
  timeoutMs?: number;
  intervalMs?: number;
}) {
  const { apiKey, address, opcodes, timeoutMs = 120000, intervalMs = 2000 } = options;
  const deadline = Date.now() + timeoutMs;

  while (Date.now() < deadline) {
    const url = `https://testnet.toncenter.com/api/v2/getTransactions?address=${encodeURIComponent(address)}&limit=50&api_key=${apiKey}`;
    const res = await fetch(url);
    if (!res.ok) throw new Error(`TonCenter request failed: ${res.status}`);
    const json = await res.json();
    const txs = json.result || [];

    for (const tx of txs) {
      // TonCenter shapes vary. Try common locations for out messages.
      const outMsgs = tx.out_msgs || tx.out_messages || tx.out_messages_list || tx.out_messages_data || [];
      for (const m of outMsgs) {
        // try several possible body locations
        const bodyBase64 = m.body || m.msg_data?.body || m['message']?.body || m.boc || m.data?.body;
        if (!bodyBase64) continue;
        try {
          const decoded = decodeCallbackMessage(bodyBase64, true);
          if (opcodes.includes(decoded.opcode)) {
            return { tx, message: m, decoded };
          }
        } catch (e) {
          // not a callback body, ignore
        }
      }
    }

    await new Promise((r) => setTimeout(r, intervalMs));
  }

  throw new Error('Callback not found within timeout');
}

// NOTE: A full `sendPurchaseWithCallback` implementation requires signing and
// building a BOC for the specific wallet/ABI. Here we provide a minimal skeleton
// that outlines how to integrate building/sending with TonCenter – actual BOC
// creation should be implemented using your preferred SDK and ABI.
export async function sendPurchaseWithCallback(params: {
  apiKey: string; // TonCenter API key (for sendBoc)
  bocBase64: string; // prebuilt signed BOC to send (created with SDK/your wrappers)
}) {
  const { apiKey, bocBase64 } = params;
  const url = 'https://testnet.toncenter.com/api/v2/sendBoc';
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ boc: bocBase64, api_key: apiKey }),
  });
  if (!res.ok) throw new Error(`sendBoc failed: ${res.status}`);
  const json = await res.json();
  return json;
}

export default { decodeCallbackMessage, pollTonCenterForCallback, sendPurchaseWithCallback };
