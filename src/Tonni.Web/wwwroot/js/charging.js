(() => {
    const scope = document.querySelector(".ev-scope");
    if (!scope) return;
    for (const table of scope.querySelectorAll("table")) {
        const labels = [...table.tHead.rows[0].cells].map(cell => cell.textContent);
        for (const row of table.tBodies[0].rows)
            for (const cell of row.cells) cell.dataset.label = labels[cell.cellIndex];
        table.classList.add("ev-mobile");
    }
    scope.querySelector("[data-ev-print]")?.addEventListener("click", () => window.print());
    const cards = scope.querySelector("[data-ev-points]");
    if (!cards) return;
    const message = scope.querySelector("[data-ev-message]");
    scope.querySelector("[data-ev-reload]").addEventListener("click", () => location.reload());
    const wide = scope.querySelector("[data-ev-wide]");
    wide.hidden = !document.fullscreenEnabled;
    wide.addEventListener("click", async () => {
        try {
            if (document.fullscreenElement) await document.exitFullscreen();
            else await scope.requestFullscreen();
        } catch { message.textContent = "O navegador não permitiu tela cheia."; }
    });
    document.addEventListener("fullscreenchange", () => wide.textContent = document.fullscreenElement ? "Sair da tela cheia" : "Tela cheia");
    const readPoints = () => [...cards.children].filter(card => card.dataset.lat && card.dataset.lon).map(card =>
        ({card, lat: Number(card.dataset.lat), lon: Number(card.dataset.lon)}));
    let points = readPoints(), position;
    const locate = scope.querySelector("[data-ev-locate]");
    locate.disabled = !points.length || !navigator.geolocation;
    function orderByDistance(coords) {
        const rad = degrees => degrees * Math.PI / 180;
        for (const point of points) {
            const half = Math.sin(rad(point.lat - coords.latitude)/2)**2 + Math.cos(rad(coords.latitude)) *
                Math.cos(rad(point.lat)) * Math.sin(rad(point.lon - coords.longitude)/2)**2;
            point.distance = 12742 * Math.asin(Math.min(1, Math.sqrt(half)));
            point.card.querySelector("[data-distance]").textContent = " · " + point.distance.toLocaleString("pt-BR",{maximumFractionDigits:1}) + " km";
        }
        cards.prepend(...points.sort((a,b) => a.distance - b.distance).map(point => point.card));
    }
    const auto = scope.querySelector("[data-ev-auto]");
    if (auto) {
        const night = scope.querySelector("[data-ev-night]");
        const status = scope.querySelector("[data-ev-status]");
        const summary = scope.querySelector("[data-ev-summary]");
        const toggle = (button, on) => button.setAttribute("aria-pressed", String(on));
        night.addEventListener("click", () => toggle(night, scope.classList.toggle("ev-night")));
        let timer, request;
        function stop() {
            clearInterval(timer);
            request?.abort();
            request = timer = undefined;
            toggle(auto, false);
        }
        async function refresh() {
            if (request || document.hidden || cards.contains(document.activeElement)) return;
            const active = request = new AbortController();
            const timeout = setTimeout(() => active.abort(), 12000);
            try {
                const response = await fetch(location.href, {cache:"no-store", redirect:"error", signal:active.signal});
                if (!response.ok) throw new Error();
                const doc = new DOMParser().parseFromString(await response.text(),"text/html");
                if (request !== active) return;
                const fresh = doc.querySelector("[data-ev-auto]");
                if (!fresh || fresh.dataset.evAuto !== auto.dataset.evAuto) {
                    stop();
                    status.textContent = "O acesso ou a filial mudou. Recarregue o painel.";
                    return;
                }
                const list = doc.querySelector("[data-ev-points]");
                const metrics = doc.querySelector("[data-ev-summary]");
                if (!list || !metrics) throw new Error();
                if (cards.contains(document.activeElement)) return;
                summary.replaceChildren(...metrics.children);
                cards.replaceChildren(...list.children);
                points = readPoints();
                locate.disabled = !points.length || !navigator.geolocation;
                if (position) orderByDistance(position);
                else message.textContent = doc.querySelector("[data-ev-message]").textContent;
                status.dataset.lastUpdate = Date.now();
                status.textContent = "Painel atualizado às " + new Date().toLocaleTimeString("pt-BR") + ".";
            } catch {
                if (request === active) status.textContent = "Sem atualização. Os últimos dados foram mantidos. Nova tentativa em 30 segundos.";
            } finally {
                clearTimeout(timeout);
                if (request === active) request = undefined;
            }
        }
        auto.addEventListener("click", () => {
            if (timer) {
                stop();
                status.textContent = "Atualização automática pausada.";
            } else {
                toggle(auto, true);
                status.textContent = "Atualização automática a cada 30 segundos.";
                timer = setInterval(refresh, 30000);
                refresh();
            }
        });
        document.addEventListener("visibilitychange", () => { if (timer && !document.hidden) refresh(); });
        window.addEventListener("pagehide", stop);
    }
    locate.addEventListener("click", () => {
        message.textContent = "Consultando a localização neste dispositivo…";
        navigator.geolocation.getCurrentPosition(({coords}) => {
            position = coords;
            orderByDistance(coords);
            message.textContent = "Distância em linha reta. Estações sem coordenadas aparecem por último.";
        }, () => message.textContent = "Localização indisponível. Use os filtros de estação e endereço.", {timeout:10000});
    });
    const plot = scope.querySelector("[data-ev-map]");
    if (!plot || !points.length) return;
    plot.parentElement.hidden = false;
    const stations = [...new Map(points.map(p => [p.card.dataset.station,p])).values()];
    const span = key => {
        const values = stations.map(p => p[key]);
        const low = Math.min(...values), delta = Math.max(...values) - low;
        return value => delta ? 20 + (value - low) / delta * 60 : 50;
    };
    const x = span("lon"), y = span("lat");
    for (const {card,lat,lon} of stations) {
        const link = document.createElement("a");
        link.href = "#" + card.id;
        link.textContent = link.title = card.querySelector("h2").textContent;
        link.style.left = x(lon) + "%";
        link.style.top = 100 - y(lat) + "%";
        plot.append(link);
    }
})();
