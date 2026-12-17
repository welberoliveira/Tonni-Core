import assert from "node:assert/strict";
import { Session, readForm } from "./local-http-session.mjs";

export async function openExpansionPage({origin, call, js, until, go}, product) {
    const session = new Session(origin, product, 60000);
    const root = session.base + "/gestao";
    const password = process.env.TONNI_DEMO_ADMIN_PASSWORD;
    assert.ok(password);
    const login = session.base + "/login";
    const token = session.token((await session.request(login)).html, login);
    assert.equal((await session.request(login, {__RequestVerificationToken:token, usuario:"admin", senha:password,
        voltar:session.base + "/"})).status, 302);
    const context = session.base + "/contexto";
    const { hidden } = readForm((await session.request(context)).html, 'name="filial"');
    assert.equal((await session.request(context + "?handler=Selecionar", hidden)).status, 302);
    for (const [name, raw] of session.cookies) {
        const cookie = await call("Network.setCookie", {name, value:raw.slice(name.length+1),
            url:origin+session.base, path:session.base, httpOnly:true});
        assert.equal(cookie.success, true);
    }
    const q = JSON.stringify;
    const size = (width,height) => call("Emulation.setDeviceMetricsOverride", {width,height,deviceScaleFactor:1,mobile:width<600});
    const fits = () => js("document.documentElement.scrollWidth<=document.documentElement.clientWidth");
    const click = selector => js("document.querySelector(" + q(selector) + ").click()");
    const set = (selector, value) => js("document.querySelector(" + q(selector) + ").value=" + q(value));
    const status = text => "document.querySelector('.page-heading p')?.innerText===" + q(text);
    const id = path => path.split("/").at(-1);
    async function navigate(path) {
        await js("document.documentElement.dataset.leaving='yes'");
        await go(path,"!document.documentElement.dataset.leaving && document.readyState==='complete' && location.pathname===" +
            q(path.split("?")[0]) + " && !!document.querySelector('main h1')");
    }
    async function inspect(path) {
        const detail = await session.request(path.replace("/gestao/","/api/v1/gestao/"));
        assert.equal(detail.status,200, path);
        return JSON.parse(detail.html);
    }
    async function send(selector, data, expected, error) {
        for (const [key,value] of Object.entries(data)) {
            const control = selector + ' [name="f.' + key + '"]';
            await set(control,value);
            assert.equal(await js("document.querySelector(" + q(control) + ").value"), value, key);
        }
        assert.ok(await js("document.querySelector(" + q(selector) + ").checkValidity()"), selector);
        await js("document.documentElement.dataset.leaving='yes'");
        await click(selector + " button[type=submit]");
        // O aviso de sucesso precede os campos de detalhe no HTML da resposta.
        await until("!document.documentElement.dataset.leaving && document.readyState==='complete' && " + (error ? "document.body.innerText.includes(" + q(error) + ")"
            : status(expected) + " && !!document.querySelector('.expansion-notice')"),selector);
        return js("location.pathname");
    }
    async function create(key, data, state="Ativo") {
        await navigate(root + "/" + key + "/novo");
        return send("[data-expansion-form]", data, state);
    }
    async function action(key, data, state, error) {
        const form = 'form[action*="action=' + key + '"]';
        await js("document.querySelector(" + q(form) + ").closest('details').open=true");
        return send(form,data,state,error);
    }
    async function link(key) {
        const selector = '[data-related="' + key + '"]';
        const path = await js("document.querySelector(" + q(selector) + ").pathname");
        await click(selector);
        await until("location.pathname===" + q(path) + " && document.readyState==='complete'", "Abrir vínculo de " + key);
        return path;
    }
    return {session, root, q, size, fits, click, set, status, id, navigate, inspect, send, create, action, link};
}
