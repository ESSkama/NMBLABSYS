/* ============================================================
   consent-reference.js
   Thin client helper for the Consent subsystem.

   Responsibilities (ONLY these):
     1. Load GrantAccess / ManageAccess partials into #consentEditor
     2. Toggle select-all checkboxes within a request group
     3. Update selection badges (Full Access / Partial / count)
     4. Submit the editor form via fetch, then reload on success

   NOT responsible for:
     - Storing state (that's the server's job)
     - Rendering the main table (Razor does that)
     - Any localStorage / sessionStorage usage
   ============================================================ */
(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        initEditorModal();
        initSelectAllToggles();
        initEditorFormSubmission();
    });

    /* --------------------------------------------------------
       1. Load editor partials into the #consentEditor modal
       -------------------------------------------------------- */
    function initEditorModal() {
        var triggers = document.querySelectorAll('[data-consent-editor]');
        if (!triggers.length) return;

        var editorEl = document.getElementById('consentEditor');
        if (!editorEl) return;

        var bodyEl = document.getElementById('consentEditorBody');
        var titleEl = document.getElementById('consentEditorTitle');
        var modal = bootstrap.Modal.getOrCreateInstance(editorEl);

        triggers.forEach(function (trigger) {
            trigger.addEventListener('click', function (e) {
                e.preventDefault();

                var url = trigger.getAttribute('href');
                var title = trigger.getAttribute('data-consent-title') || 'Manage Test Access';
                if (!url) return;

                // Reset title, show loading state
                if (titleEl) titleEl.innerHTML = '<i class="fas fa-user-shield"></i> ' + title;
                if (bodyEl) bodyEl.innerHTML = '<div class="text-center py-5">'
                    + '<i class="fas fa-spinner fa-spin fa-2x" style="color:#A31F34"></i>'
                    + '<p class="consent-muted mt-3">Loading…</p>'
                    + '</div>';

                modal.show();

                fetch(url, {
                    headers: { 'X-Requested-With': 'XMLHttpRequest' },
                    credentials: 'same-origin'
                })
                    .then(function (response) {
                        if (!response.ok) throw new Error('Failed to load (' + response.status + ')');
                        return response.text();
                    })
                    .then(function (html) {
                        bodyEl.innerHTML = html;

                        // Re-run select-all wiring for the freshly injected form
                        initSelectAllToggles();
                        initEditorFormSubmission();
                    })
                    .catch(function (err) {
                        bodyEl.innerHTML = '<div class="alert-danger p-3 rounded">'
                            + '<i class="fas fa-exclamation-triangle me-2"></i>'
                            + 'Could not load the form. Please try again.'
                            + '</div>';
                        console.error('[consent-editor]', err);
                    });
            });
        });
    }

    /* --------------------------------------------------------
       2. Select-all checkbox per request group
       -------------------------------------------------------- */
    function initSelectAllToggles() {
        var groups = document.querySelectorAll('.consent-restored [data-consent-group]');

        groups.forEach(function (group) {
            // Skip if already wired
            if (group.dataset.consentWired === '1') return;
            group.dataset.consentWired = '1';

            var master = group.querySelector('[data-select-group]');
            var checkboxes = group.querySelectorAll('.consent-test-checkbox');
            var badge = group.querySelector('[data-selection-badge]');

            if (!master || !checkboxes.length) return;

            // Master toggle — check/uncheck all children
            master.addEventListener('change', function () {
                checkboxes.forEach(function (cb) { cb.checked = master.checked; });
                updateBadge(group, checkboxes, badge);
            });

            // Child toggle — sync master and badge
            checkboxes.forEach(function (cb) {
                cb.addEventListener('change', function () {
                    var checkedCount = Array.prototype.filter.call(checkboxes, function (c) { return c.checked; }).length;
                    master.checked = checkedCount === checkboxes.length;
                    master.indeterminate = checkedCount > 0 && checkedCount < checkboxes.length;
                    updateBadge(group, checkboxes, badge);
                });
            });

            // Initial state
            updateBadge(group, checkboxes, badge);
        });
    }

    function updateBadge(group, checkboxes, badge) {
        if (!badge) return;

        var total = checkboxes.length;
        var checked = Array.prototype.filter.call(checkboxes, function (c) { return c.checked; }).length;

        if (checked === 0) {
            badge.className = 'permission-badge';
            badge.textContent = '';
        } else if (checked === total) {
            badge.className = 'permission-badge permission-full';
            badge.textContent = 'Full Access';
        } else {
            badge.className = 'permission-badge permission-partial';
            badge.textContent = 'Partial (' + checked + '/' + total + ')';
        }
    }

    /* --------------------------------------------------------
       3. Submit editor form via fetch, then reload the page
       -------------------------------------------------------- */
    function initEditorFormSubmission() {
        var forms = document.querySelectorAll('form.consent-restored[data-consent-selection], .consent-restored form[data-consent-selection]');

        forms.forEach(function (form) {
            if (form.dataset.consentSubmitWired === '1') return;
            form.dataset.consentSubmitWired = '1';

            form.addEventListener('submit', function (e) {
                e.preventDefault();
                if (form.dataset.saving === '1' || !form.reportValidity()) return;
                form.dataset.saving = '1';
                form.setAttribute('aria-busy', 'true');

                var submitBtn = form.querySelector('button[type="submit"]');
                if (submitBtn) {
                    submitBtn.disabled = true;
                    var original = submitBtn.innerHTML;
                    submitBtn.dataset.originalHtml = original;
                    submitBtn.innerHTML = '<i class="fas fa-spinner fa-spin"></i> Saving…';
                }

                var formData = new FormData(form);

                fetch(form.action, {
                    method: 'POST',
                    body: formData,
                    credentials: 'same-origin',
                    headers: { 'X-Requested-With': 'XMLHttpRequest' }
                })
                    .then(async function (response) {
                        // Authentication redirects are navigation, not successful consent saves.
                        if (response.redirected) { window.location.assign(response.url); return; }
                        if (!response.ok) throw new Error('Save failed (' + response.status + ')');
                        var contentType = response.headers.get('content-type') || '';
                        if (contentType.indexOf('application/json') !== -1) {
                            var result = await response.json();
                            if (result.success !== true || !result.redirectUrl) throw new Error('Unexpected response');
                            window.location.assign(result.redirectUrl);
                            return;
                        }
                        // HTTP 200 HTML is the form with server validation errors; keep it visible.
                        var html = await response.text();
                        var wrapper = document.createElement('div');
                        wrapper.innerHTML = html;
                        var replacement = wrapper.querySelector('form[data-consent-selection]');
                        if (!replacement) throw new Error('Unexpected form response');
                        form.replaceWith(replacement);
                        initSelectAllToggles();
                        initEditorFormSubmission();
                        var errors = replacement.querySelector('.validation-summary-errors');
                        if (errors) { errors.setAttribute('tabindex', '-1'); errors.focus(); }
                    })
                    .catch(function (err) {
                        console.error('[consent-editor-submit]', err);
                        form.dataset.saving = '0';
                        form.removeAttribute('aria-busy');
                        if (submitBtn) {
                            submitBtn.disabled = false;
                            submitBtn.innerHTML = submitBtn.dataset.originalHtml || 'Save Changes';
                        }
                        alert('We could not confirm whether the changes were saved. Refresh and check the permissions before trying again.');
                    });
            });
        });
    }
})();