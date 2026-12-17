// Ensaio autocontido do worker. A instância de testes existente é somente fonte de leitura.
// Os dois servidores de destino usam diretórios novos, contas aleatórias e portas locais efêmeras.
import assert from "node:assert/strict";
import { randomBytes, createHash } from "node:crypto";
import { once } from "node:events";
import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { join, resolve, basename } from "node:path";
import { mkdir, mkdtemp, readFile, readdir, realpath, writeFile } from "node:fs/promises";
import { setTimeout as sleep } from "node:timers/promises";
import { expansionProducts as products } from "../infra/products.mjs";

const env=process.env;
const work=await realpath(env.TONNI_TEST_WORK);
const expected=await realpath(env.TONNI_TEST_MYSQL_DATA);
const keys=await realpath(env.TONNI_TEST_KEY_SOURCE);
const worker=await realpath(join(env.TONNI_BUILD_ARTIFACTS,"bin","Tonni.Worker","debug","Tonni.Worker.dll"));
const bin=env.TONNI_TEST_MYSQL_BIN||"C:/Program Files/MySQL/MySQL Server 8.0/bin";
const sourcePort=Number(env.TONNI_TEST_MYSQL_PORT);
assert.ok(Number.isInteger(sourcePort) && sourcePort>1024 && sourcePort<=65535);
assert.equal(basename(expected),"mysql-data");
assert.equal(basename(keys),"http-keys");
const temp=await mkdtemp(join(work,"recuperacao-"));
const sha=bytes=>createHash("sha256").update(bytes).digest("hex").toUpperCase();
const hash=async path=>sha(await readFile(path));
const source="tonni_core_expansao",target="tonni_core";
const clientArgs=port=>["--no-defaults","--protocol=tcp","--host=127.0.0.1","--user=root","--port="+port];
const mysql=join(bin,"mysql.exe"), server=join(bin,"mysqld.exe");
const secret=()=>randomBytes(24).toString("hex");
const launch=(exe,args,extra={})=>spawn(exe,args,{cwd:temp,windowsHide:true,
    env:{...env,TMP:temp,TEMP:temp,MYSQL_PWD:"",...extra},stdio:["pipe","pipe","pipe"]});
