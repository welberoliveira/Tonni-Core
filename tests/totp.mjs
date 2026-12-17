import { createHmac } from "node:crypto";

export function totp(secret) {
    const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    const key = [];
    let bits = 0;
    let buffer = 0;
    for (const char of secret) {
        buffer = (buffer << 5) | alphabet.indexOf(char);
        bits += 5;
        if (bits < 8) continue;
        bits -= 8;
        key.push((buffer >> bits) & 255);
    }
    const counter = Buffer.alloc(8);
    counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30000)));
    const digest = createHmac("sha1", Buffer.from(key)).update(counter).digest();
    return String(((digest.readInt32BE(digest[19] & 15) & 2147483647) % 1000000)).padStart(6, "0");
}
