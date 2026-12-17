"use strict";

const climateBrandForm = document.querySelector("[data-climate-brand]");
if (climateBrandForm) {
    const names = climateBrandForm.elements["Brand.Name"];
    const colors = climateBrandForm.elements["Brand.Color"];
    const contacts = climateBrandForm.elements["Brand.Contact"];
    const input = climateBrandForm.elements.Logo;
    const remove = climateBrandForm.elements.RemoveLogo;
    const preview = climateBrandForm.querySelector("[data-brand-preview]");
    const logo = climateBrandForm.querySelector("[data-brand-logo]");
    const message = climateBrandForm.querySelector("[data-brand-error]");
    const originalLogo = logo.getAttribute("src");
    let objectUrl;

    const updateText = () => {
        const color = /^#[\da-f]{6}$/i.test(colors.value) ? colors.value : "#0D5D73";
        const channels = color.slice(1).match(/../g).map(hex => {
            const channel = Number.parseInt(hex, 16) / 255;
            return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
        });
        preview.style.backgroundColor = color;
        preview.style.color = channels[0] * 0.2126 + channels[1] * 0.7152 + channels[2] * 0.0722 < 0.179 ? "#fff" : "#000";
        preview.querySelector("[data-brand-name]").textContent = names.value.trim() || "Nome da empresa";
        preview.querySelector("[data-brand-contact]").textContent = contacts.value.trim();
    };

    const updateLogo = () => {
        if (objectUrl) {
            URL.revokeObjectURL(objectUrl);
            objectUrl = undefined;
        }
        const file = input.files[0];
        let error = "";
        if (file) {
            if (!/\.(png|jpe?g)$/i.test(file.name) || file.size > 2 * 1024 * 1024)
                error = "Escolha uma imagem PNG ou JPG de até 2 MB.";
            else objectUrl = URL.createObjectURL(file);
        }
        input.setCustomValidity(error);
        message.textContent = error;
        message.hidden = !error;
        const source = remove?.checked ? null : objectUrl || originalLogo;
        logo.hidden = !source;
        if (source) logo.src = source;
        else logo.removeAttribute("src");
    };

    for (const field of [names, colors, contacts]) field.addEventListener("input", updateText);
    for (const button of climateBrandForm.querySelectorAll("[data-brand-color]")) {
        button.addEventListener("click", () => {
            colors.value = button.dataset.brandColor;
            updateText();
        });
    }
    input.addEventListener("change", () => {
        if (input.files.length && remove) remove.checked = false;
        updateLogo();
    });
    remove?.addEventListener("change", () => {
        if (remove.checked) input.value = "";
        updateLogo();
    });
    updateText();
    updateLogo();
}
