const smtpForm = document.querySelector("#smtp-settings");
const smtpNotice = document.querySelector("#smtp-notice");
let smtpRequestPending = false;

async function refreshSmtp(url, options) {
    if (smtpRequestPending) return;
    smtpRequestPending = true;
    try {
        const response = await fetch(url, { ...options, cache: "no-store" });
        const page = new DOMParser().parseFromString(await response.text(), "text/html");
        const results = page.querySelector("#smtp-results");
        if (!results) throw new Error();
        document.querySelector("#smtp-results").replaceWith(results);
        const error = page.querySelector(".record-form-error");
        smtpNotice.textContent = error?.textContent || page.querySelector("#smtp-notice")?.textContent || "Resultado atualizado.";
        smtpNotice.classList.toggle("record-form-error", Boolean(error));
        if (response.ok && options?.method === "POST") smtpForm.elements.Operation.value = page.querySelector("#Operation").value;
    } catch {
        smtpNotice.textContent = "Não foi possível consultar o teste SMTP. Confira a sessão e tente novamente.";
        smtpNotice.classList.add("record-form-error");
    } finally {
        smtpNotice.hidden = false;
        smtpRequestPending = false;
    }
}

smtpForm.addEventListener("submit", event => {
    if (!event.submitter?.hasAttribute("data-smtp-test")) return;
    event.preventDefault();
    refreshSmtp(event.submitter.formAction, { method: "POST", body: new FormData(smtpForm) });
});

document.addEventListener("click", event => {
    const link = event.target.closest("[data-smtp-refresh]");
    if (!link) return;
    event.preventDefault();
    refreshSmtp(link.href);
});
