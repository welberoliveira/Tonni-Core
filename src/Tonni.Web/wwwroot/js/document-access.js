const publicAccess = document.querySelector("[data-document-access]");
function openDocumentFromAddress() {
    if (!publicAccess || !window.location.hash.startsWith("#acesso=")) return;
    const code = new URLSearchParams(window.location.hash.slice(1)).get("acesso");
    window.history.replaceState(null, "", window.location.pathname + window.location.search);
    if (/^[0-9a-f]{64}$/.test(code ?? "")) {
        publicAccess.elements.namedItem("Code").value = code;
        publicAccess.requestSubmit();
    }
}
window.addEventListener("hashchange", openDocumentFromAddress);
openDocumentFromAddress();
document.querySelector("[data-document-print]")?.addEventListener("click", () => window.print());
