async function refreshConversation(form) {
    const address = new URL(form.action);
    address.search = "";
    if (address.origin !== window.location.origin) throw new Error();

    const response = await fetch(address, { cache: "no-store", redirect: "error" });
    if (!response.ok || !response.headers.get("content-type")?.startsWith("text/html")) throw new Error();

    const page = new DOMParser().parseFromString(await response.text(), "text/html");
    const reply = page.querySelector("form[data-support-reply]");
    const fields = reply ? ["version", "__RequestVerificationToken"].map(name => [
        form.elements.namedItem(name), reply.elements.namedItem(name)
    ]) : [];
    const sections = ["[data-support-title]", "[data-support-status]", "[data-support-timeline]", "[data-support-context]"]
        .map(selector => [document.querySelector(selector), page.querySelector(selector)]);
    if ([...sections, ...fields].some(([current, next]) => !current || !next)) throw new Error();

    for (const [current, next] of sections) current.replaceWith(next);
    for (const [current, next] of fields) current.value = next.value;
    return Boolean(reply);
}

for (const form of document.querySelectorAll("form[data-support-form]")) {
    const button = form.querySelector('button[type="submit"], button:not([type])');
    const alert = form.querySelector("[data-support-error]");
    const refresh = form.querySelector("[data-support-refresh]");

    refresh?.addEventListener("click", async () => {
        if (refresh.disabled) return;
        refresh.disabled = true;
        try {
            const mayReply = await refreshConversation(form);
            refresh.hidden = true;
            button.disabled = !mayReply;
            alert.textContent = mayReply
                ? "Conversa atualizada. Confira o histórico antes de enviar a resposta."
                : "Envio indisponível neste chamado. Seu rascunho foi preservado.";
        } catch {
            alert.textContent = "Não foi possível atualizar a conversa. Confira a sessão e tente novamente.";
        } finally {
            refresh.disabled = false;
        }
    });

    form.addEventListener("submit", async event => {
        event.preventDefault();
        if (button.disabled) return;
        alert.hidden = true;
        button.disabled = true;

        try {
            const reply = await fetch(form.action, {
                method: "POST",
                body: new FormData(form),
                redirect: "error",
                headers: { "X-Tonni-Support-Form": "1" }
            });
            const type = reply.headers.get("content-type") ?? "";
            if (!reply.ok) {
                const problem = type.startsWith("application/problem+json") ? await reply.json() : null;
                alert.textContent = problem?.title ?? "O envio foi recusado. Confira os dados antes de tentar novamente.";
                alert.hidden = false;
                if (refresh && reply.status === 409) refresh.hidden = false;
                return;
            }

            if (!type.startsWith("application/json")) throw new Error();
            const { redirect } = await reply.json();
            if (typeof redirect !== "string" || !redirect.startsWith("/")) throw new Error();
            const target = new URL(redirect, window.location.href);
            if (target.origin !== window.location.origin) throw new Error();
            if (target.pathname === window.location.pathname && target.search === window.location.search) {
                window.history.replaceState(null, "", target);
                window.location.reload();
            } else window.location.assign(target);
        } catch {
            alert.textContent = form.elements.namedItem("operation")
                ? "O envio ficou sem confirmação. Reenvie o mesmo formulário para recuperar o protocolo."
                : "O envio ficou sem confirmação. Confira o histórico antes de tentar novamente.";
            alert.hidden = false;
            if (refresh) refresh.hidden = false;
        } finally {
            if (!alert.hidden && (!refresh || refresh.hidden)) button.disabled = false;
        }
    });
}
