import test from "node:test";
import assert from "node:assert/strict";
import {readFile} from "node:fs/promises";
import {runInNewContext} from "node:vm";

const script = await readFile(new URL("../src/Tonni.Web/wwwroot/js/warehouse-trace.js", import.meta.url), "utf8");

function element(values = {}) {
    return {...values, listeners: {}, addEventListener(event, listener) { this.listeners[event] = listener; }};
}

function openPage(controls, context) {
    const section = {querySelector: selector => controls[selector] ?? null};
    const document = element({querySelectorAll: selector => selector === "[data-trace]" ? [section] : []});
    runInNewContext(script, {document, ...context});
    return document;
}

for (const condition of ["repouso", "pausa", "guia oculta", "foco", "alerta", "seleção", "edição"]) {
    test("Atualização do rastreio em " + condition, () => {
        let tick, reloads = 0, submits = 0;
        const value = {value: "0"};
        const form = element({
            elements: {namedItem: name => name === "pausa" ? value : null},
            requestSubmit() { submits++; },
            contains: () => condition === "foco"
        });
        const pause = element(), manual = element(), message = element();
        const location = {href: "https://local.invalid/?q=XYZ&tipo=CT-e", reload() { reloads++; }};
        const document = openPage({
            "[data-trace-pause]": pause, "[data-trace-form]": form, "[role=alert]": condition === "alerta",
            "[data-trace-update]": manual, "[data-trace-status]": message
        }, {
            location, URL, history: {replaceState(_, __, url) { location.href = url.href; }},
            window: {getSelection: () => condition === "seleção" ? "XYZ" : ""},
            setInterval(fn, ms) { assert.equal(ms, 30000); tick = fn; }
        });
        document.hidden = condition === "guia oculta";
        if (condition === "pausa") pause.listeners.click();
        if (condition === "edição") {
            form.listeners.input();
            pause.listeners.click();
            pause.listeners.click();
            assert.match(message.textContent, /Aplique os filtros/);
        }
        tick();
        assert.equal(reloads, condition === "repouso" ? 1 : 0);
        if (condition === "pausa") {
            assert.equal(new URL(location.href).searchParams.get("pausa"), "1");
            pause.listeners.click();
            tick();
            assert.equal(reloads, 1);
            assert.equal(new URL(location.href).searchParams.get("pausa"), "0");
            assert.equal(new URL(location.href).searchParams.get("tipo"), "CT-e");
        }
        assert.equal(submits, 0);
        manual.listeners.click();
        assert.equal(submits, 1);
    });
}

for (const condition of ["permissão tardia", "leitura tardia", "guia oculta", "saída", "código longo", "permissão negada"]) {
    test("Leitura de etiqueta com " + condition, {timeout: 3000}, async () => {
        let stopped = 0, submitted = 0, allow, read, startRead;
        const field = {value: "original"};
        const form = element({
            elements: {namedItem: name => name === "q" ? field : null},
            requestSubmit() { submitted++; }
        });
        const video = {play: async () => {}}, start = element(), stop = element();
        // As promessas deixam o teste fechar a câmera entre a permissão e o resultado do detector.
        const capture = new Promise(resolve => { startRead = resolve; });
        class BarcodeDetector {
            detect() { startRead(); return new Promise(resolve => { read = resolve; }); }
        }
        const window = element({BarcodeDetector});
        const navigator = {mediaDevices: {
            getUserMedia: () => condition === "permissão negada"
                ? Promise.reject(Error("sem permissão")) : new Promise(resolve => { allow = resolve; })
        }};
        const document = openPage({
            "[data-trace-form]": form, video, "[data-camera-on]": start,
            "[data-camera-off]": stop, "[data-camera-message]": element()
        }, {window, navigator, BarcodeDetector, clearTimeout, setTimeout});
        const starting = start.listeners.click();
        if (condition === "permissão tardia") stop.listeners.click();
        if (allow) allow({getTracks: () => [{stop() { stopped++; }}]});
        if (!["permissão tardia", "permissão negada"].includes(condition)) {
            await capture;
            if (condition === "leitura tardia") stop.listeners.click();
            if (condition === "guia oculta") { document.hidden = true; document.listeners.visibilitychange(); }
            if (condition === "saída") window.listeners.pagehide();
            read([{rawValue: condition === "código longo" ? "a".repeat(81) : "XYZ"}]);
        }
        await starting;
        assert.equal(submitted, 0);
        assert.equal(stopped, condition === "permissão negada" ? 0 : 1);
        assert.equal(field.value, "original");
        assert.equal(video.srcObject, null);
        assert.equal(start.disabled, false);
        assert.equal(stop.hidden, true);
    });
}