async function invoke(exe,args,extra={},input) {
    const child=launch(exe,args,extra);
    let output="",errors="";
    child.stdout.on("data",b=>output+=b.toString());
    child.stderr.on("data",b=>errors+=b.toString());
    const closed=once(child,"close");
    child.stdin.on("error",()=>{});
    child.stdin.end(input);
    const [code]=await closed;
    if (code!==0) {
        const diagnostic=errors.split(/\r?\n/).filter(l=>!/(password|secret|insert into|identified by|values \(|@localhost)/i.test(l));
        throw Error(basename(exe)+" falhou ("+code+") "+diagnostic.join(" ").slice(0,350));
    }
    return output.trim();
}
const sql=(port,password,statement,db)=>invoke(mysql,[...clientArgs(port),"--default-character-set=utf8mb4",
    "--batch","--raw","--skip-column-names",...(db?[db]:[])],{MYSQL_PWD:password},statement);
const location=async(port,password)=>realpath(await sql(port,password,"SELECT @@datadir;"));
assert.equal(await location(sourcePort,""),expected,"Base de teste inesperada");
const versions=products.map(slug=>slug+"\t15").sort();
const versionQuery="SELECT segment,version FROM tonni_schema ORDER BY segment";
const rows=s=>s.split(/\r?\n/).filter(Boolean).sort();
assert.deepEqual(rows(await sql(sourcePort,"",versionQuery,source)),versions);
for (const slug of products) assert.ok((await readdir(join(keys,slug))).some(f=>/^key-.*\.xml$/i.test(f)));
const snapshot=join(temp,"dados.sql");
const previous=join(temp,"anterior.sql");
const omit=products.flatMap(slug=>["registro","evento","anexo"].map(suffix=>"--ignore-table="+source+"."+slug+"_modulo_"+suffix));
async function dump(file,options=[]) {
    await invoke(join(bin,"mysqldump.exe"),[...clientArgs(sourcePort),"--single-transaction","--skip-lock-tables",
        "--skip-add-drop-table","--skip-add-locks","--skip-triggers","--no-tablespaces","--hex-blob",
        "--set-gtid-purged=OFF","--default-character-set=utf8mb4","--result-file="+file,...options,source]);
}
await dump(snapshot);
await dump(previous,["--no-data",...omit]);
console.log("Cópia consistente da base fictícia em loopback e estrutura anterior simulada sem as 21 tabelas de operação.");
async function isolated(label,script,task) {
    const folder=join(temp,label);
    await mkdir(folder);
    const data=join(folder,"mysql");
    const password=secret();
    const init=join(folder,"inicio.sql");
    await writeFile(init,"ALTER USER 'root'@'localhost' IDENTIFIED BY '"+password+"';\n",{flag:"wx"});
    const log=join(folder,"mysql.log");
    const flags=["--no-defaults","--datadir="+data,"--tmpdir="+folder,"--bind-address=127.0.0.1",
        "--mysqlx=OFF","--skip-log-bin","--log-error="+log,"--innodb-buffer-pool-size=64M","--max-connections=25"];
    await invoke(server,[...flags,"--initialize-insecure"]);
    const probe=createServer();
    probe.listen(0,"127.0.0.1");
    await once(probe,"listening");
    const port=probe.address().port;
    await new Promise(done=>probe.close(done));
    assert.notEqual(port,sourcePort);
    const child=launch(server,[...flags,"--port="+port,"--init-file="+init,"--pid-file="+join(folder,"mysql.pid")]);
    const exited=once(child,"close");
    let online=false;
    try {
        for (let i=0;i<150;i++) {
            if (child.exitCode!==null) throw Error("O servidor temporário encerrou durante a inicialização.");
            if ((await readFile(log,"utf8")).includes("ready for connections")) { online=true; break; }
            await sleep(1000);
        }
        assert.ok(online,"Instância de recuperação sem resposta.");
        assert.equal(await location(port,password),await realpath(data));
        const connection="Server=127.0.0.1;Port="+port+";User ID=root;Password="+password+";Database="+target+";Pooling=false;";
        const query=statement=>sql(port,password,statement,target);
        await sql(port,password,"CREATE DATABASE tonni_core CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;");
        const bytes=await readFile(script);
        assert.ok(!/^(?:USE |DROP DATABASE|CREATE DATABASE)/mi.test(bytes.toString("utf8")));
        await query(bytes);
        await task({folder,connection,query});
    } finally {
        if (child.exitCode===null && online) {
            try { await invoke(join(bin,"mysqladmin.exe"),[...clientArgs(port),"shutdown"],{MYSQL_PWD:password}); }
            catch { if (child.exitCode===null) child.kill(); }
        } else if (child.exitCode===null) child.kill();
        const [code]=await exited;
        assert.equal(code,0,"Confira o encerramento de "+label);
    }
}

// Apenas as respostas utilizadas pelo ObjectArchive. Os objetos vivem em memória e são fictícios.
const incoming=new Map(), restored=new Map();
for (const slug of products) incoming.set("tonni-"+slug+"/provas/"+slug+".bin",Buffer.concat([Buffer.from(slug),randomBytes(67)]));
let run="origem";
const storage=createServer(async(req,res)=>{
    const url=new URL(req.url,"http://127.0.0.1");
    const [bucket,...parts]=url.pathname.slice(1).split("/");
    const objects=run==="origem"?incoming:restored;
    const key=parts.join("/");
    const address=bucket+"/"+key;
    if (!["origem","destino"].includes(run) || !products.some(p=>bucket==="tonni-"+p)) { res.writeHead(404); res.end(); return; }
    if (req.method==="GET" && !key && url.searchParams.has("list-type")) {
        const entries=[...objects.keys()].filter(k=>k.startsWith(bucket+"/"));
        const content=entries.map(k=>"<Contents><Key>"+k.slice(bucket.length+1)+"</Key><Size>"+objects.get(k).length+"</Size></Contents>").join("");
        res.writeHead(200,{"content-type":"application/xml"});
        res.end('<?xml version="1.0" encoding="UTF-8"?><ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/"><Name>'+
            bucket+"</Name><IsTruncated>false</IsTruncated><KeyCount>"+entries.length+"</KeyCount>"+content+"</ListBucketResult>");
    } else if(req.method==="GET" && objects.has(address)) {
        res.writeHead(200,{"content-type":"application/octet-stream","content-length":objects.get(address).length});
        res.end(objects.get(address));
    } else if(req.method==="PUT" && run==="destino" && incoming.has(address) && !objects.has(address)) {
        const chunks=[];
        for await (const chunk of req) chunks.push(chunk);
        objects.set(address,Buffer.concat(chunks));
        res.writeHead(200);res.end();
    } else {res.writeHead(404);res.end();}
});
storage.listen(0,"127.0.0.1");
await once(storage,"listening");
const baseUrl="http://127.0.0.1:"+storage.address().port+"/";
const image=await hash(worker);
const manifest=slug=>join(temp,"backup-"+slug,"segmento.json");
const results={origem:"Cópia local de homologação",versaoAnteriorSimulada:14,versaoFinal:15,
    workerSha256:image,armazenamento:"Simulador HTTP local compatível com as operações do teste",produtos:[]};
async function runCommand(action,ctx,slug) {
    const restore=action==="restore";
    run=restore?"destino":"origem";
    const command=await invoke("dotnet",[worker,"--segment-"+action],{
        TONNI_PRODUCT:slug,TONNI_ARCHIVE_DATABASE:ctx.connection,TONNI_ARCHIVE_DIRECTORY:join(temp,"backup-"+slug),
        TONNI_ARCHIVE_IMAGE:image,TONNI_KEY_DIRECTORY:restore?join(ctx.folder,"keys",slug):join(keys,slug),
        TONNI_ARCHIVE_S3_ENDPOINT:baseUrl,TONNI_ARCHIVE_S3_BUCKET:"tonni-"+slug,TONNI_ARCHIVE_S3_KEY:secret(),
        TONNI_ARCHIVE_S3_SECRET:secret(),AWS_EC2_METADATA_DISABLED:"true"
    });
    console.log(command.split(/\r?\n/).at(-1).split(" Imagem:")[0]);
    return command;
}
async function status(ctx) {
    const list=rows(await ctx.query("SHOW TABLES;"));
    assert.ok(list.every(t=>/^[a-z0-9_]+$/i.test(t)));
    const checksum=rows(await ctx.query("CHECKSUM TABLE "+list.join(",")+" EXTENDED;"));
    assert.equal(checksum.length,list.length);
    assert.ok(checksum.every(s=>/\t\d+$/.test(s)));
    return {versions:rows(await ctx.query(versionQuery)),list,checksum};
}
let before;
try {
    await isolated("copia",snapshot,async ctx=>{
        before=await status(ctx);
        assert.deepEqual(before.versions,versions);
        results.tabelas=before.list.length;
        for(const slug of products) {
            await runCommand("backup",ctx,slug);
            const m=JSON.parse(await readFile(manifest(slug),"utf8"));
            assert.equal(m.Product,slug);
            assert.equal(m.Schema,15);
            const check=await runCommand("rehearse",ctx,slug);
            assert.ok(check.includes("Ensaio em tabelas temporárias de "+slug));
            const foreignKeys=Number(check.match(/e (\d+) chaves estrangeiras/)?.[1]);
            assert.ok(foreignKeys>0);
            const attachment=m.Tables.find(t=>t.Name===slug+"_modulo_anexo");
            results.produtos.push({modulo:slug,tabelas:m.Tables.length,linhas:m.Tables.reduce((v,t)=>v+t.Rows,0),
                anexos:attachment.Rows,objetos:1,chaves:m.Keys.length,referencias:foreignKeys,
                manifestoSha256:await hash(manifest(slug))});
        }
        assert.deepEqual(await status(ctx),before);
    });
    await isolated("destino",previous,async ctx=>{
        await ctx.query("INSERT INTO tonni_schema(segment,version) VALUES "+products.map(slug=>"('"+slug+"',14)").join(",")+";");
        const initial=await status(ctx);
        assert.equal(initial.list.length,before.list.length-omit.length);
        assert.deepEqual(initial.versions,products.map(s=>s+"\t14").sort());
        async function migrate() {
            await invoke("dotnet",[worker,"--mysql-prepare"],{TONNI_LOCAL_MYSQL:ctx.connection,
                TONNI_LOCAL_DATABASE:target,TONNI_LOCAL_DIR:ctx.folder,TONNI_EXPANSION_MODE:"homologacao",
                TONNI_LOCAL_PRODUCTS:products.join(",")});
        }
        await migrate();
        const applied=await status(ctx);
        assert.deepEqual(applied.versions,versions);
        assert.deepEqual(applied.list,before.list);
        console.log("Migração simulada da versão 14 para 15 nas sete bases de tabelas.");
        for(const slug of products) {
            const command=await runCommand("restore",ctx,slug);
            assert.ok(command.includes("Restauração de "+slug));
            const address="tonni-"+slug+"/provas/"+slug+".bin";
            assert.deepEqual(restored.get(address),incoming.get(address));
            const names=await readdir(join(ctx.folder,"keys",slug));
            assert.equal(names.length,results.produtos.find(r=>r.modulo===slug).chaves);
            for (const name of names) assert.equal(await hash(join(ctx.folder,"keys",slug,name)),await hash(join(keys,slug,name)));
        }
        assert.deepEqual(await status(ctx),before);
        await migrate();
        assert.deepEqual(await status(ctx),before);
        results.reaplicacao=true;
        results.checksumSha256=sha(before.checksum.join("\n"));
        assert.ok(results.produtos.some(p=>p.anexos>0));
    });
    await writeFile(join(work,"recuperacao.json"),JSON.stringify(results,null,2)+"\n");
    console.log("Recuperação local · "+results.tabelas+" tabelas conferidas antes e depois da reaplicação e sete objetos restaurados.");
} finally {
    storage.closeAllConnections();
    storage.close();
}
