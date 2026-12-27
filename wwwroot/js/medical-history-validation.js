(function ($) {
    'use strict';
    if (!$ || !$.validator || !$.validator.unobtrusive) return;
    const frequencies = ['Once daily', 'Twice daily', 'Three times daily', 'Four times daily', 'Every 4 hours', 'Every 6 hours', 'Every 8 hours', 'As needed', 'Weekly', 'Monthly'];
    const timings = ['With meals', 'Before meals', 'After meals', 'On empty stomach', 'Morning', 'Evening', 'Before bed', 'Morning & evening', 'As needed', 'Any time'];
    const units = '(?:mcg|mg|g|µg|μg|ug|ml|l|%|units?|tablets?|capsules?|drops?|puffs?|inhalers?|suppositor(?:y|ies)|injections?|cream|ointment|syrup|liquid)';
    const dose = new RegExp('^[0-9]+(?:[.,][0-9]+)?\\s*' + units + '(?:\\s*/\\s*(?:[0-9]+(?:[.,][0-9]+)?\\s*)?' + units + ')?(?:\\s+(?:Tablet|Capsule|Liquid|Syrup|Injection|Cream|Ointment|Drops|Inhaler|Suppository))?$', 'i');
    $.validator.addMethod('medicalhistory', function (value, element, kind) {
        if (this.optional(element)) return true;
        const text = value.trim();
        if (kind === 'dose') return dose.test(text) && (text.match(/[0-9]+(?:[.,][0-9]+)?/g) || []).every(n => Number(n.replace(',', '.')) > 0 && Number.isFinite(Number(n.replace(',', '.'))));
        const choices = kind === 'frequency' ? frequencies : kind === 'timing' ? timings : [];
        return choices.some(c => c.toLowerCase() === text.toLowerCase());
    });
    $.validator.unobtrusive.adapters.addSingleVal('medicalhistory', 'kind');
})(window.jQuery);
