import assert from "node:assert/strict";
import {spawn} from "node:child_process";
import {createHash} from "node:crypto";
import {once} from "node:events";
import {mkdir, mkdtemp, readFile, rm, writeFile} from "node:fs/promises";
import {createServer} from "node:http";
import {tmpdir} from "node:os";
import {join, resolve, sep} from "node:path";

const database = process.env.TONNI_ARCHIVE_DATABASE;
assert.match(database ?? "", /(?:^|;)database=tonni_core(?:;|$)/i, "Informe o tonni_core local em TONNI_ARCHIVE_DATABASE.");
assert.match(database, /(?:^|;)(?:server|host)=(?:127\.0\.0\.1|localhost)(?:;|$)/i, "Use a instância local de testes.");
const worker = resolve(process.argv[2] ?? ".tonni-local/build/bin/Tonni.Worker/debug/Tonni.Worker.dll");
const products = ["agua-e-gas", "climatizacao", "dedetizacao", "energia-solar", "extintores", "locacao", "seguranca", "sst"];
const content = [
    {key: "suporte/registro.xml", type: "application/xml", bytes: Buffer.from("<registro>Atenção</registro>")},
    {key: "ordens/evidencia.bin", type: "application/octet-stream", bytes: Buffer.from([0, 4, 10, 27, 255])}
];

async function storage(buckets) {
    const server = createServer(async (request, response) => {
        const url = new URL(request.url, "http://localhost");
        const [, bucket, ...parts] = url.pathname.split("/");
        const key = decodeURIComponent(parts.join("/"));
        let objects = buckets.get(bucket);
        if (request.method === "PUT" && !key) {
            buckets.set(bucket, objects ?? new Map());
            response.writeHead(200).end();
        } else if (!objects) {
            response.writeHead(404, {"Content-Type": "application/xml"}).end("<Error><Code>NoSuchBucket</Code></Error>");
        } else if (request.method === "GET" && url.searchParams.has("list-type")) {
            const index = Number(url.searchParams.get("continuation-token") ?? 0);
            const item = [...objects.values()][index];
            const more = index + 1 < objects.size;
            const token = more ? "<NextContinuationToken>" + (index + 1) + "</NextContinuationToken>" : "";
            const entry = item ? "<Contents><Key>" + item.key + "</Key><Size>" + item.bytes.length + "</Size></Contents>" : "";
            response.writeHead(200, {"Content-Type": "application/xml"}).end(
                "<ListBucketResult><IsTruncated>" + more + "</IsTruncated>" + token + entry + "</ListBucketResult>");
        } else if (request.method === "PUT" && key) {
            if (request.headers["if-none-match"] === "*" && objects.has(key)) {
                response.writeHead(412).end();
                return;
            }
            const chunks = [];
            for await (const chunk of request) chunks.push(chunk);
            objects.set(key, {key, type: request.headers["content-type"], bytes: Buffer.concat(chunks)});
            response.writeHead(200, {ETag: '"synthetic"'}).end();
        } else if (request.method === "GET" && objects.has(key)) {
            const item = objects.get(key);
            response.writeHead(200, {"Content-Type": item.type, "Content-Length": item.bytes.length}).end(item.bytes);
        } else {
            response.writeHead(404).end();
        }
    });
    server.listen(0, "127.0.0.1");
    await once(server, "listening");
    return {server, endpoint: "http://127.0.0.1:" + server.address().port};
}

async function run(command, options, expectedError) {
    const child = spawn("dotnet", [worker, command], {
        env: {...process.env, ...options},
        stdio: ["ignore", "pipe", "pipe"],
        windowsHide: true
    });
    const output = [];
    for (const stream of [child.stdout, child.stderr]) stream.on("data", chunk => output.push(chunk));
    const [code] = await once(child, "close");
    const text = Buffer.concat(output).toString("utf8");
    if (expectedError) {
        assert.notEqual(code, 0, command);
        assert.match(text, expectedError);
    } else {
        assert.equal(code, 0, text);
    }
    return text;
}

