import { spawn } from "node:child_process";
import { resolve } from "node:path";
import assert from "node:assert/strict";
import http from "node:http";

const database = process.env.TONNI_QA_AUTH_DATABASE;
const schemaOf = connection => typeof connection === "string" ? connection.match(/(?:^|;)Database=(tonni_qa_[a-z0-9_]+)(?:;|$)/i)?.[1] : undefined;
const physical = schemaOf(database);
assert.ok(physical, "Informe uma conexão de teste TONNI_QA_AUTH_DATABASE com o prefixo tonni_qa_.");
const output = process.env.TONNI_QA_BUILD ?? ".tonni-local/build-auth";
const ext = resolve(process.env.TONNI_QA_EMAIL ?? ".tonni-local/qa-auth-mail");
const publicPort = 5200;
const upstream = 5210;
const slugs = ["extintores","sst","climatizacao","seguranca","dedetizacao","agua-e-gas","energia-solar","locacao"];
const webDatabases = JSON.parse(process.env.TONNI_QA_WEB_DATABASES ?? "{}");
const workerDatabases = JSON.parse(process.env.TONNI_QA_WORKER_DATABASES ?? "{}");
for (const [slug, connection] of [...Object.entries(webDatabases),...Object.entries(workerDatabases)]) {
    assert.ok(slugs.includes(slug) && schemaOf(connection) === physical, "Cada conexão deve apontar para o mesmo esquema de teste do segmento.");
}
const children = [];
let stopping = false;

function run(command, args, extra, cwd = process.cwd()) {
    const child = spawn(command, args, { cwd, stdio: "inherit", windowsHide: true, env: { ...process.env, ...extra } });
    children.push(child);
    child.once("error", error => { console.error(error.message); stop(1); });
    child.once("exit", code => { if (!stopping) stop(code ?? 1); });
}
function stop(code) {
    if (stopping) return;
    stopping = true;
    storage.close();
    for (const child of children) child.kill();
    process.exitCode = code;
}
function dll(name) {
    return resolve(output, "bin", "Tonni." + name, "debug", "Tonni." + name + ".dll");
}
process.on("SIGINT", () => stop(0));
process.on("SIGTERM", () => stop(0));
const objects = new Map();
const diagnosticReads = new Set();
const storage = http.createServer(async (request, response) => {
    if (request.method === "PUT") {
        const chunks = [];
        for await (const chunk of request) chunks.push(chunk);
        objects.set(request.url, Buffer.concat(chunks));
        response.writeHead(200, { ETag: '"fixture"' }).end();
    } else if (request.method === "GET" && objects.has(request.url)) {
        const distort = process.env.TONNI_QA_INTEGRATION_TRANSIENT === "1" && request.url.includes("/diagnosticos/") && !diagnosticReads.has(request.url);
        if (distort) diagnosticReads.add(request.url);
        const bytes = distort ? Buffer.from("Retorno sintético inválido") : objects.get(request.url);
        response.writeHead(200, { "Content-Length": bytes.length }).end(bytes);
    } else if (request.method === "DELETE") {
        objects.delete(request.url);
        response.writeHead(204).end();
    } else response.writeHead(404).end();
});
storage.listen(5999, "127.0.0.1");
run("node", ["infra/proxy.mjs"], { TONNI_HTTP_PORT: String(publicPort), TONNI_UPSTREAM_BASE: String(upstream) });
run("dotnet", [dll("Web")], { ASPNETCORE_ENVIRONMENT: "Development", ASPNETCORE_URLS: "http://127.0.0.1:" + upstream,
    Tonni__Product:"", Logging__LogLevel__Default:"Warning" }, resolve("src/Tonni.Web"));
for (const [index, p] of slugs.entries()) {
    const config = {
        ASPNETCORE_ENVIRONMENT: "Development",
        DOTNET_ENVIRONMENT: "Development",
        Logging__LogLevel__Default: "Warning",
        ASPNETCORE_URLS: "http://127.0.0.1:" + (upstream + index + 1),
        Tonni__Product: p,
        Tonni__TwoFactorEnabled: String(process.env.TONNI_QA_TWO_FACTOR === "true"),
        Tonni__Database: webDatabases[p] ?? database,
        Tonni__WorkerDatabase: workerDatabases[p] ?? database,
        Tonni__PublicOrigin: "http://localhost:" + publicPort,
        Tonni__KeyDirectory: resolve(".tonni-local/qa-auth-keys", physical, p),
        Tonni__S3Endpoint: "http://127.0.0.1:5999",
        Tonni__S3AccessKey: "qa",
        Tonni__S3SecretKey: "qa",
        Tonni__Smtp__PickupDirectory: resolve(ext, p)
    };
    run("dotnet", [dll("Web")], config, resolve("src/Tonni.Web"));
    run("dotnet", [dll("Worker")], config);
}
