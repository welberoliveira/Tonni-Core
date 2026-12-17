import { spawn } from "node:child_process";
import { mkdir, readFile, access } from "node:fs/promises";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import {products} from "./products.mjs";

const workspace = fileURLToPath(new URL("../", import.meta.url));
const root = resolve(process.env.TONNI_LOCAL_DIR || resolve(workspace, ".tonni-local"));
const webRoot = resolve(workspace, "src", "Tonni.Web");
const workerRoot = resolve(workspace, "src", "Tonni.Worker");
const artifacts = process.env.TONNI_BUILD_ARTIFACTS;
const assembly = (path, name) => artifacts ? resolve(artifacts, "bin", name, "debug", name + ".dll")
    : resolve(path, "bin", "Debug", "net10.0", name + ".dll");
const port = Number(process.env.TONNI_HTTP_PORT || 5100);
const upstream = Number(process.env.TONNI_UPSTREAM_BASE || 5110);
const origin = "http://localhost:" + port;
const expansion = process.env.TONNI_EXPANSION_MODE || "";
const runOnly = process.argv.includes("--somente-executar");
const localSmtp = process.argv.includes("--smtp-local");
const workers = [];
const supervised = process.connected && process.argv.includes("--teste-conjunto");
const connections = resolve(root, "mysql-connections.json");
const serviceEnvironment = { ...process.env };
for (const name of ["TONNI_LOCAL_MYSQL", "TONNI_MIGRATION_DATABASE",
    "TONNI_DEMO_ADMIN_PASSWORD", "TONNI_DEMO_TEAM_PASSWORD"])
    delete serviceEnvironment[name];