const parent = resolve(tmpdir());
const root = await mkdtemp(join(parent, "tonni-segment-restore-"));
const source = await storage(new Map(products.map(p => ["tonni-" + p, new Map(content.map(o => [o.key, o]))])));
const imported = new Map();
const target = await storage(imported);
try {
    for (const product of products) {
        const bucket = "tonni-" + product;
        const pack = join(root, product);
        const keys = pack + "-test-keys";
        const keyName = "key-10000000-0000-0000-0000-000000000000.xml";
        await mkdir(keys);
        await writeFile(join(keys, keyName), "<key><fixture>" + product + "</fixture></key>");
        const options = {
            TONNI_PRODUCT: product,
            TONNI_ARCHIVE_DIRECTORY: pack,
            TONNI_ARCHIVE_IMAGE: "tonni:teste-recuperacao",
            TONNI_KEY_DIRECTORY: keys,
            TONNI_ARCHIVE_S3_ENDPOINT: source.endpoint,
            TONNI_ARCHIVE_S3_BUCKET: bucket,
            TONNI_ARCHIVE_S3_KEY: "recuperacao-ficticia",
            TONNI_ARCHIVE_S3_SECRET: "recuperacao-ficticia"
        };
        await run("--segment-backup", options);
        const manifestPath = join(pack, "segmento.json");
        const manifest = JSON.parse(await readFile(manifestPath, "utf8"));
        assert.equal(manifest.Product, product);
        assert.ok(manifest.Tables.length > 0);
        assert.ok(manifest.Tables.every(t => t.Name.startsWith(product.replaceAll("-", "_") + "_")));
        const structure = await readFile(join(pack, "estrutura.sql"), "utf8");
        assert.deepEqual([...structure.matchAll(/^CREATE TABLE \x60([a-z_]+)\x60/gm)].map(match => match[1]),
            manifest.Tables.map(table => table.Name));
        assert.ok(structure.includes("VALUES ('" + product + "', " + manifest.Schema + ")"));
        assert.equal(await readFile(join(pack, "chaves", keyName), "utf8"), await readFile(join(keys, keyName), "utf8"));
        const rehearsal = await run("--segment-rehearse", options);
        assert.match(rehearsal, /chaves estrangeiras conferidas/);
        console.log(rehearsal.trim());

        const objects = {...options, TONNI_ARCHIVE_DIRECTORY: join(pack, "arquivos"), TONNI_ARCHIVE_S3_ENDPOINT: target.endpoint};
        await run("--objects-import", objects);
        for (const entry of content) assert.deepEqual(imported.get(bucket).get(entry.key), entry);
        await run("--objects-import", objects, /Use um bucket vazio/);

        if (product === "sst") {
            await run("--segment-rehearse", {...options, TONNI_PRODUCT: "locacao"}, /produto ou a versão/);
            await run("--segment-restore", options, /já contém dados/);
            await writeFile(join(pack, "estrutura.sql"), structure + "-- alteração\n");
            await run("--segment-rehearse", options, /estrutura\.sql diverge do manifesto/);
            await writeFile(join(pack, "estrutura.sql"), structure);
            const file = join(pack, "tabelas", manifest.Tables[0].Name + ".jsonl");
            const bytes = await readFile(file);
            await writeFile(file, Buffer.concat([bytes, Buffer.from("[]\n")]));
            await run("--segment-rehearse", options, /diverge do manifesto/);
            await writeFile(file, bytes);

            const branches = manifest.Tables.find(table => table.Name === "sst_unidade");
            assert.ok(branches.Rows > 0, "O MySQL local deve ter os dados fictícios de SST.");
            const branchFile = join(pack, "tabelas", branches.Name + ".jsonl");
            const originalBranches = await readFile(branchFile, "utf8");
            const branchRows = originalBranches.trimEnd().split("\n");
            const branch = JSON.parse(branchRows[0]);
            const companyColumn = branches.Columns.indexOf("company_id");
            assert.notEqual(companyColumn, -1);
            branch[companyColumn] = Buffer.from("ad79180a-8705-40c2-a24a-a146e1b68869").toString("hex").toUpperCase();
            branchRows[0] = JSON.stringify(branch);
            const orphan = branchRows.join("\n") + "\n";
            const originalDigest = branches.Sha256;
            branches.Sha256 = createHash("sha256").update(orphan).digest("hex").toUpperCase();
            await writeFile(branchFile, orphan);
            await writeFile(manifestPath, JSON.stringify(manifest));
            await run("--segment-rehearse", options, /sem correspondente em sst_/);
            await writeFile(branchFile, originalBranches);
            branches.Sha256 = originalDigest;
            await writeFile(manifestPath, JSON.stringify(manifest));

            const savedKey = join(pack, "chaves", keyName);
            const keyBytes = await readFile(savedKey);
            await writeFile(savedKey, "chave alterada");
            await run("--segment-rehearse", options, /diverge do manifesto/);
            await writeFile(savedKey, keyBytes);
            const privateFiles = JSON.parse(await readFile(join(pack, "arquivos", "manifest.json"), "utf8"));
            await writeFile(join(pack, "arquivos", privateFiles[0].File), "arquivo alterado");
            await run("--segment-rehearse", options, /Arquivo privado corrompido/);
        }
    }
} finally {
    source.server.close();
    target.server.close();
    assert.ok(root.startsWith(join(parent, "tonni-segment-restore-")) && !root.endsWith(sep));
    await rm(root, {recursive: true, force: true});
}
