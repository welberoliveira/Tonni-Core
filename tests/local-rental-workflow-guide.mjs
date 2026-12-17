import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { Session } from './local-http-session.mjs';

const origin = process.env.TONNI_LOCAL_RENTAL_GUIDE_ORIGIN;
const fixturePath = process.env.TONNI_LOCAL_RENTAL_GUIDE_FIXTURE;
assert.ok(origin && fixturePath, 'Informe a origem local e o cenário fictício de Locação.');
const fixture = JSON.parse((await readFile(fixturePath, 'utf8')).replace(/^\uFEFF/, ''));
assert.equal(fixture.slug, 'locacao');
assert.match(fixture.companyName, /^QA-ROT-[A-F0-9]{8}$/);
assert.match(fixture.admin.user, /^qa-rot-/);
assert.match(fixture.technician.user, /^qa-rot-/);
const admin = new Session(origin, 'locacao');
const technician = new Session(origin, 'locacao');
const guest = new Session(origin, 'locacao');
const guide = admin.base + '/fluxo';

function check(result, status, label) {
    assert.equal(result.status, status, label);
    return result.html;
}

check(await guest.request(guide), 302, 'Guia exige sessão.');
await admin.signIn(fixture.admin.user, fixture.admin.password);
await technician.signIn(fixture.technician.user, fixture.technician.password);

function topics(html) {
    const markup = [...html.matchAll(/<details id="([^"]+)"[^>]*name="rental-guide-topic">([\s\S]*?)<\/details>/g)];
    return markup.map(([, id, body]) => {
        const link = body.match(/<a\b[^>]*href="([^"]+)"/)?.[1]?.replaceAll('&amp;', '&');
        assert.ok(link, id + ' sem destino');
        assert.equal((body.match(/<li>/g) ?? []).length, 3, id + ' sem orientações');
        return { id, link };
    });
}

async function search(session, filters) {
    const url = guide + '?' + new URLSearchParams(filters);
    return topics(check(await session.request(url), 200, 'Consulta das orientações'));
}
const expected=['equipamento','cliente','manutencao','abrir-locacao','converter-orcamento','prorrogar','pdfs','cancelar','agendar-entrega',
    'devolver','devolucao-parcial','devolucao-antecipada','registrar-baixa','recebimento-parcial','vencimento','desconto','estorno',
    'despesa','fechamento-dia','relatorios','lembrete','horario-aviso','documento-cliente','whatsapp','plano','conta'];
const html = check(await admin.request(guide), 200, 'Guia do administrador');
const entries = topics(html);
assert.deepEqual(entries.map(topic => topic.id), expected);
assert.match(html, /Etapas<\/h2>/);
assert.match(html, /Opera[^<]+ recentes<\/h2>/);
assert.ok(html.includes('/ordens/' + fixture.order), 'Locação atribuída ausente nas recentes.');
assert.ok(html.includes('href="/locacao/locacoes/nova">Iniciar'), 'Atalho de início deve abrir a locação completa.');

const destinations = [...new Set(entries.map(topic => topic.link))];
for (const destination of destinations) {
    assert.match(destination, /^\/locacao\//);
    check(await admin.request(destination), 200, 'Destino do guia ' + destination);
}
const earlyReturn = await search(admin, { q: 'Devolucao ANTECIPADA' });
assert.deepEqual(earlyReturn.map(topic => topic.id), ['devolucao-antecipada']);
const partialPayments = await search(admin, { q: 'recebimento partes', grupo: 'Financeiro e relatórios' });
assert.deepEqual(partialPayments.map(topic => topic.id), ['recebimento-parcial']);
assert.deepEqual(await search(admin, { q: 'tópico inteiramente ausente' }), []);
assert.equal((await search(admin, { grupo: 'Financeiro e relatórios' })).length, 8);

const work = check(await technician.request(guide), 200, 'Guia técnico');
assert.deepEqual(topics(work).map(topic => topic.id), ['pdfs', 'devolver', 'devolucao-parcial', 'devolucao-antecipada']);
assert.ok(work.includes('/ordens/' + fixture.order), 'Técnico deve ver a ordem que lhe foi atribuída.');
check(await technician.request('/locacao/contas-a-receber'), 403, 'Recebíveis exigem Financeiro.');

const context = admin.base + '/contexto';
const page = check(await admin.request(context), 200, 'Seleção de filial');
const selection = await admin.request(context + '?handler=Selecionar', {
    __RequestVerificationToken: admin.token(page, context),
    empresa: fixture.company,
    filial: fixture.other
});
check(selection, 302, 'Troca de filial');
const branch = check(await admin.request(guide), 200, 'Guia da filial sem lembretes');
const unavailable = ['lembrete', 'horario-aviso', 'documento-cliente', 'whatsapp', 'plano'];
assert.deepEqual(topics(branch).map(topic => topic.id), expected.filter(id => !unavailable.includes(id)));
assert.ok(!branch.includes('/ordens/' + fixture.order), 'Ordem da matriz apareceu na outra filial.');
check(await admin.request('/locacao/lembretes'), 403, 'Módulo desativado na filial.');
console.log(`Guia com ${entries.length} tópicos e ${destinations.length} destinos conferidos. Busca, filtros, permissões e módulos aprovados.`);
