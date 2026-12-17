const importForm = document.querySelector("[data-climate-import]");
if (importForm) {
    const type = importForm.querySelector("[data-source-kind]");
    const text = importForm.querySelector("[data-source-text]");
    const file = importForm.querySelector("[data-source-file]");
    const upload = file.querySelector("input");
    const hint = importForm.querySelector("[data-source-hint]");
    const voice = importForm.querySelector("[data-voice-controls]");
    const start = importForm.querySelector("[data-record-start]");
    const stop = importForm.querySelector("[data-record-stop]");
    const status = importForm.querySelector("[data-record-status]");
    const formats = {
        Planilha: [".csv,.xlsx", "Use o cabeçalho do modelo e até 100 registros por arquivo de até 2 MB."],
        Foto: [".png,.jpg,.jpeg,.webp", "Escolha uma fotografia nítida de até 8 MB."],
        "Áudio": [".wav,.mp3,.m4a,.ogg,.webm", "Envie ou grave até 3 minutos de áudio em português, com até 8 MB."],
        PDF: [".pdf", "Envie um PDF de até 10 páginas e 8 MB."]
    };
    let recorder;
    let recordingTimer;
    function showFields() {
        const options = formats[type.value];
        text.hidden = Boolean(options);
        text.querySelector("textarea").disabled = Boolean(options);
        file.hidden = !options;
        upload.disabled = !options;
        upload.accept = options?.[0] ?? "";
        hint.textContent = options?.[1] ?? "Preencha um campo por linha. Separe os registros com uma linha em branco.";
        voice.hidden = type.value !== "Áudio" || !window.MediaRecorder || !navigator.mediaDevices?.getUserMedia;
    }
    type.addEventListener("change", () => {
        if (recorder?.state === "recording") recorder.stop();
        upload.value = "";
        showFields();
    });
    start.addEventListener("click", async () => {
        if (!MediaRecorder.isTypeSupported("audio/webm")) {
            status.textContent = "Este navegador permite enviar um áudio já gravado.";
            return;
        }
        let stream;
        try {
            start.disabled = true;
            stream = await navigator.mediaDevices.getUserMedia({ audio: true });
            if (type.value !== "Áudio") { stream.getTracks().forEach(track => track.stop()); start.disabled = false; return; }
            const chunks = [];
            recorder = new MediaRecorder(stream, { mimeType: "audio/webm" });
            recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
            recorder.onstop = () => {
                clearTimeout(recordingTimer);
                stream.getTracks().forEach(track => track.stop());
                start.disabled = false;
                stop.hidden = true;
                if (type.value !== "Áudio" || chunks.length === 0) { status.textContent = ""; return; }
                const data = new DataTransfer();
                data.items.add(new File(chunks, "gravacao-climatizacao.webm", { type: "audio/webm" }));
                upload.files = data.files;
                status.textContent = "Gravação pronta para gerar a prévia.";
            };
            recorder.start();
            recordingTimer = setTimeout(() => { if (recorder.state === "recording") recorder.stop(); }, 175_000);
            stop.hidden = false;
            status.textContent = "Gravando áudio.";
        } catch {
            stream?.getTracks().forEach(track => track.stop());
            start.disabled = false;
            status.textContent = "O microfone está indisponível. Você pode enviar um áudio já gravado.";
        }
    });
    stop.addEventListener("click", () => { if (recorder?.state === "recording") recorder.stop(); });
    importForm.addEventListener("submit", event => {
        if (recorder?.state !== "recording") return;
        event.preventDefault();
        status.textContent = "Pare a gravação para gerar a prévia.";
    });
    showFields();
}

const corrections = document.querySelector("[data-import-corrections]");
const confirmation = document.querySelector("[data-import-confirmation]");
if (corrections && confirmation) {
    corrections.addEventListener("input", () => {
        confirmation.querySelector('button[type="submit"]').disabled = true;
        confirmation.querySelector("[data-import-review-status]").hidden = false;
    });
}
