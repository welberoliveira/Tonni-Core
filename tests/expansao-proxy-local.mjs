import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { fork, spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtemp, readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { createServer as createHttpServer } from "node:http";
import { join } from "node:path";
import { finished } from "node:stream/promises";
import { fileURLToPath } from "node:url";
import { setTimeout as delay } from "node:timers/promises";
import { originalProducts, expansionProducts } from "../infra/products.mjs";

const { TONNI_TEST_WORK: work, TONNI_TEST_CONNECTIONS: source, TONNI_BUILD_ARTIFACTS: build } = process.env;
assert.ok(work && source && build, "Informe as pastas de testes, conexões e compilação.");
const joint = process.argv.includes("--conjunto");
const auxiliaryServices = process.argv.includes("--servicos-locais");
const observationSeconds = Number(process.env.TONNI_TEST_OBSERVACAO_SEGUNDOS ?? 0);
assert.ok(Number.isInteger(observationSeconds) && observationSeconds >= 0 && observationSeconds <= 1800,
    "Informe uma duração de observação entre 0 e 1800 segundos.");
const requested = option => joint || process.argv.includes(option);
if (requested("--midia")) {
    assert.match(process.env.Tonni__Media__Endpoint || "", /^ws:\/\/(?:127\.0\.0\.1|localhost):\d+\/?$/,
        "Use um servidor LiveKit no computador de teste.");
}
const root = fileURLToPath(new URL("../", import.meta.url));
const all = [...originalProducts, ...expansionProducts];
const connections = JSON.parse((await readFile(source, "utf8")).replace(/^\uFEFF/, ""));
for (const slug of all) {
    for (const key of ["App", "Worker"]) {
        const value = connections[slug]?.[key] || "";
        const servers = [...value.matchAll(/(?:^|;)\s*(?:server|host|data source|address|addr|network address)\s*=\s*([^;]+)/gi)];
        assert.ok(servers.length === 1 && /^(127\.0\.0\.1|localhost)$/i.test(servers[0][1].trim()),
            "A conexão de " + slug + " deve apontar para a base fictícia local.");
    }
}
const local = await mkdtemp(join(work, "proxy-conjunto-"));
await writeFile(join(local, "mysql-connections.json"), JSON.stringify(connections), { mode: 0o600 });
const port = Number(process.env.TONNI_HTTP_PORT || 53635);
const upstream = Number(process.env.TONNI_UPSTREAM_BASE || 53640);
const origin = "http://127.0.0.1:" + port;
if (requested("--recarga")) {
    const device = JSON.parse(await readFile(join(work,"recarga-dispositivo.json"),"utf8"));
    for (const key of ["Company","Branch","Connector"]) {
        const value = device[key.toLowerCase()];
        assert.match(value,/^[a-f0-9-]{36}$/i);
        process.env["Tonni__Ocpp__Stations__qa__" + key] = value;
    }
    process.env.Tonni__Ocpp__Stations__qa__Port = "1";
    process.env.Tonni__Ocpp__Stations__qa__Secret = randomUUID();
}

async function portsFree(count) {
    for (const number of [port, ...Array.from({ length: count + 1 }, (_, i) => upstream + i)]) {
        const server = createServer();
        server.listen(number, "127.0.0.1");
        await once(server, "listening");
        await new Promise(resolve => server.close(resolve));
    }
}

async function browser(args) {
    const child = spawn(process.execPath, args, {
        cwd: root, stdio: "inherit", windowsHide: true,
        env: { ...process.env, TONNI_TEST_VIDEO_ORIGIN: origin, TONNI_BROWSER_ORIGIN: origin,
            ...(auxiliaryServices ? {TONNI_ACTIVATION_TEST_ORIGIN: origin} : {}),
            ...(joint ? { TONNI_TEST_INVOICE_FIXTURES: "1" } : {}),
            TONNI_BROWSER_PROFILE_ROOT: work, TONNI_BROWSER_OUTPUT: work, TONNI_TEST_SENDER_DIR: local }
    });
    const [code] = await once(child, "close");
    assert.equal(code, 0, "Erro de navegador em " + args[0]);
}

async function observe(products, workerIds, get, signal) {
    const until = Date.now() + observationSeconds * 1000;
    let samples = 0;
    while (!signal.aborted) {
        await Promise.all(products.map(async slug => {
            process.kill(workerIds[slug], 0);
            const response = await get("/" + slug + "/saude");
            await response.arrayBuffer();
            assert.equal(response.status, 200, "Observação de " + slug);
        }));
        samples++;
        const remaining = until - Date.now();
        if (remaining <= 0) break;
        await delay(Math.min(remaining, 30_000), undefined, { signal });
    }
    return samples;
}

async function check(enabled) {
    const label = enabled ? "conjunto" : "reversao";
    const products = enabled ? all : originalProducts;
    await portsFree(products.length);
    const trial=enabled && requested("--avaliacao");
    const launchArguments = ["--no-build", "--teste-conjunto", "--somente-executar"];
    if (auxiliaryServices) launchArguments.push("--smtp-local");
    const child = fork(join(root, "infra", "start-local.mjs"), launchArguments, {
        cwd: root, silent: true, windowsHide: true,
        env: { ...process.env, TONNI_LOCAL_DIR: local, TONNI_HTTP_PORT: String(port),
            ...(trial ? {Tonni__Avaliacao__Habilitada:"true",
                Tonni__Planos__contabilidade__0__Until:"10",Tonni__Planos__contabilidade__0__Essential:"15",Tonni__Planos__contabilidade__0__Complete:"25",
                Tonni__Planos__contabilidade__1__Until:"1000000",Tonni__Planos__contabilidade__1__Essential:"10",Tonni__Planos__contabilidade__1__Complete:"20",
                Tonni__Planos__oticas__0__Until:"1",Tonni__Planos__oticas__0__Essential:"79",Tonni__Planos__oticas__0__Complete:"129"} : {}),
            TONNI_UPSTREAM_BASE: String(upstream), TONNI_EXPANSION_MODE: enabled ? "homologacao" : "" }
    });
    // On Windows an explicit IPC disconnect can suppress the aggregate "close" event.
    const exit = once(child, "exit");
    const drained = Promise.all([finished(child.stdout), finished(child.stderr)]);
    let log = "";
    const collect = chunk => { log += chunk.toString(); };
    child.stdout.on("data", collect);
    child.stderr.on("data", collect);
    const status = { catalogo: [], workers: [], rotas: [] };
    const observation = new AbortController();
    let observed;
    try {
        const signal = AbortSignal.timeout(420_000);
        const ready = await Promise.race([
            once(child, "message", { signal }).then(([info]) => info),
            exit.then(() => { throw Error("O proxy encerrou antes de iniciar. Consulte " + label + ".log"); })
        ]);
        assert.ok(ready.ready);
        const get = path => fetch(origin + path, { redirect: "manual", signal: AbortSignal.timeout(30_000) });
        const home = await get("/");
        assert.equal(home.status, 200);
        status.catalogo = [...(await home.text()).matchAll(/class="product-card" href="\/([^/"]+)\//g)].map(match => match[1]);
        assert.deepEqual([...status.catalogo].sort(), [...products].sort());
        if (enabled && observationSeconds) {
            observed = observe(products, ready.workerIds, get, observation.signal)
                .then(samples => ({ samples }), error => ({ error }));
        }
        if (trial) await browser(["tests/browser.mjs","--avaliacao"]);
        if (enabled && auxiliaryServices) await browser(["tests/local-activation-services.mjs"]);
        if (enabled && requested("--midia")) await browser(["tests/expansao-midia-local.mjs"]);
        if (enabled && requested("--contabilidade")) await browser(["tests/browser.mjs", "--contabilidade"]);
        if (enabled && requested("--frota")) await browser(["tests/browser.mjs", "--frota"]);
        if (enabled && requested("--recarga")) await browser(["tests/browser.mjs", "--recarga"]);
        if (enabled && requested("--agenda-juridica")) await browser(["tests/browser.mjs", "--agenda-juridica"]);
        if (enabled && requested("--remetente")) await browser(["tests/browser.mjs", "--remetente"]);
        if (enabled && requested("--conferencia-cega")) await browser(["tests/browser.mjs", "--conferencia-cega"]);
        if (enabled && requested("--ondas")) await browser(["tests/browser.mjs", "--ondas", "--limites"]);
        if (enabled && (requested("--editais") || process.env.TONNI_TEST_SCAN_ALL==="1"))
            await browser(["tests/browser.mjs","--editais"]);
        if (enabled && (requested("--oticas") || process.env.TONNI_TEST_OPTICAL_CRUD==="1"))
            await browser(["tests/browser.mjs","--oticas"]);
        for (const slug of all) {
            const expected = products.includes(slug) ? 200 : 404;
            const row = { modulo: slug };
            for (const route of ["saude", "login"]) {
                const result = await get("/" + slug + "/" + route);
                row[route] = result.status;
                assert.equal(result.status, expected, slug + "/" + route);
                await result.text();
            }
            status.rotas.push(row);
        }
        assert.deepEqual(Object.keys(ready.workerIds).sort(), [...products].sort());
        assert.equal(new Set(Object.values(ready.workerIds)).size, products.length);
        for (const [slug, pid] of Object.entries(ready.workerIds)) {
            assert.ok(Number.isInteger(pid) && pid > 0);
            process.kill(pid, 0); // Sinal zero confere se o processo continua ativo.
            status.workers.push(slug);
        }
        if (observed) {
            const { samples, error } = await observed;
            if (error) throw error;
            status.observacao = { segundos: observationSeconds, amostras: samples };
            console.log(`Observação · ${samples} amostras dos ${products.length} módulos durante ${observationSeconds} segundos.`);
        }
    } finally {
        observation.abort();
        if (child.connected) child.disconnect();
        const [code] = await exit;
        await drained;
        await writeFile(join(work, label + ".log"), log);
        assert.equal(code, 0, "O processo do proxy deve encerrar normalmente.");
        await portsFree(products.length);
    }
    assert.ok(!/^fail:|^crit:|Unhandled exception|Unknown column|Fila .*indispon|terminou com código/im.test(log),
        "Falha no registro de " + label);
    await writeFile(join(work, label + ".json"), JSON.stringify(status, null, 2) + "\n");
    console.log(label + " · " + status.catalogo.length + " entradas, " + status.workers.length +
        " workers, rotas ativas e desativadas verificadas e portas liberadas.");
}

// O navegador publica somente o TXT fictício desta execução, em uma pasta isolada.
let resolver, research;
try {
    if(requested("--agenda-juridica") && process.env.TONNI_TEST_RESEARCH==="1"){
        const secret=randomUUID();
        research=createHttpServer(async(request,response)=>{
            const reject=()=>{response.writeHead(400);response.end();};
            try{
                if(request.method!=="POST" || request.url!=="/pesquisa" || request.headers.authorization!=="Bearer "+secret)return reject();
                let body="";
                for await(const chunk of request){body+=chunk;if(body.length>1024)return reject();}
                const {requestId,type,term,state}=JSON.parse(body);
                if(!/^[a-f0-9-]{36}$/.test(requestId) || state!=null)return reject();
                const hit={number:"DEMO-01",court:"Tribunal de teste",relationship:"Homônimo de teste"};
                const result=type==="nome" && term==="Fonte fictícia" ? {cases:[hit,hit]} :
                    type==="veiculos" && term==="52998224725" ? {vehicles:[{plate:"QAT1C23",model:"Modelo simulado"}]} : null;
                if(!result)return reject();
                response.writeHead(200,{"Content-Type":"application/json"});
                response.end(JSON.stringify({requestId,reference:"SIMULADO-01",...result}));
            }catch{reject();}
        });
        research.listen(0,"127.0.0.1");
        await once(research,"listening");
        process.env.Tonni__Advocacia__Consultas__Local__Url="http://127.0.0.1:"+research.address().port+"/pesquisa";
        process.env.Tonni__Advocacia__Consultas__Local__Token=secret;
        process.env.Tonni__Advocacia__Consultas__Local__Nome="Fonte simulada";
    }
    if (requested("--remetente")) {
        resolver = createHttpServer(async (request, response) => {
            const url = new URL(request.url, "http://127.0.0.1");
            const name = url.searchParams.get("name");
            let proof;
            try { proof = JSON.parse(await readFile(join(local, "dns.json"), "utf8")); } catch {}
            const matches = url.searchParams.get("type") === "TXT" && name === proof?.name &&
                /^_tonni\.[a-z0-9-]+\.test$/.test(name);
            response.writeHead(200,{"Content-Type":"application/dns-json"});
            response.end(JSON.stringify(matches ? {Status:0,Answer:[{name:name+".",type:16,data:'"'+proof.value+'"'}]} : {Status:3}));
        });
        resolver.listen(0,"127.0.0.1");
        await once(resolver,"listening");
        process.env.Tonni__Sender__Resolver = "http://127.0.0.1:"+resolver.address().port+"/dns-query";
        process.env.Tonni__Sender__Enabled = "true";
    }
    await check(true);
    await check(false);
} finally {
    resolver?.close();
    research?.close();
}
