(() => {
    'use strict';
    const choices = { "form": ["Tablet", "Capsule", "Liquid", "Syrup", "Injection", "Cream", "Ointment", "Drops", "Inhaler", "Suppository"], "frequency": ["Once daily", "Twice daily", "Three times daily", "Four times daily", "Every 4 hours", "Every 6 hours", "Every 8 hours", "As needed", "Weekly", "Monthly", "As prescribed"], "timing": ["With meals", "Before meals", "After meals", "On empty stomach", "Morning", "Evening", "Before bed", "Morning & evening", "As needed", "Any time", "As prescribed"] };
    function valid(value, kind) {
        if (value === '') return true;
        const text = value.trim();
        if (!text) return true; // Required owns mandatory values.
        if (['name', 'place', 'text', 'capital'].includes(kind)) {
            const firstLetter = text.match(/\p{L}/u);
            if (!firstLetter || !/^[\p{Lu}\p{Lt}]$/u.test(firstLetter[0])) return false;
        }
        if (kind === 'text' || kind === 'capital') return true;
        if (kind === 'place') return /^(?=.*[\p{L}])[\p{L}\p{M} .,'’()\-]+$/u.test(text);
        if (kind === 'name') return /^(?=.*[\p{L}])[\p{L}\p{M}0-9 .,'’()/&+%\-]+$/u.test(text);
        if (kind === 'strength') return new RegExp("^[0-9]+(?:[.,][0-9]+)?\\s*(?:micrograms?|milligrams?|mcg|ug|\u00b5g|\u03bcg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|%)(?:\\s*/\\s*(?:[0-9]+(?:[.,][0-9]+)?\\s*)?(?:micrograms?|milligrams?|mcg|ug|\u00b5g|\u03bcg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|tablet|capsule|dose|patch|actuation))?(?:\\s*\\+\\s*[0-9]+(?:[.,][0-9]+)?\\s*(?:micrograms?|milligrams?|mcg|ug|\u00b5g|\u03bcg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|%)(?:\\s*/\\s*(?:[0-9]+(?:[.,][0-9]+)?\\s*)?(?:micrograms?|milligrams?|mcg|ug|\u00b5g|\u03bcg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|tablet|capsule|dose|patch|actuation))?)*$", 'i').test(text)
            && (text.match(/[0-9]+(?:[.,][0-9]+)?/g) || []).every(n => Number(n.replace(',', '.')) > 0);
        return (choices[kind] || []).some(x => x.toLowerCase() === text.toLowerCase());
    }
    if (window.jQuery && jQuery.validator && jQuery.validator.unobtrusive) {
        jQuery.validator.addMethod('adminfield', function (value, element, kind) { return this.optional(element) || valid(value, kind); });
        jQuery.validator.unobtrusive.adapters.addSingleVal('adminfield', 'kind');
        jQuery.validator.unobtrusive.parse(document);
    }
    const named = {
        ConditionName: 'name', AllergyName: 'name', MedicationName: 'name', CategoryName: 'name',
        SuburbName: 'name', CityName: 'place', ProvinceName: 'capital', FirstName: 'capital', LastName: 'capital',
        Description: 'text', CommonReactions: 'text', CommonSideEffects: 'text', Strength: 'strength', DosageForm: 'form', Frequency: 'frequency', Timing: 'timing'
    };
    const messages = {
        name: 'The first letter must be uppercase. Use letters, numbers and common name punctuation.',
        capital: 'The first letter must be uppercase.',
        text: 'Enter text containing letters, with its first letter uppercase.',
        place: 'The first letter must be uppercase. Use letters and common place-name punctuation.', strength: 'Use a positive amount and recognised units, e.g. 500 mg, 10 mg/5 mL or 5%.',
        form: 'Select an available dosage form.', frequency: 'Select an available frequency.', timing: 'Select an available timing.'
    };
    function check(el) {
        if (!el.name || el.disabled || el.type === 'hidden' || el.readOnly) return;
        const name = el.name.split('.').pop();
        const kind = el.dataset.valAdminfieldKind || named[name];
        if (!kind && !['PostalCode', 'PostalCodesText', 'ProvinceCode', 'PhoneNumber'].includes(name)) return;
        const value = el.value.trim();
        el.setCustomValidity('');
        if ((el.required || el.dataset.valRequired) && !value) {
            el.setCustomValidity(el.dataset.valRequired || 'This field is required.');
            return;
        }
        if (!value) return;
        if (el.maxLength > 0 && el.value.length > el.maxLength) {
            el.setCustomValidity(`Use no more than ${el.maxLength} characters.`);
            return;
        }
        if (kind) el.setCustomValidity(valid(el.value, kind) ? '' : messages[kind]);
        if (name === 'PostalCode') el.setCustomValidity(/^[0-9]{4}$/.test(value) ? '' : 'Enter exactly four postal-code digits.');
        if (name === 'PostalCodesText') el.setCustomValidity(/^[0-9]{4}(?:[\s,;]+[0-9]{4})*$/.test(value) ? '' : 'Enter four-digit postal codes, separated by commas or new lines.');
        if (name === 'ProvinceCode') el.setCustomValidity(/^[A-Za-z]{2,5}$/.test(value) ? '' : 'Enter two to five letters, for example EC or KZN.');
        if (name === 'PhoneNumber') el.setCustomValidity(/^0[0-9]{9}$/.test(value) ? '' : 'Enter exactly 10 digits starting with 0.');
        if (['FirstName', 'LastName'].includes(name) && !/^[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ '’\-]*$/.test(value))
            el.setCustomValidity('Use letters, spaces, apostrophes or hyphens for the name.');
    }
    // Keep native validation and raw modal inputs aligned with annotated Razor inputs.
    document.querySelectorAll('form[method="post"] input, form[method="post"] textarea, form[method="post"] select').forEach(el => {
        if (el.dataset.valRequired && !['checkbox', 'radio', 'hidden'].includes(el.type)) el.required = true;
        if (['FirstName', 'LastName', 'CategoryName', 'ConditionName', 'AllergyName', 'MedicationName', 'CityName', 'SuburbName', 'ProvinceName', 'Description', 'CommonReactions', 'CommonSideEffects'].includes(el.name))
            el.setAttribute('autocapitalize', 'sentences');
    });
    document.addEventListener('input', e => { if (e.target.matches('input,select,textarea')) check(e.target); });
    document.addEventListener('change', e => { if (e.target.matches('input,select,textarea')) check(e.target); });
    document.addEventListener('submit', e => {
        if (!e.target.matches('form') || e.target.method.toLowerCase() !== 'post') return;
        e.target.querySelectorAll('input,select,textarea').forEach(check);
        if (!e.target.checkValidity()) { e.preventDefault(); e.stopImmediatePropagation(); e.target.reportValidity(); }
    }, true);
    document.addEventListener('reset', e => { setTimeout(() => e.target.querySelectorAll('input,select,textarea').forEach(el => el.setCustomValidity('')), 0); });
    // Exposed only in CommonJS for the standalone format-rule checks.
    if (typeof module !== 'undefined') module.exports = { valid, check };
})();
