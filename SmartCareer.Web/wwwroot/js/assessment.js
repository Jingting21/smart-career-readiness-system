(() => {
    const form = document.querySelector('form[data-auto-save="true"]');
    if (!form) return;

    const status = form.querySelector('[data-save-status]');
    const retry = form.querySelector('[data-retry]');
    const reload = form.querySelector('[data-reload]');
    const choices = form.querySelector('fieldset');
    const actions = form.querySelector('.assessment-actions');
    const continueButton = form.querySelector('[data-continue]');
    let busy = false;
    let stale = false;

    // Keep the native Next button until all enhancement handlers are installed.

    function lock(value) {
        busy = value;
        choices.inert = value;
        actions.inert = value;
        document.querySelectorAll?.('[data-exit]').forEach(link => { link.inert = value; });
        form.setAttribute('aria-busy', String(value));
    }

    async function save() {
        if (busy || stale) return;
        const selected = form.querySelector('input[name="response"]:checked');
        if (!selected) return;
        const body = new FormData(form);
        body.set('command', 'next');
        const expected = Number(body.get('revision')) + 1;
        lock(true);
        continueButton.hidden = true;
        retry.hidden = true;
        reload.hidden = true;
        status.textContent = 'Saving your answer…';
        const timeout = new AbortController();
        const timer = setTimeout(() => timeout.abort(), 20000);
        try {
            const result = await fetch(form.action, {
                method: 'POST',
                body,
                headers: { 'X-Assessment-Save': '1' },
                credentials: 'same-origin',
                redirect: 'error',
                signal: timeout.signal
            });
            if (result.status === 409 || result.status === 404) {
                stale = true;
                status.textContent = 'This assessment changed. Reload your saved progress before continuing.';
                reload.hidden = false;
                return;
            }
            if (!result.ok) throw new Error('Save failed');
            const receipt = await result.json();
            if (receipt.saved !== true || receipt.revision !== expected) throw new Error('Invalid receipt');
            status.textContent = 'Saved';
            window.location.replace(window.location.href);
        } catch {
            lock(false);
            status.textContent = 'We could not confirm your answer was saved. Try again or reload your saved progress.';
            retry.hidden = false;
            reload.hidden = false;
            retry.focus();
        } finally {
            clearTimeout(timer);
        }
    }

    choices.addEventListener('change', event => {
        if (event.target.name === 'response') save();
    });
    choices.addEventListener('click', event => {
        if (event.target.name === 'response' && event.target.checked) save();
    });
    retry.addEventListener('click', save);
    form.addEventListener('submit', event => {
        if (busy || stale || event.submitter === continueButton) {
            event.preventDefault();
            if (!busy && !stale) save();
        }
    });
    window.addEventListener('pageshow', event => {
        if (event.persisted) window.location.reload();
    });
    continueButton.hidden = !form.querySelector('input[name="response"]:checked');
})();
