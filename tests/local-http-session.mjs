import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";

export class Session {
    constructor(origin, product, timeoutMs = 20_000) {
        assert.equal(new URL(origin).origin, origin);
        assert.match(origin, /^http:\/\/(127\.0\.0\.1|localhost):\d+$/, "Use uma instância local de teste.");
        this.origin = origin;
        this.base = "/" + product;
        this.timeoutMs = timeoutMs;
        this.cookies = new Map();
    }

    async request(path, fields, { method = fields ? "POST" : "GET", json = false, headers = {} } = {}) {
        const url = new URL(path, this.origin);
        assert.equal(url.origin, this.origin);
        assert.ok(url.pathname === this.base || url.pathname.startsWith(this.base + "/"), path);
        const response = await fetch(url, {
            method,
            body: fields === undefined ? undefined : json ? JSON.stringify(fields) : new URLSearchParams(fields),
            headers: { ...(json ? { "Content-Type": "application/json" } : {}), ...headers, cookie: [...this.cookies.values()].join("; ") },
            redirect: "manual", signal: AbortSignal.timeout(this.timeoutMs)
        });
        for (const header of response.headers.getSetCookie()) {
            const [cookie] = header.split(";");
            const name = cookie.split("=")[0];
            if (cookie === name + "=" || /;\s*max-age=0/i.test(header)) this.cookies.delete(name);
            else this.cookies.set(name, cookie);
        }
        return { status: response.status, location: response.headers.get("location"),
            type: response.headers.get("content-type"), disposition: response.headers.get("content-disposition"),
            cache: response.headers.get("cache-control"), html: await response.text() };
    }

    token(html, path) {
        const token = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
        assert.ok(token, "Formulário sem proteção em " + path);
        return token;
    }

    async signIn(user, secret, page) {
        const path = this.base + "/login";
        const contextCookie = "tonni-" + this.base.slice(1) + ".context";
        this.cookies.set(contextCookie, contextCookie + "=" + encodeURIComponent(randomUUID() + ":" + randomUUID()));
        const loginPage = page ?? await this.request(path);
        const login = await this.request(path, {
            __RequestVerificationToken: this.token(loginPage.html, path),
            usuario: user, senha: secret, voltar: this.base + "/"
        });
        assert.equal(login.status, 302, this.base + " acesso da conta fictícia " + user);
        assert.equal(login.location, this.base + "/");
        assert.ok(!this.cookies.has(contextCookie), this.base + " removeu a seleção anterior ao autenticar");
        const home = await this.request(this.base + "/");
        assert.equal(home.status, 200);
        return home;
    }

    async signOut(home) {
        const logout = await this.request(this.base + "/contexto?handler=Sair", {
            __RequestVerificationToken: this.token(home.html, this.base + "/")
        });
        assert.equal(logout.status, 302, this.base + " encerramento da sessão fictícia");
        assert.equal((await this.request(this.base + "/clientes")).status, 302);
    }
}


export function readForm(html, field = 'name="formCompany"') {
    const markup = [...html.matchAll(/<form\b[^>]*>[\s\S]*?<\/form>/gi)]
        .map(match => match[0]).find(match => match.includes(field));
    assert.ok(markup, "Formulário de cadastro ausente.");
    const hidden = Object.fromEntries([...markup.matchAll(/<input\b[^>]*>/gi)].map(([tag]) => tag)
        .filter(tag => /\btype="hidden"/i.test(tag))
        .map(tag => [tag.match(/\bname="([^"]+)"/i)?.[1], tag.match(/\bvalue="([^"]*)"/i)?.[1] ?? ""])
        .filter(([name]) => name));
    assert.ok(hidden.__RequestVerificationToken, "Formulário sem proteção de envio.");

    const names = [...markup.matchAll(/<(?:input|select|textarea)\b[^>]*>/gi)].map(([tag]) => tag)
        .filter(tag => !/\btype="hidden"/i.test(tag)).map(tag => tag.match(/\bname="([^"]+)"/i)?.[1]);
    return { hidden, names, markup };
}

