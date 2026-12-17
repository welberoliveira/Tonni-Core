import http from "node:http";
import {products} from "./products.mjs";
const port = Number(process.env.TONNI_HTTP_PORT || 5100);
const upstreamBase = Number(process.env.TONNI_UPSTREAM_BASE || 5110);
const server = http.createServer((request, response) => {
    const slug = request.url?.split(/[/?]/)[1];
    const index = products.indexOf(slug);
    if (index >= 0 && request.url === "/" + slug) {
        response.writeHead(308, { Location: "/" + slug + "/" });
        response.end();
        return;
    }
    const upstream = http.request({
        host: "127.0.0.1", port: upstreamBase + index + 1, path: request.url, method: request.method,
        headers: { ...request.headers, "x-forwarded-for": "127.0.0.1", "x-forwarded-proto": "http" }
    }, incoming => {
        response.writeHead(incoming.statusCode, incoming.headers);
        incoming.pipe(response);
    });
    upstream.on("error", () => {
        if (response.headersSent) response.end();
        else { response.writeHead(503, {"Content-Type":"text/plain; charset=utf-8"}); response.end("O processo do produto está indisponível."); }
    });
    response.on("close", () => { if (!response.writableEnded) upstream.destroy(); });
    request.pipe(upstream);
});

server.on("upgrade", (request, socket, head) => {
    const slug = request.url?.split(/[/?]/)[1];
    const index = products.indexOf(slug);
    if (slug !== "recarga" || index < 0 || !request.url.startsWith("/recarga/ocpp/")
        || request.headers.upgrade?.toLowerCase() !== "websocket") {
        socket.end("HTTP/1.1 404 Not Found\r\nConnection: close\r\n\r\n");
        return;
    }
    const upstream = http.request({
        host: "127.0.0.1", port: upstreamBase + index + 1, path: request.url, method: "GET",
        headers: { ...request.headers, "x-forwarded-for": "127.0.0.1", "x-forwarded-proto": "http" }
    });
    upstream.on("upgrade", (response, upstreamSocket, upstreamHead) => {
        socket.write(`HTTP/1.1 ${response.statusCode} ${response.statusMessage}\r\n`);
        for (let position = 0; position < response.rawHeaders.length; position += 2)
            socket.write(`${response.rawHeaders[position]}: ${response.rawHeaders[position + 1]}\r\n`);
        socket.write("\r\n");
        if (upstreamHead.length) socket.write(upstreamHead);
        if (head.length) upstreamSocket.write(head);
        socket.on("error", () => upstreamSocket.destroy());
        upstreamSocket.on("error", () => socket.destroy());
        socket.pipe(upstreamSocket).pipe(socket);
    });
    upstream.on("response", response => {
        socket.end(`HTTP/1.1 ${response.statusCode} ${response.statusMessage}\r\nConnection: close\r\n\r\n`);
        response.resume();
    });
    socket.on("error", () => upstream.destroy());
    upstream.on("error", () => socket.destroy());
    upstream.end();
});
server.listen(port, "127.0.0.1", () => process.stdout.write("Tonni http://localhost:" + port + "\n"));
