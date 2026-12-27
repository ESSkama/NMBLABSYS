(function ($) {
    'use strict';
    if (!$ || !$.validator || !$.validator.unobtrusive) return;
    $.validator.addMethod('patientprofile', function (value, element, kind) {
        if (this.optional(element) || !value.trim()) return true;
        if (kind === 'name') return /^[\p{L}][\p{L}\p{M} '’\-]*$/u.test(value.trim());
        if (kind === 'clinician') return /^[\p{L}][\p{L}\p{M} .’'\-]*$/u.test(value.trim());
        if (kind === 'street') return /[\p{L}0-9]/u.test(value) && !/\p{Cc}/u.test(value);
        return false;
    });
    $.validator.unobtrusive.adapters.addSingleVal('patientprofile', 'kind');
    // These rules apply only to the editable patient profile, not other role forms.
    $(function () {
        var form = $('#profile-form');
        if (!form.length) return;
        var id = form.find('[name="IDNumber"]'), dob = form.find('[name="DOB"]');
        if (!id.length || !dob.length) return;
        $.validator.addMethod('patientbirthdate', function (value) {
            if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
            var year = Number(value.slice(0, 4)), month = Number(value.slice(5, 7)), day = Number(value.slice(8, 10));
            var date = new Date(0);
            date.setUTCHours(0, 0, 0, 0);
            date.setUTCFullYear(year, month - 1, day);
            return year > 0 && date.getUTCFullYear() === year && date.getUTCMonth() === month - 1
                && date.getUTCDate() === day && value <= dob.attr('max');
        }, 'Choose a valid date of birth on or before today.');
        $.validator.addMethod('patientidbirthmatch', function (value) {
            var date = dob.val();
            if (!date || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return true;
            return /^[0-9]{13}$/.test(value) && value.slice(0, 6) === date.slice(2).replace(/-/g, '');
        }, 'The first six ID digits must match your date of birth in YYMMDD format.');
        id.rules('add', { patientidbirthmatch: true });
        dob.rules('add', { patientbirthdate: true });
        dob.on('change', function () { dob.valid(); if (id.val()) id.valid(); });
        id.on('input', function () {
            var value = id.val();
            if (!/^[0-9]{6,13}$/.test(value)) return;
            var prefix = value.slice(0, 6), existing = dob.val();
            // Preserve an existing matching full date, including its century.
            if (existing && existing.slice(2).replace(/-/g, '') === prefix) return;
            var today = dob.attr('max'), year = Number(prefix.slice(0, 2));
            var fullYear = year <= Number(today.slice(2, 4)) ? 2000 + year : 1900 + year;
            var candidate = fullYear + '-' + prefix.slice(2, 4) + '-' + prefix.slice(4, 6);
            var date = new Date(candidate + 'T00:00:00Z');
            if (!Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === candidate && candidate <= today) {
                dob.val(candidate);
                dob.valid();
            }
        });
        id.on('change', function () { id.valid(); });
    });
})(window.jQuery);
