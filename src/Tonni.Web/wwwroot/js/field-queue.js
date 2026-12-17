export const fieldConflictState = "Conflito · exige revisão";

const unresolved = new Set(["Pendente", fieldConflictState]);
const restricted = new Set(["Acesso revogado", "Ordem indisponível"]);

export const isRestrictedFieldState = state => restricted.has(state);
export const isOldRestrictedReceipt = item => Boolean(item.id) && isRestrictedFieldState(item.state);

function restrictedReceipt(item, state) {
    return {
        title: "Operação de campo",
        created: item.created,
        state,
        action: { operationId: item.action.operationId }
    };
}

export function markFieldConflict(record, operation, message) {
    operation.state = fieldConflictState;
    operation.message = message;
    const later = record.pending.slice(record.pending.indexOf(operation) + 1);
    for (const item of later) {
        if (item.state !== "Pendente" || item.id !== operation.id || item.action.stage !== operation.action.stage) continue;
        item.state = fieldConflictState;
        item.message = "Um envio anterior da mesma ordem precisa de revisão.";
    }
}

export function redactOldFieldReceipts(record) {
    record.pending = record.pending.map(item => isOldRestrictedReceipt(item) ? restrictedReceipt(item, item.state) : item);
}

export function restrictFieldOrders(record, reason, orderId = null) {
    record.orders = orderId ? record.orders.filter(order => order.id !== orderId) : [];
    for (const key of Object.keys(record.drafts))
        if (!orderId || key.startsWith(orderId + "/")) delete record.drafts[key];
    record.pending = record.pending.map(item => {
        if (orderId && item.id !== orderId) return item;
        return restrictedReceipt(item, unresolved.has(item.state) ? reason : item.state);
    });
}
