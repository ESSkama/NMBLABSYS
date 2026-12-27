(() => {
    'use strict';
    document.querySelectorAll('form[data-location-cascade]').forEach(form => {
        const province = form.querySelector('[name="ProvinceId"]');
        const city = form.querySelector('[name="CityId"]');
        const suburb = form.querySelector('[name="SuburbId"]');
        const postal = form.querySelector('[name="PostalCode"]');
        const status = form.querySelector('[data-location-status]');
        if (!province || !city) return;
        let version = 0, pending, rows = [];
        const tell = text => { if (status) status.textContent = text; };
        const reset = (select, label) => {
            if (!select) return;
            select.replaceChildren(new Option(label, ''));
            select.disabled = true;
        };
        const resetPostal = () => {
            reset(postal, 'Select postal code');
            const display = form.querySelector('#postal-code-display');
            if (display) display.textContent = '';
        };
        function invalidate() {
            version++;
            if (pending) pending.abort();
            rows = [];
            return version;
        }
        async function request(urlValue, parameters, ticket) {
            pending = new AbortController();
            const url = new URL(urlValue, window.location.href);
            Object.entries(parameters).forEach(([key, value]) => url.searchParams.set(key, value));
            const response = await fetch(url, {signal: pending.signal, headers: {Accept: 'application/json'}});
            if (!response.ok) throw new Error('Location request failed');
            const result = await response.json();
            return ticket === version ? result : null;
        }
        function fillPostal(saved = '') {
            if (!postal || !suburb) return;
            const row = rows.find(row => String(row.id) === suburb.value);
            const codes = row ? [...new Set(row.postalCodes)].filter(Boolean) : [];
            resetPostal();
            codes.forEach(code => postal.add(new Option(code, code)));
            postal.disabled = codes.length === 0;
            postal.value = codes.includes(saved) ? saved : codes.length === 1 ? codes[0] : '';
            const display = form.querySelector('#postal-code-display');
            if (display) display.textContent = postal.value || '';
        }
        async function loadSuburbs(savedSuburb = '', savedPostal = '') {
            if (!suburb) return;
            const ticket = invalidate();
            reset(suburb, 'Select suburb');
            resetPostal();
            if (!province.value || !city.value) { tell('Select a province and city first.'); return; }
            tell('Loading suburbs…');
            try {
                const result = await request(form.dataset.suburbsUrl,
                    {provinceId: province.value, cityId: city.value}, ticket);
                if (!result) return;
                rows = result;
                rows.forEach(row => suburb.add(new Option(row.name, String(row.id))));
                suburb.disabled = rows.length === 0;
                suburb.value = savedSuburb;
                fillPostal(savedPostal);
                tell(rows.length ? '' : 'No active suburbs are available for this city. Contact the administrator.');
            } catch (error) {
                if (ticket === version && error.name !== 'AbortError')
                    tell('Unable to load suburbs. Reselect your city to try again.');
            }
        }
        province.addEventListener('change', async () => {
            const ticket = invalidate();
            reset(city, 'Select city / town');
            reset(suburb, 'Select suburb');
            resetPostal();
            if (!province.value) { tell('Select a province first.'); return; }
            tell('Loading cities…');
            try {
                const result = await request(form.dataset.citiesUrl, {provinceId: province.value}, ticket);
                if (!result) return;
                result.forEach(row => city.add(new Option(row.name, String(row.id))));
                city.disabled = result.length === 0;
                tell(result.length ? '' : 'No active cities are available for this province. Contact the administrator.');
            } catch (error) {
                if (ticket === version && error.name !== 'AbortError')
                    tell('Unable to load cities. Reselect your province to try again.');
            }
        });
        if (suburb) {
            city.addEventListener('change', () => loadSuburbs());
            suburb.addEventListener('change', () => fillPostal());
            if (postal) postal.addEventListener('change', () => {
                const display = form.querySelector('#postal-code-display');
                if (display) display.textContent = postal.value;
            });
            if (city.value && province.value) loadSuburbs(suburb.value, postal?.value || postal?.dataset.selected || '');
            else { reset(suburb, 'Select suburb'); resetPostal(); }
        }
        if (!province.value) reset(city, 'Select city / town');
    });
})();
