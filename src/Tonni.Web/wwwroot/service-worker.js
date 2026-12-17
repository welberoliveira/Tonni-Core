"use strict";
const base = new URL(self.registration.scope);
const cacheName = "tonni-campo-v20:" + base.pathname;
const offline = new URL("offline.html", base).href;
const paths = ["offline.html", "css/tonni.css", "js/field.js", "js/field-form.js", "js/field-queue.js", "js/photo-location.js"];
self.addEventListener("install", event => event.waitUntil(caches.open(cacheName).then(cache =>
    cache.addAll(paths.map(path => new URL(path, base).href))).then(() => self.skipWaiting())));
self.addEventListener("activate", event => event.waitUntil(caches.keys().then(keys => Promise.all(keys
    .filter(key => key !== cacheName && key.startsWith("tonni-campo-v") && key.endsWith(":" + base.pathname))
    .map(key => caches.delete(key)))).then(() => self.clients.claim())));

async function offlineField() {
    const cache = await caches.open(cacheName);
    const page = await cache.match(offline);
    if (!page) return Response.error();
    const html = (await page.text()).replace("<head>", '<head><base href="' + base.pathname + '">');
    return new Response(html, { headers: {
        "Content-Type": "text/html; charset=utf-8",
        "Content-Security-Policy": "default-src 'self'; script-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'"
    } });
}
self.addEventListener("fetch", event => {
    const url = new URL(event.request.url);
    if (event.request.method !== "GET" || url.origin !== base.origin) return;
    const route = url.pathname.slice(base.pathname.length).replace(/\/$/, "");
    if (event.request.mode === "navigate" && url.pathname.startsWith(base.pathname)
        && /^campo(?:\/(checklist|fotos|assinatura|andamento|sincronizacao))?$/.test(route))
        event.respondWith(fetch(event.request).catch(offlineField));
    else if (paths.some(path => new URL(path, base).href === url.href))
        event.respondWith(fetch(event.request).catch(async () => (await caches.open(cacheName)).match(event.request)));
});
