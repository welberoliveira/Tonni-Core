import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { access, mkdtemp, readFile, writeFile } from "node:fs/promises";
import { isAbsolute, join } from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";
import { originalProducts } from "../infra/products.mjs";

const workspace = fileURLToPath(new URL("../", import.meta.url));
const work = process.env.TONNI_TEST_WORK;
assert.ok(work && isAbsolute(work), "Informe TONNI_TEST_WORK com uma pasta absoluta para o teste.");

function start(directory, options = []) {
    return spawnSync(process.execPath, ["infra/start-local.mjs", "--no-build", "--somente-executar", ...options], {
        cwd: workspace,
        env: { ...process.env, TONNI_LOCAL_DIR: directory, TONNI_EXPANSION_MODE: "homologacao" },
        encoding: "utf8",
        timeout: 10_000
    });
}

test("a subida protegida recusa comandos de provisionamento", async () => {
    const directory = await mkdtemp(join(work, "inicio-conflito-"));
    for (const option of ["--provision", "--migrate", "--infra-only"]) {
        const result = start(directory, [option]);
        assert.equal(result.status, 1);
        assert.match(result.stderr, /não pode ser usado para provisionar ou migrar/);
    }
    await assert.rejects(access(join(directory, "mysql-connections.json")), { code: "ENOENT" });
});

test("a subida protegida exige um arquivo de conexões antes de criar diretórios", async () => {
    const directory = await mkdtemp(join(work, "inicio-ausente-"));
    const missing = join(directory, "instancia");
    const result = start(missing);
    assert.equal(result.status, 1);
    assert.match(result.stderr, /Prepare as conexões MySQL/);
    await assert.rejects(access(missing), { code: "ENOENT" });
});

test("o catálogo completo exige as duas conexões de cada módulo antes de iniciar", async () => {
    const directory = await mkdtemp(join(work, "inicio-incompleto-"));
    const file = join(directory, "mysql-connections.json");
    const contents = JSON.stringify(Object.fromEntries(originalProducts.map(slug => [slug, {
        App: "conexao-ficticia",
        Worker: "conexao-ficticia"
    }])));
    await writeFile(file, contents);
    const result = start(directory);
    assert.equal(result.status, 1);
    assert.match(result.stderr, /conexões da web e do worker de editais/);
    assert.doesNotMatch(result.stderr, /conexao-ficticia/);
    assert.equal(await readFile(file, "utf8"), contents);
});

test("o iniciador não reproduz o conteúdo de um arquivo inválido no log", async () => {
    const directory = await mkdtemp(join(work, "inicio-json-invalido-"));
    await writeFile(join(directory, "mysql-connections.json"), "credencial-ficticia-fora-do-json");
    const result = start(directory);
    assert.equal(result.status, 1);
    assert.match(result.stderr, /não contém um JSON válido/);
    assert.doesNotMatch(result.stderr, /credencial-ficticia-fora-do-json/);
});