const delay = time => new Promise(resolve => setTimeout(resolve, time));
async function ready(url, deadline = Date.now() + 180_000) {
    while (!stopping && Date.now() < deadline) {
        // Cold product health checks also open a MySQL connection. Avoid aborting the TLS handshake at 5s.
        const remaining = Math.max(1, deadline - Date.now());
        try {
            const response = await fetch(url, { signal: AbortSignal.timeout(Math.min(30_000, remaining)) });
            await response.text();
            if (response.ok) return;
        } catch {}
        await delay(1000);
    }
    throw Error("Serviço indisponível em " + url);
}
function step(command, args) {
    return new Promise((resolve, reject) => {
        const process = spawn(command, args, { cwd:workspace, stdio:"inherit", windowsHide:true });
        process.once("error", reject);
        process.once("exit", code => code === 0 ? resolve() : reject(Error(command + " retornou " + code)));
    });
}
function launch(command, args, cwd, env, name) {
    const child = spawn(command, args, { cwd, env: { ...serviceEnvironment, ...env }, stdio:"inherit", windowsHide:true });
    workers.push(child);
    child.once("error", error => { console.error(name, error); stop(1); });
    child.once("exit", code => { if (!stopping) { console.error(name + " terminou com código " + code); stop(1); } });
    return child;
}
async function readConnections() {
    const content = await readFile(connections, "utf8");
    let settings;
    try {
        settings = JSON.parse(content);
    } catch (error) {
        if (!(error instanceof SyntaxError)) throw error;
        throw Error("O arquivo de conexões MySQL não contém um JSON válido.");
    }
    for (const slug of products) {
        const pair = settings?.[slug];
        if (![pair?.App, pair?.Worker].every(value => typeof value === "string" && value.trim()))
            throw Error("Configure as conexões da web e do worker de " + slug + ".");
    }
    return settings;
}
let stopping = false;
function stop(code = 0) {
    if (stopping) return;
    stopping = true;
    for (const child of workers) child.kill();
    if (supervised && process.connected) process.disconnect();
    process.exitCode = code;
}
process.on("SIGINT", () => stop());
process.on("SIGTERM", () => stop());
if (supervised) process.once("disconnect", () => stop());
try {
    if (runOnly && ["--infra-only", "--provision", "--migrate"].some(option => process.argv.includes(option)))
        throw Error("--somente-executar exige conexões preparadas e não pode ser usado para provisionar ou migrar.");
    const provisioned = await access(connections).then(()=>true,()=>false);
    if ((runOnly || supervised) && !provisioned) throw Error("Prepare as conexões MySQL antes da inicialização.");
    let settings;
    if (runOnly) settings = await readConnections();
    await mkdir(root, { recursive:true });
    if (process.argv.includes("--com-docker")) {
        await step("docker", ["--context","desktop-linux","compose","-p","tonni-local","-f","infra/compose.yaml","up","-d"]);
    }
    if (!process.argv.includes("--no-build"))
        await step("dotnet", ["build","Tonni.sln","--tl:off",...(artifacts ? ["--artifacts-path",artifacts] : [])]);
    if (!provisioned || process.argv.includes("--provision"))
        await step("dotnet", [assembly(workerRoot,"Tonni.Worker"),"--local-provision"]);
    else if (process.argv.includes("--infra-only") || process.argv.includes("--migrate"))
        await step("dotnet", [assembly(workerRoot,"Tonni.Worker"),"--mysql-prepare"]);
    if (!process.argv.includes("--infra-only")) {
        settings ??= await readConnections();
        launch("dotnet",[assembly(webRoot,"Tonni.Web")],webRoot,{ ASPNETCORE_ENVIRONMENT:"Development",
            ASPNETCORE_URLS:"http://127.0.0.1:" + upstream, Tonni__Product:"", Tonni__ExpansionMode:expansion },"catálogo");
        await ready("http://127.0.0.1:" + upstream + "/saude");
        const workerIds = {};
        products.forEach((slug,index) => {
            const config = {
                Logging__LogLevel__Microsoft:"Warning",
                DOTNET_ENVIRONMENT:"Development",
                ASPNETCORE_ENVIRONMENT:"Development", ASPNETCORE_URLS:"http://127.0.0.1:"+(upstream+1+index),
                Tonni__Product:slug, Tonni__ExpansionMode:expansion, Tonni__PublicOrigin:origin, Tonni__KeyDirectory:resolve(root,"keys",slug),
                Tonni__Database:settings[slug].App, Tonni__WorkerDatabase:settings[slug].Worker,
                Tonni__S3Endpoint:"http://127.0.0.1:58333", Tonni__S3AccessKey:"tonni-local", Tonni__S3SecretKey:"tonni-local-object-storage-only",
                Tonni__Smtp__Host:"127.0.0.1", Tonni__Smtp__Port:"51025",
                Tonni__Smtp__PickupDirectory:localSmtp ? "" : resolve(root,"email",slug),
                ...(localSmtp ? {Tonni__Smtp__From:"noreply@tonni.test", Tonni__Smtp__Ssl:"false",
                    Tonni__Smtp__User:"", Tonni__Smtp__Password:""} : {})
            };
            launch("dotnet",[assembly(webRoot,"Tonni.Web")],webRoot,config,slug);
            workerIds[slug] = launch("dotnet",[assembly(workerRoot,"Tonni.Worker")],workerRoot,config,slug+" worker").pid;
        });
        if (!runOnly) {
            launch("node",["infra/proxy.mjs"],workspace,{},"proxy");
            await ready(origin + "/saude");
        }
        const deadline = Date.now() + 180_000;
        for (let i = 0; i < products.length; i += 4) {
            await Promise.all(products.slice(i, i + 4).map((slug, offset) => {
                const base = runOnly ? "http://127.0.0.1:" + (upstream + i + offset + 1) : origin;
                return ready(base + "/" + slug + "/saude", deadline);
            }));
        }
        if (runOnly && !stopping) {
            launch("node",["infra/proxy.mjs"],workspace,{},"proxy");
            await ready(origin + "/saude");
        }
        if (stopping) throw Error("A inicialização foi interrompida.");
        console.log("Tonni disponível em " + origin);
        if (supervised && process.connected) process.send({ ready: true, workerIds });
    }
} catch (error) {
    console.error(error.message);
    stop(1);
}
