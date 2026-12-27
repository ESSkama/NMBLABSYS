(() => {
    'use strict';
    const start = document.getElementById('StartDate');
    const days = document.getElementById('CourseDays');
    const output = document.getElementById('course-end');
    if (!start || !days || !output) return;
    function update() {
        if (!days.value) { output.textContent = 'Ongoing medication: no end date.'; return; }
        if (!start.value || !/^[0-9]+$/.test(days.value) || Number(days.value) < 1) {
            output.textContent = 'Choose a start date and enter a positive whole number of days.'; return;
        }
        const date = new Date(start.value + 'T00:00:00Z');
        date.setUTCDate(date.getUTCDate() + Number(days.value) - 1);
        if (!Number.isFinite(date.getTime()) || date.getUTCFullYear() > 9999) {
            output.textContent = 'This course is too long for the selected start date.'; return;
        }
        output.textContent = 'End date: ' + new Intl.DateTimeFormat('en-GB', {
            day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC'
        }).format(date) + '. The start date counts as day 1.';
    }
    start.addEventListener('input', update);
    days.addEventListener('input', update);
    update();
})();
