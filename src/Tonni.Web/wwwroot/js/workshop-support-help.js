(() => {
    const speech = window.speechSynthesis;
    if (!speech || typeof window.SpeechSynthesisUtterance !== 'function') return;

    for (const pane of document.querySelectorAll('[data-workshop-reading]')) {
        const button = pane.querySelector('[data-reading-button]');
        const text = pane.querySelector('[data-reading-text]');
        const status = pane.querySelector('[data-reading-status]');
        if (!button || !text || !status) continue;
        button.hidden = false;
        let current;

        function finish(utterance, unavailable = false) {
            if (current !== utterance) return;
            current = null;
            button.textContent = 'Ouvir ajuda';
            status.textContent = unavailable ? 'Leitura em voz alta indisponível. Consulte o texto acima.' : '';
        }

        function stop() {
            if (!current) return;
            finish(current);
            speech.cancel();
        }

        button.addEventListener('click', () => {
            if (current) {
                stop();
                return;
            }

            const utterance = new SpeechSynthesisUtterance(text.textContent.trim());
            const voices = speech.getVoices();
            const portuguese = voices.filter(voice => voice.lang.toLowerCase().split('-')[0] === 'pt');
            utterance.lang = 'pt-BR';
            utterance.voice = portuguese.find(voice => voice.localService && voice.lang.toLowerCase() === 'pt-br')
                ?? portuguese.find(voice => voice.localService)
                ?? portuguese.find(voice => voice.lang.toLowerCase() === 'pt-br')
                ?? portuguese[0] ?? null;
            current = utterance;
            if (voices.length && !utterance.voice) {
                finish(utterance, true);
                return;
            }

            utterance.onend = () => finish(utterance);
            utterance.onerror = () => finish(utterance, true);
            button.textContent = 'Parar leitura';
            status.textContent = 'Leitura em andamento.';
            try { speech.speak(utterance); }
            catch { finish(utterance, true); }
        });

        pane.addEventListener('toggle', () => { if (!pane.open) stop(); });
        window.addEventListener('pagehide', stop);
    }
})();
