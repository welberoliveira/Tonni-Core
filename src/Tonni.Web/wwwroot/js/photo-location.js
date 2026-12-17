"use strict";

const inBrasilia = new Intl.DateTimeFormat("pt-BR", {
    dateStyle: "short", timeStyle: "short", timeZone: "America/Sao_Paulo"
});

export function attachPhotoLocation({ input, capture, remove, status, hidden, initial = null,
    hasSavedPhoto = () => false, geolocation = globalThis.navigator?.geolocation }) {
    let value = initial;
    let request = 0;
    let waiting = false;

    function render(message) {
        capture.disabled = waiting || !(input.files.length || hasSavedPhoto());
        remove.hidden = value === null;
        if (hidden) hidden.value = value === null ? "" : JSON.stringify(value);
        status.textContent = message ?? (value
            ? `Localização registrada em ${inBrasilia.format(new Date(value.recordedAt))}. O carimbo aparece na foto registrada.`
            : "Você pode registrar a foto com ou sem localizar o dispositivo.");
    }

    function reset() {
        request++;
        waiting = false;
        value = null;
        render();
    }

    input.addEventListener("change", reset);
    remove.addEventListener("click", reset);
    capture.addEventListener("click", () => {
        if (capture.disabled) return;
        if (!geolocation) {
            render("Localização indisponível neste dispositivo. Você pode registrar a foto.");
            return;
        }
        const current = ++request;
        waiting = true;
        render("Aguardando a localização do dispositivo.");
        function unavailable(error) {
            if (request !== current) return;
            waiting = false;
            render(error?.code === 1
                ? "A localização não foi autorizada. Você pode registrar a foto."
                : "Não foi possível obter a localização. Tente novamente ou registre a foto.");
        }
        try {
            geolocation.getCurrentPosition(position => {
                if (request !== current) return;
                const { latitude, longitude, accuracy } = position.coords;
                const time = new Date(position.timestamp);
                if (![latitude, longitude, time.getTime()].every(Number.isFinite)) {
                    unavailable();
                    return;
                }
                waiting = false;
                value = {
                    latitude, longitude, recordedAt: time.toISOString(),
                    accuracyMeters: Number.isFinite(accuracy) ? accuracy : null
                };
                render();
            }, unavailable, { enableHighAccuracy: true, maximumAge: 0, timeout: 12_000 });
        } catch {
            unavailable();
        }
    });

    render();
    return { value: () => value, reset };
}

if (typeof document !== "undefined") {
    for (const panel of document.querySelectorAll("[data-online-photo-location]")) {
        attachPhotoLocation({
            input: panel.querySelector('input[type="file"]'),
            hidden: panel.querySelector('input[type="hidden"]'),
            capture: panel.querySelector("[data-photo-locate]"),
            remove: panel.querySelector("[data-photo-remove-location]"),
            status: panel.querySelector("[data-photo-status]")
        });
    }
}
