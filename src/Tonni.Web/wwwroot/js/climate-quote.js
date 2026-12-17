const quoteForm = document.querySelector("[data-climate-quote]");
if (quoteForm) {
    const list = quoteForm.querySelector("[data-item-list]");
    const template = quoteForm.querySelector("[data-item-template]");
    const add = quoteForm.querySelector("[data-add-item]");
    const client = quoteForm.querySelector("[data-customer]");
    const place = quoteForm.querySelector("[data-quote-place]");
    const asset = quoteForm.querySelector("[data-asset]");
    const destination = quoteForm.querySelector("[data-destination]");
    const automatic = quoteForm.querySelector("[data-auto-order]");
    const execution = quoteForm.querySelector("[data-execution]");
    const executionTime = quoteForm.querySelector("[data-execution-time]");
    const validUntil = quoteForm.querySelector("[data-valid-until]");
    const validityDays = quoteForm.querySelector("[data-validity-days]");
    const total = quoteForm.querySelector("[data-quote-total]");
    const currency = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

    function limitOptions(select, allowed) {
        for (const option of select.options) {
            const visible = !option.value || allowed(option);
            option.hidden = !visible;
            option.disabled = !visible;
        }
        if (select.selectedOptions[0]?.disabled) select.value = "";
    }

    function updatePart(item) {
        const select = item.querySelector('[data-item-field="StockPartId"]');
        const forStock = item.querySelector('[data-item-field="Kind"]').value === "Peça";
        if (!select) return;
        if (select.tagName !== "SELECT") {
            select.disabled = !forStock;
            return;
        }
        const model = asset.selectedOptions[0]?.dataset.modelId;
        select.closest("[data-item-stock]").hidden = !forStock;
        select.disabled = !forStock;
        if (!forStock) {
            select.value = "";
            return;
        }
        limitOptions(select, option => option.hasAttribute("data-missing") ||
            (!option.dataset.customer || option.dataset.customer === client.value) &&
            (!option.dataset.model || option.dataset.model === model));
    }

    function updateService(item) {
        const select = item.querySelector('[data-item-field="ServiceId"]');
        const forService = item.querySelector('[data-item-field="Kind"]').value === "Serviço";
        select.closest("[data-item-service]").hidden = !forService;
        select.disabled = !forService;
        if (!forService) select.value = "";
    }

    function filterLocation() {
        limitOptions(place, option => option.dataset.clientId === client.value);
        limitOptions(asset, option => option.dataset.clientId === client.value &&
            (!place.value || option.dataset.placeId === place.value));
        list.querySelectorAll("[data-item]").forEach(updatePart);
    }

    function numberItems() {
        const items = [...list.querySelectorAll("[data-item]")];
        items.forEach((item, index) => {
            item.querySelector("legend").textContent = "Item " + (index + 1);
            item.querySelector("[data-remove-item]").disabled = items.length === 1;
            item.querySelectorAll("[data-item-field]").forEach(field => {
                field.name = "Input.Items[" + index + "]." + field.dataset.itemField;
                field.id = "Input_Items_" + index + "__" + field.dataset.itemField;
            });
            updatePart(item);
            updateService(item);
        });
        add.disabled = items.length >= 30;
    }

    function executionRequirements() {
        const contract = destination.value === destination.dataset.contract;
        if (contract) automatic.checked = false;
        automatic.disabled = contract;
        quoteForm.querySelector("[data-auto-label]").hidden = contract;
        quoteForm.querySelector("[data-contract-note]").hidden = !contract;
        asset.required = contract || automatic.checked;
        place.required = asset.required;
        execution.required = automatic.checked || !!executionTime.value;
    }

    function updateValidity() {
        if (!validityDays.value || !validityDays.checkValidity()) return;
        const day = new Date(validityDays.dataset.today + "T00:00:00Z");
        day.setUTCDate(day.getUTCDate() + Number(validityDays.value));
        validUntil.value = day.toISOString().slice(0, 10);
    }

    function scaledNumber(value, precision, optional = false) {
        const text = value.trim().replace(",", ".");
        if (!text && optional) return 0n;
        const fields = text.match(/^(\d+)(?:\.(\d+))?$/);
        if (!fields || (fields[2]?.length ?? 0) > precision) return null;
        return BigInt(fields[1] + (fields[2] ?? "").padEnd(precision, "0"));
    }

    function updateTotal() {
        const discount = scaledNumber(quoteForm.elements.namedItem("Input.Discount").value, 2, true);
        const surcharge = scaledNumber(quoteForm.elements.namedItem("Input.Surcharge").value, 2, true);
        let subtotal = 0n;
        for (const item of list.querySelectorAll("[data-item]")) {
            const quantity = scaledNumber(item.querySelector('[data-item-field="Quantity"]').value, 3);
            const unitPrice = scaledNumber(item.querySelector('[data-item-field="UnitPrice"]').value, 2);
            if (quantity === null || quantity === 0n || unitPrice === null) {
                total.textContent = "Confira os valores preenchidos";
                return;
            }
            subtotal += (quantity * unitPrice + 500n) / 1000n;
        }
        if (discount === null || surcharge === null || discount > subtotal || subtotal - discount + surcharge <= 0n ||
            subtotal - discount + surcharge > 99999999999999n)
            total.textContent = "Confira os valores preenchidos";
        else total.textContent = currency.format(Number(subtotal - discount + surcharge) / 100);
    }

    add.addEventListener("click", () => {
        list.append(template.content.cloneNode(true));
        numberItems();
        updateTotal();
        list.lastElementChild.querySelector('[data-item-field="Kind"]').focus();
    });
    list.addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-item]");
        if (!remove) return;
        remove.closest("[data-item]").remove();
        numberItems();
        updateTotal();
        add.focus();
    });
    list.addEventListener("change", event => {
        const item = event.target.closest("[data-item]");
        if (!item) return;
        if (event.target.dataset.itemField === "Kind") {
            updatePart(item);
            updateService(item);
        }
        if (event.target.dataset.itemField === "ServiceId") {
            const selected = event.target.selectedOptions[0];
            if (selected?.dataset.description) {
                item.querySelector('[data-item-field="Description"]').value = selected.dataset.description;
                item.querySelector('[data-item-field="UnitPrice"]').value = selected.dataset.price;
                updateTotal();
            }
        }
        if (event.target.dataset.itemField === "StockPartId") {
            const description = item.querySelector('[data-item-field="Description"]');
            if (!description.value.trim()) description.value = event.target.selectedOptions[0]?.dataset.description ?? "";
        }
    });
    client.addEventListener("change", filterLocation);
    place.addEventListener("change", filterLocation);
    asset.addEventListener("change", () => {
        if (asset.value) place.value = asset.selectedOptions[0].dataset.placeId;
        filterLocation();
    });
    destination.addEventListener("change", executionRequirements);
    automatic.addEventListener("change", executionRequirements);
    executionTime.addEventListener("change", executionRequirements);
    validityDays.addEventListener("input", updateValidity);
    validUntil.addEventListener("change", () => { validityDays.value = ""; });
    quoteForm.addEventListener("input", updateTotal);
    filterLocation();
    executionRequirements();
    numberItems();
    updateTotal();
}
