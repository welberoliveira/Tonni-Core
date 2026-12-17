const form = document.querySelector("[data-climate-payment-config]");
if (form) {
    const kind = form.querySelector("[data-climate-pix-kind]");
    const pix = form.querySelector("[data-climate-pix-details]");
    const cardToggle = form.querySelector("[data-climate-card-toggle]");
    const card = form.querySelector("[data-climate-card-details]");
    const count = form.querySelector("[data-climate-card-count]");
    const rates = Array.from(form.querySelectorAll("[data-climate-card-part]"));
    const refresh = () => {
        pix.hidden = !kind.value;
        for (const input of pix.querySelectorAll("input")) input.disabled = pix.hidden;
        card.hidden = !cardToggle.checked;
        count.disabled = card.hidden;
        for (const row of rates) {
            row.hidden = card.hidden || Number(row.dataset.climateCardPart) > Number(count.value);
            row.querySelector("input").disabled = row.hidden;
        }
    };
    for (const field of [kind, cardToggle, count]) field.addEventListener("input", refresh);
    refresh();
}
