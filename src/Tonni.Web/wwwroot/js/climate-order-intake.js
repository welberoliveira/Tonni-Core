(function () {
    const form = document.querySelector("form[data-climate-intake]");
    if (!form) return;

    const client = form.elements.namedItem("client");
    const place = form.elements.namedItem("Opening.Place");
    const room = form.elements.namedItem("Opening.Room");
    const equipment = form.elements.namedItem("Opening.Equipment");
    const visitLinks = [...form.querySelectorAll("[data-climate-visit-link]")].map(link => [link, link.href]);

    function limitOptions(select, allowed) {
        for (const option of select.options) {
            const available = !option.value || allowed(option);
            option.hidden = !available;
            option.disabled = !available;
        }
        if (select.selectedOptions[0]?.disabled) select.value = "";
    }

    function updateLocations() {
        limitOptions(place, option => option.dataset.client === client.value);
        limitOptions(room, option => option.dataset.place === place.value);
        limitOptions(equipment, option => option.dataset.place === place.value &&
            (!room.value || option.dataset.room === room.value));
        for (const [link, address] of visitLinks) {
            const target = new URL(address);
            const selected = {
                cliente: link.hasAttribute("data-visit-preventive") ? "" : client.value,
                local: place.value,
                equipamento: equipment.value
            };
            for (const [name, value] of Object.entries(selected)) {
                if (value && value !== "00000000-0000-0000-0000-000000000000") target.searchParams.set(name, value);
                else target.searchParams.delete(name);
            }
            link.href = target.href;
        }
    }

    function updateMode() {
        const performed = form.querySelector("#opening-performed")?.checked === true;
        for (const area of form.querySelectorAll("[data-climate-planned], [data-climate-performed]")) {
            const shown = area.hasAttribute("data-climate-performed") === performed;
            area.hidden = !shown;
            if (area instanceof HTMLFieldSetElement) area.disabled = !shown;
            for (const control of area.querySelectorAll("input, select, textarea")) {
                control.disabled = !shown;
                if (control.hasAttribute("data-required")) control.required = shown;
            }
        }
    }

    for (const control of [client, place, room]) control.addEventListener("change", updateLocations);
    equipment.addEventListener("change", updateLocations);
    for (const mode of form.querySelectorAll('input[name="Opening.Performed"]')) mode.addEventListener("change", updateMode);
    updateLocations();
    updateMode();
})();
