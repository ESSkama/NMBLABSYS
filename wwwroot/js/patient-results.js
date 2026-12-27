(() => {
    const table = document.getElementById('patient-requests');
    if (!table) return;
    const rows = [...table.querySelectorAll('[data-request-row]')];
    const search = document.getElementById('request-search');
    const status = document.getElementById('request-status');
    const filter = () => {
        const term = search.value.trim().toLocaleLowerCase();
        rows.forEach(row => { row.hidden = !row.dataset.search.toLocaleLowerCase().includes(term) || (status.value !== '' && row.dataset.status !== status.value); });
        document.getElementById('request-empty').hidden = rows.some(row => !row.hidden);
        document.getElementById('request-empty-text').textContent = rows.length ? 'No test requests match your filters.' : 'No test requests have been added yet.';
    };
    search.addEventListener('input', filter);
    status.addEventListener('change', filter);
    document.getElementById('clear-request-filters').addEventListener('click', () => { search.value = ''; status.value = ''; filter(); search.focus(); });
    const modalElement = document.getElementById('patient-result-modal');
    if (!window.bootstrap?.Modal) return; // Ordinary links still work without the modal library.
    const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
    const body = document.getElementById('patient-result-modal-body');
    let pending;
    modalElement.addEventListener('hidden.bs.modal', () => { pending?.abort(); body.replaceChildren(); });
    table.querySelectorAll('[data-result-link]').forEach(link => link.addEventListener('click', async event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
        event.preventDefault();
        pending?.abort();
        const request = new AbortController();
        pending = request;
        body.textContent = 'Loading released results…';
        modal.show();
        try {
            const response = await fetch(link.href, { headers: { 'X-Requested-With': 'XMLHttpRequest' }, credentials: 'same-origin', cache: 'no-store', signal: request.signal });
            if (!response.ok || response.redirected) throw new Error('Results unavailable');
            const html = await response.text();
            if (request.signal.aborted) return;
            const parsed = new DOMParser().parseFromString(html, 'text/html');
            const content = parsed.querySelector('[data-released-results]');
            if (!content) throw new Error('Unexpected response');
            body.replaceChildren(document.importNode(content, true));
        } catch (error) {
            if (error.name === 'AbortError') return;
            body.textContent = 'These results could not be loaded. They may no longer be available. ';
            const fallback = document.createElement('a');
            fallback.href = link.href;
            fallback.className = 'hr-button';
            fallback.textContent = 'Open results page';
            body.append(fallback);
        }
    }));
})();
