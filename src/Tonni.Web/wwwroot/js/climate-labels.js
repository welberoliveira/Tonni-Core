document.querySelector("[data-print-equipment-labels]")?.addEventListener("click", () => window.print());

const scanInput = document.querySelector("[data-scan-label]");
const scanStatus = document.getElementById("resultado-etiqueta");
const scanToken = document.querySelector("[data-label-code] [name=__RequestVerificationToken]");

scanInput?.addEventListener("change", async () => {
    const file = scanInput.files[0];
    if (!file) return;
    if (file.size > 20 * 1024 * 1024) {
        scanStatus.textContent = "Escolha uma imagem de até 20 MB.";
        scanInput.value = "";
        return;
    }

    scanStatus.textContent = "Lendo etiqueta…";
    scanInput.disabled = true;
    const source = URL.createObjectURL(file);
    try {
        const image = new Image();
        image.src = source;
        await image.decode();
        const limit = Number(scanInput.dataset.imageLimit);
        const scale = Math.min(1, limit / Math.max(image.naturalWidth, image.naturalHeight));
        const canvas = document.createElement("canvas");
        canvas.width = Math.round(image.naturalWidth * scale);
        canvas.height = Math.round(image.naturalHeight * scale);
        if (canvas.width < 32 || canvas.height < 32) {
            scanStatus.textContent = "A imagem é pequena demais para ler a etiqueta.";
            return;
        }
        const context = canvas.getContext("2d", { alpha: false });
        context.fillStyle = "#fff";
        context.fillRect(0, 0, canvas.width, canvas.height);
        context.drawImage(image, 0, 0, canvas.width, canvas.height);
        const rgba = context.getImageData(0, 0, canvas.width, canvas.height).data;
        const pixels = new Uint8Array(canvas.width * canvas.height);
        for (let index = 0; index < pixels.length; index++) {
            const pixel = index * 4;
            pixels[index] = (77 * rgba[pixel] + 150 * rgba[pixel + 1] + 29 * rgba[pixel + 2]) >> 8;
        }
        const response = await fetch(scanInput.dataset.scanLabel, {
            method: "POST",
            cache: "no-store",
            headers: {
                "Content-Type": "application/octet-stream",
                "X-Tonni-CSRF": scanToken.value,
                "X-Tonni-Largura": String(canvas.width),
                "X-Tonni-Altura": String(canvas.height)
            },
            body: pixels
        });
        const result = await response.json();
        if (response.ok) window.location.assign(result.url);
        else scanStatus.textContent = result.title ?? "A etiqueta não pôde ser lida. Tente outra imagem ou informe o código impresso.";
    } catch {
        scanStatus.textContent = "A imagem não pôde ser lida. Tente outra foto ou informe o código impresso.";
    } finally {
        URL.revokeObjectURL(source);
        scanInput.value = "";
        scanInput.disabled = false;
    }
});
