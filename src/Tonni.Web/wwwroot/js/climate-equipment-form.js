const normalize = value => value.normalize('NFD').replace(/\p{Mn}/gu, '').toLocaleLowerCase('pt-BR');

const place = document.querySelector('[data-equipment-place]');
const room = document.querySelector('[data-equipment-room]');
if (place && room) {
    const filterRooms = () => {
        for (const option of room.options) {
            if (!option.value) continue;
            option.hidden = option.dataset.place !== place.value;
            option.disabled = option.hidden;
            if (option.disabled && option.selected) room.value = '';
        }
    };
    place.addEventListener('change', filterRooms);
    filterRooms();
}

const fields = document.querySelector('[data-equipment-fields]');
if (fields) {
    const list = fields.querySelector('[data-equipment-field-list]');
    const template = fields.querySelector('[data-equipment-field-template]');
    const add = fields.querySelector('[data-equipment-field-add]');

    const updateFields = () => {
        const rows = Array.from(list.querySelectorAll('[data-equipment-field]'));
        add.disabled = rows.length >= Number(fields.dataset.limit);
        for (const [index, row] of rows.entries()) {
            for (const input of row.querySelectorAll('input[name]')) {
                input.name = input.name.replace(/AdditionalFields\[(?:__index__|\d+)\]/, 'AdditionalFields[' + index + ']');
            }
        }
    };

    add.addEventListener('click', () => {
        list.append(template.content.cloneNode(true));
        updateFields();
        list.lastElementChild.querySelector('input').focus();
    });
    list.addEventListener('click', event => {
        const remove = event.target.closest('[data-equipment-field-remove]');
        if (!remove) return;
        remove.closest('[data-equipment-field]').remove();
        updateFields();
        add.focus();
    });
    updateFields();
}

for (const reference of document.querySelectorAll('[data-model-reference]')) {
    const filter = reference.querySelector('[data-reference-filter]');
    const search = filter.querySelector('input');
    const select = reference.querySelector('select');
    const status = reference.querySelector('[data-reference-status]');
    const refresh = () => {
        const term = normalize(search.value.trim());
        let matches = false;
        for (const option of select.options) {
            if (!option.value) continue;
            const included = normalize(option.label).includes(term);
            matches ||= included;
            option.hidden = !included && !option.selected;
        }
        status.hidden = !term || matches;
    };
    search.addEventListener('input', refresh);
    select.addEventListener('change', refresh);
    filter.hidden = false;
    refresh();
}

for (const chooser of document.querySelectorAll('[data-equipment-models]')) {
    const search = chooser.querySelector('[data-model-search]');
    const maker = chooser.querySelector('[data-model-maker]');
    const kind = chooser.querySelector('[data-model-kind]');
    const favorites = chooser.querySelector('[data-model-favorites]');
    const select = chooser.querySelector('[data-equipment-model]');
    const status = chooser.querySelector('[data-model-count]');
    const refresh = () => {
        const term = normalize(search.value.trim());
        let visible = 0;
        for (const option of select.options) {
            if (!option.value) continue;
            const matches = (!maker.value || maker.value === option.dataset.maker)
                && (!kind.value || kind.value === option.dataset.kind)
                && (!favorites.checked || option.dataset.favorite === 'true')
                && normalize(option.label).includes(term);
            if (matches) visible++;
            option.hidden = !matches && !option.selected;
        }
        status.textContent = visible === 0 ? 'Nenhum modelo corresponde aos filtros.' : '';
    };
    search.addEventListener('input', refresh);
    maker.addEventListener('change', refresh);
    kind.addEventListener('change', refresh);
    favorites.addEventListener('change', refresh);
    select.addEventListener('change', refresh);
    chooser.querySelector('[data-model-filters]').hidden = false;
    refresh();
}
