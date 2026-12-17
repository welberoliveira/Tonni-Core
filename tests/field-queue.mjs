import assert from "node:assert/strict";
import test from "node:test";
import { fieldConflictState, markFieldConflict, redactOldFieldReceipts, restrictFieldOrders } from "../src/Tonni.Web/wwwroot/js/field-queue.js";

const pending = (id, operationId, state = "Pendente") => ({
    id, title: "Ordem fictícia " + id, number: "OP001", branch: "Matriz", created: 1700000000000,
    state, message: "Dados fictícios", action: { operationId, stage: "checklists", values: { tecnicos: "Exemplo fictício" },
        evidence: "Foto fictícia", files: { checklist: "Anexo fictício" } }
});
const receipt = (operationId, state) => ({ title: "Operação de campo", created: 1700000000000, state, action: { operationId } });

test("redacts every saved operation and draft for a reassigned order, preserving unrelated work", () => {
    const other = pending("terceira", "outra");
    const record = { orders: [{ id: "mudou" }, { id: "terceira" }],
        drafts: { "mudou/checklists": {}, "mudou/retorno": {}, "terceira/checklists": {} },
        pending: [pending("mudou", "uma"), pending("mudou", "duas", "Conflito · exige revisão"),
            pending("mudou", "tres", "Sincronizada"), other] };

    restrictFieldOrders(record, "Ordem indisponível", "mudou");

    assert.deepEqual(record.orders, [{ id: "terceira" }]);
    assert.deepEqual(record.drafts, { "terceira/checklists": {} });
    assert.deepEqual(record.pending, [receipt("uma", "Ordem indisponível"), receipt("duas", "Ordem indisponível"),
        receipt("tres", "Sincronizada"), other]);
});

test("keeps generic receipts through repeated checks after access is revoked", () => {
    const record = { orders: [{ id: "primeira" }], drafts: { "primeira/checklists": {} },
        pending: [pending("primeira", "uma"), pending("segunda", "duas", "Aguardando aprovação")] };
    restrictFieldOrders(record, "Acesso revogado");
    restrictFieldOrders(record, "Acesso revogado");

    assert.deepEqual(record, { orders: [], drafts: {},
        pending: [receipt("uma", "Acesso revogado"), receipt("duas", "Aguardando aprovação")] });
});

test("a rejected operation preserves later work of the same stage for review", () => {
    const current = pending("mesma", "primeira");
    const dependent = pending("mesma", "segunda");
    const otherStage = pending("mesma", "nova-etapa");
    otherStage.action.stage = "assinatura";
    const unrelated = pending("outra", "livre");
    const saved = pending("mesma", "anterior", "Sincronizada");
    const record = { pending: [saved, current, unrelated, dependent, otherStage], drafts: { "mesma/checklists": { note: "Conferência" } } };
    const initial = structuredClone(record);
    markFieldConflict(record, current, "A ordem foi alterada.");
    assert.equal(current.state, fieldConflictState);
    assert.equal(current.message, "A ordem foi alterada.");
    assert.equal(dependent.state, fieldConflictState);
    assert.match(dependent.message, /envio anterior da mesma ordem/);
    assert.deepEqual(record.pending.map(item => item.action), initial.pending.map(item => item.action));
    assert.deepEqual(record.drafts, initial.drafts);
    assert.deepEqual([saved, unrelated, otherStage], [initial.pending[0], initial.pending[2], initial.pending[4]]);
});

test("upgrades denied receipts from earlier versions without changing newer authorized work", () => {
    const current = pending("primeira", "outra");
    const record = { pending: [pending("primeira", "antiga", "Ordem indisponível"), current] };

    redactOldFieldReceipts(record);

    assert.deepEqual(record.pending, [receipt("antiga", "Ordem indisponível"), current]);
});
