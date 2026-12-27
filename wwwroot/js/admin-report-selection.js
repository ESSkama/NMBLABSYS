(function () {
    "use strict";
    const catalogue = document.getElementById("Filter_Catalogue");
    const category = document.getElementById("Filter_CategoryKey");
    if (catalogue && category) {
        catalogue.addEventListener("change", function () {
            // A category ID is meaningful only within its catalogue.
            category.value = "";
            Array.from(category.options).forEach(option => {
                if (!option.value) return;
                const names = { "0": "All", "1": "Conditions", "2": "Allergies", "3": "Medications" };
                const selected = names[catalogue.value] || catalogue.value;
                const visible = selected === "All" || option.value.startsWith(selected + ":");
                option.hidden = !visible;
                option.disabled = !visible;
            });
        });
    }
    const form = document.getElementById("admin-report-download");
    if (!form) return;
    const choices = Array.from(form.querySelectorAll(".report-entry-choice"));
    const selectAll = document.getElementById("select-all-report-entries");
    const count = document.getElementById("report-selection-count");
    function update() {
        const selected = choices.filter(input => input.checked).length;
        count.textContent = selected + (selected === 1 ? " entry selected" : " entries selected");
        selectAll.checked = choices.length > 0 && selected === choices.length;
        selectAll.indeterminate = selected > 0 && selected < choices.length;
        selectAll.disabled = choices.length === 0;
        form.querySelectorAll('button[value="selected"]').forEach(button => {
            button.disabled = selected === 0 || selected > 500;
        });
        if (selected > 500) count.textContent += " — select at most 500, or download all filtered.";
    }
    selectAll.addEventListener("change", function () {
        choices.forEach(input => { input.checked = selectAll.checked; });
        update();
    });
    choices.forEach(input => input.addEventListener("change", update));
    update();
})();
