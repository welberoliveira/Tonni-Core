"use strict";

let pinInProgress = false;
const pinForm = ".screen-pin-form";

document.addEventListener("submit", async event => {
    const form = event.target;
    if (!form.matches(pinForm)) return;
    event.preventDefault();
    if (pinInProgress) return;

    const button = form.querySelector("button");
    const message = form.querySelector("[data-screen-pin-message]");
    pinInProgress = true;
    button.disabled = true;
    message.hidden = true;
    try {
        const response = await fetch(form.action, { method: "POST", body: new FormData(form), mode: "same-origin" });
        if (response.status === 409) throw new Error("O menu mudou. Salve o que estiver editando e recarregue a página.");
        if (!response.ok) throw new Error("Não foi possível alterar o menu. Tente novamente.");

        const updated = new DOMParser().parseFromString(await response.text(), "text/html");
        const menu = updated.querySelector("[data-pinned-screens]");
        const updates = new Map(Array.from(updated.querySelectorAll(pinForm), item => [item.elements.tela.value, item]));
        if (!menu || !updates.has(form.elements.tela.value))
            throw new Error("Não foi possível atualizar o menu. Confira o acesso à tela.");

        document.querySelector("[data-pinned-screens]").replaceWith(menu);
        for (const item of document.querySelectorAll(pinForm)) {
            const replacement = updates.get(item.elements.tela.value);
            if (!replacement) continue;
            item.replaceWith(replacement);
            if (item === form) {
                const status = replacement.querySelector("[data-screen-pin-message]");
                status.textContent = replacement.elements.fixada.value === "false" ? "Tela fixada." : "Tela desafixada.";
                status.hidden = false;
                replacement.querySelector("button").focus();
            }
        }
    } catch (error) {
        message.textContent = error instanceof TypeError ? "Não foi possível acessar o menu. Tente novamente." : error.message;
        message.hidden = false;
    } finally {
        pinInProgress = false;
        button.disabled = false;
    }
});
