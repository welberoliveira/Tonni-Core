import assert from "node:assert/strict";
import { inflateRawSync } from "node:zlib";

// O exportador do Core usa ZIP com planilhas OOXML, deflate e tamanhos no cabeçalho local.
export function worksheet(buffer, number) {
    const name = "xl/worksheets/sheet" + number + ".xml";
    for (let start=0; start+30<=buffer.length && buffer.readUInt32LE(start)===0x04034b50;) {
        const method=buffer.readUInt16LE(start+8), length=buffer.readUInt32LE(start+18);
        const end=start+30+buffer.readUInt16LE(start+26), content=end+buffer.readUInt16LE(start+28);
        assert.ok(content+length<=buffer.length);
        if (buffer.toString("utf8",start+30,end)===name) {
            const data=buffer.subarray(content,content+length);
            return (method===8 ? inflateRawSync(data) : data).toString("utf8");
        }
        start=content+length;
    }
    assert.fail("Planilha ausente: "+name);
}
