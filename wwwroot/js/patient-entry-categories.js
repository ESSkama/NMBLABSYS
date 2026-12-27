(() => {
    'use strict';
    const category = document.getElementById('entryCategory');
    const entry = document.querySelector('[data-category-entry]');
    const status = document.getElementById('entry-status');
    if (!category || !entry) return;
    const options = Array.from(entry.options).filter(option => option.value);
    const previous = entry.value;
    function filter(selected = '') {
        entry.replaceChildren(new Option('Select entry', ''));
        const matching = options.filter(option => option.dataset.categoryId === category.value);
        matching.forEach(option => entry.add(option));
        entry.disabled = !category.value || !matching.length;
        entry.value = matching.some(option => option.value === selected) ? selected : '';
        status.textContent = !category.value ? 'Select a category first.' :
            matching.length ? '' : 'No active entries are available in this category. Contact the administrator.';
    }
    category.addEventListener('change', () => {
        filter();
        entry.dispatchEvent(new Event('change')); // Clear existing descriptions/reactions/medication defaults.
    });
    filter(previous); // Preserve selections and entered patient details after validation errors.
})();
