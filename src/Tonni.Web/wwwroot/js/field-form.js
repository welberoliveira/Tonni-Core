"use strict";

import { attachPhotoLocation } from "./photo-location.js";

export const fieldStates = ["Em execução", "Aguardando revisão", "Concluído"];
const fileLimit = 3 * 1024 * 1024;

export function element(tag, text, css) {
    const item = document.createElement(tag);
    if (text) item.textContent = text;
    if (css) item.className = css;
    return item;
}

function labeled(wrapper, caption, input, css) {
    const label = element("label", caption, css);
    label.append(input);
    wrapper.append(label);
    return label;
}

function valueField(wrapper, caption, field, current, max = 150) {
    const input = element(field === "note" ? "textarea" : "input");
    if (field === "capturedOn") input.type = "date";
    input.name = field;
    input.maxLength = max;
    input.value = current ?? "";
    labeled(wrapper, caption, input, field === "note" ? "wide" : "");
    return input;
}

function checkedField(wrapper, caption, field, checked) {
    const input = element("input");
    input.name = field;
    input.type = "checkbox";
    input.checked = checked === true;
    labeled(wrapper, caption, input, "check wide");
    return input;
}

export function signaturePad(initial, onChange = () => {}) {
    const canvas = element("canvas", "Área para desenhar a assinatura", "signature");
    canvas.width = 520;
    canvas.height = 130;
    canvas.setAttribute("aria-label", "Área de assinatura");
    const pen = canvas.getContext("2d");
    pen.lineWidth = 2;
    pen.lineCap = "round";
    pen.strokeStyle = "#102f56";
    let previous = initial ?? null;
    let drawing = false, recorded = false;
    if (initial) {
        const image = new Image();
        image.onload = () => { if (previous === initial && !recorded) pen.drawImage(image, 0, 0); };
        image.src = initial;
    }
    const position = event => {
        const box = canvas.getBoundingClientRect();
        return [(event.clientX - box.left) * canvas.width / box.width, (event.clientY - box.top) * canvas.height / box.height];
    };
    canvas.addEventListener("pointerdown", event => {
        drawing = true;
        canvas.setPointerCapture(event.pointerId);
        pen.beginPath();
        pen.moveTo(...position(event));
    });
    canvas.addEventListener("pointermove", event => {
        if (!drawing) return;
        pen.lineTo(...position(event));
        pen.stroke();
        recorded = true;
        onChange(true);
    });
    for (const name of ["pointerup", "pointercancel"]) canvas.addEventListener(name, () => { drawing = false; });
    const clear = element("button", "Limpar assinatura", "button secondary");
    clear.type = "button";
    clear.onclick = () => {
        pen.clearRect(0, 0, canvas.width, canvas.height);
        previous = null;
        recorded = false;
        onChange(false);
    };
    return { canvas, clear, data: () => recorded ? canvas.toDataURL("image/png") : previous };
}

async function photoData(file) {
    if (!["image/jpeg", "image/png"].includes(file.type) || file.size > 8 * 1024 * 1024)
        throw Error("Use uma foto JPEG ou PNG de até 8 MB.");
    let bitmap;
    try { bitmap = await createImageBitmap(file); }
    catch { throw Error("A foto selecionada não pode ser aberta."); }
    const ratio = Math.min(1, 1280 / Math.max(bitmap.width, bitmap.height));
    const canvas = element("canvas");
    canvas.width = Math.max(1, Math.round(bitmap.width * ratio));
    canvas.height = Math.max(1, Math.round(bitmap.height * ratio));
    canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    bitmap.close();
    return canvas.toDataURL("image/jpeg", 0.76);
}

function encodeFile(file) {
    if (file.size <= 0 || file.size > fileLimit) throw Error("Envie arquivos com até 3 MB no total por etapa.");
    return new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve({ name: file.name, content: reader.result.split(",", 2)[1] });
        reader.onerror = () => reject(Error("Não foi possível ler o arquivo selecionado."));
        reader.readAsDataURL(file);
    });
}

function removable(container, input, caption, remove) {
    const current = element("div", "", "row-actions");
    const discard = element("button", "Remover", "button secondary");
    discard.type = "button";
    discard.setAttribute("aria-label", "Remover " + caption);
    discard.onclick = () => { input.value = ""; remove(); current.remove(); };
    current.append(element("span", caption), discard);
    container.append(current);
}

function stageInput(field, current) {
    const input = element(field.kind === "textarea" ? "textarea" : ["answer", "select"].includes(field.kind) ? "select" : "input");
    input.name = field.key;
    if (field.kind === "textarea") input.maxLength = 3000;
    else if (["answer", "select"].includes(field.kind)) {
        const placeholder = element("option", "Selecione");
        placeholder.value = "";
        const options = field.kind === "answer" ? ["Sim", "Não", "Não se aplica"] : field.options ?? [];
        input.append(placeholder, ...options.map(choice => {
            const option = element("option", typeof choice === "string" ? choice : choice.label);
            if (typeof choice !== "string") option.value = choice.value;
            return option;
        }));
    } else if (field.kind === "file") {
        input.type = "file";
        input.accept = field.imageOnly ? "image/png,image/jpeg,image/webp" : ".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv";
        if (field.imageOnly) input.setAttribute("capture", "environment");
    } else if (["flag", "check"].includes(field.kind)) {
        input.type = "checkbox";
        input.checked = current === "true";
        input.value = "true";
    } else {
        input.type = ["decimal", "money", "integer"].includes(field.kind) ? "number" : field.kind === "date" ? "date" : "text";
        input.step = field.kind === "integer" ? "1" : field.kind === "money" ? "0.01" : "any";
        input.maxLength = 300;
    }
    if (input.type !== "checkbox" && input.type !== "file") input.value = current ?? "";
    input.required = field.required && field.kind !== "flag";
    return input;
}

function checklistControls(form, previous) {
    const fields = element("fieldset", "", "wide stage-field-group");
    fields.append(element("legend", "Conferência de campo"));
    form.append(fields);
    return {
        identified: checkedField(fields, "Conferir identificação", "identified", previous?.identified),
        evidenceChecked: checkedField(fields, "Registrar evidências", "evidenceChecked", previous?.evidenceChecked),
        conclusionChecked: checkedField(fields, "Validar conclusão", "conclusionChecked", previous?.conclusionChecked),
        note: valueField(fields, "Observações do checklist", "note", previous?.note, 1000)
    };
}

function photoControls(form, order, initial, details, location) {
    const input = element("input");
    input.type = "file";
    input.accept = "image/jpeg,image/png";
    input.setAttribute("capture", "environment");
    input.required = Boolean(order.next.photoRequired && !initial);
    const wrapper = element("div", "", "wide stack");
    labeled(wrapper, order.next.photoRequired ? "Foto do atendimento (obrigatória)" : "Foto do atendimento", input);
    form.append(wrapper);
    let previous = initial ?? null;
    let locationControl;
    const preview = element("img", "", "field-photo");
    preview.alt = "Prévia da foto do atendimento";
    preview.hidden = !previous;
    if (previous) {
        preview.src = previous;
        removable(wrapper, input, "foto salva", () => {
            previous = null;
            preview.hidden = true;
            locationControl?.reset();
        });
    }
    let selected = null;
    input.addEventListener("change", () => {
        if (selected) URL.revokeObjectURL(selected);
        selected = input.files[0] ? URL.createObjectURL(input.files[0]) : null;
        preview.hidden = !selected && !previous;
        if (!preview.hidden) preview.src = selected ?? previous;
    });
    wrapper.append(preview);
    if (order.next.photoLocationEnabled) {
        const actions = element("div", "", "row-actions");
        const capture = element("button", "Obter localização do dispositivo", "button secondary");
        const remove = element("button", "Remover localização", "button secondary");
        capture.type = remove.type = "button";
        const status = element("p");
        status.setAttribute("role", "status");
        actions.append(capture, remove);
        wrapper.append(actions, status);
        locationControl = attachPhotoLocation({ input, capture, remove, status, initial: location, hasSavedPhoto: () => Boolean(previous) });
    }
    const controls = {
        read: () => input.files[0] ? photoData(input.files[0]) : Promise.resolve(previous),
        location: () => locationControl?.value() ?? null
    };
    if (details) {
        controls.description = valueField(form, "Descrição da evidência", "photoDescription", details.description, 200);
        controls.capturedOn = valueField(form, "Data da captura", "capturedOn", details.capturedOn || new Intl.DateTimeFormat("sv-SE", {
            timeZone: "America/Sao_Paulo", year: "numeric", month: "2-digit", day: "2-digit"
        }).format(new Date()));
        controls.note = valueField(form, "Observações da evidência", "note", details.note, 1000);
    }
    return controls;
}

function signatureControls(form, order, initial, details) {
    const pad = signaturePad(initial);
    const area = element("div", "", "wide stack");
    area.append(element("span", order.next.signatureRequired ? "Assinatura (obrigatória)" : "Assinatura"), pad.canvas, pad.clear);
    if (details) {
        pad.signer = valueField(form, "Nome do responsável", "signerName", details.signer);
        pad.relation = valueField(form, "Vínculo com a visita", "signerRelation", details.relation);
        pad.acknowledged = checkedField(form, "Confirmar ciência do responsável", "acknowledged", details.acknowledged);
    }
    form.append(area);
    return pad;
}

export function fieldForm(order, draft, view, handlers) {
    const stage = order.next;
    const form = element("form", "", "form-grid compact-card");
    form.noValidate = true;
    const heading = /^[A-Z]{2}[0-9]{3}$/.test(order.number) ? order.number + " · " + order.title : order.title;
    const footnote = element("p", "", "field-message wide");
    footnote.setAttribute("role", "status");
    form.append(element("h3", heading, "wide"), element("p", stage.title, "wide"));
    if (order.due) {
        const due = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeZone: "America/Sao_Paulo" }).format(new Date(order.due));
        form.append(element("p", "Prazo da ordem · " + due, "wide"));
    }
    if (order.equipment?.primary || order.equipment?.additional?.length) {
        const equipment = element("ul", "", "wide");
        equipment.setAttribute("aria-label", "Equipamentos da ordem");
        if (order.equipment.primary) equipment.append(element("li", order.equipment.primary.label + " · Principal"));
        for (const item of order.equipment.additional ?? []) equipment.append(element("li", item.label));
        form.append(equipment);
    }
    if (order.equipment?.serviceWithoutEquipment) form.append(element("p", "Atendimento sem equipamento vinculado", "wide"));
    if (order.approvedScope) form.append(element("p", "Escopo aprovado · " + order.approvedScope, "wide preserve-lines"));
    if (order.services?.length) {
        const services = element("ul", "", "wide");
        services.setAttribute("aria-label", "Serviços previstos no atendimento");
        for (const service of order.services) services.append(element("li", service.code + " · " + service.name));
        form.append(services);
    }
    if (order.checklist) {
        form.append(element("p", order.checklist.name + " · revisão " + order.checklist.revision, "wide"));
        if (order.checklist.description) {
            form.append(element("p", order.checklist.description, "wide preserve-lines"));
        }
    }
    if (order.procedure) {
        const procedure = element("p", order.procedure, "wide");
        procedure.style.whiteSpace = "pre-wrap";
        form.append(procedure);
    }
    if (order.handoff) {
        const handoff = order.handoff;
        form.append(element("p", handoff.type + " · " + handoff.quantity + " unidade(s) · " + handoff.equipment, "wide"));
        if (handoff.scheduled) form.append(element("p", handoff.scheduled + " · " + handoff.address + " · " + handoff.responsible, "wide"));
    }
    if (order.custody) {
        const codes = stage.key === "vistorias" ? order.custody.inspectionCodes : order.custody.returnCodes;
        form.append(element("p", codes.join(", ") || "Nenhum equipamento disponível para registro.", "wide"));
    }
    if (order.fieldStatus) form.append(element("p", "Último andamento · " + order.fieldStatus, "wide"));
    const all = view === "";
    const sections = new Map();
    const fields = new Map();
    const values = { ...draft.values };
    const files = { ...draft.files };
    const locationKey = "__local_operacional_opcao";
    const selectedLocation = values[locationKey];
    const locations = order.rentalLocations ?? [];
    if ((all || view === "checklist") && (locations.length || selectedLocation && ["saidas", "devolucoes"].includes(stage.key))) {
        const options = locations.map(location => ({
            value: location.choice, label: location.name + " · " + location.address
        }));
        if (selectedLocation && !options.some(option => option.value === selectedLocation))
            options.push({ value: selectedLocation, label: "Local alterado ou indisponível" });
        const input = stageInput({ key: locationKey, kind: "select", options }, selectedLocation ?? "");
        input.options[0].textContent = "Sem local cadastrado";
        labeled(form, stage.key === "devolucoes" ? "Local de devolução" : "Local de retirada", input, "wide");
        fields.set(locationKey, input);
    }
    for (const original of stage.fields) {
        let field = original;
        if (order.custody && stage.key === "vistorias") {
            if (["condicao", "manutencao", "liberado"].includes(field.key)) continue;
            if (field.key === "equipamento")
                field = { ...original, kind: "select", options: order.custody.inspectionCodes, required: true };
            if (field.key === "__devolucao_origem") {
                if (!order.custody.unidentified?.length) continue;
                field = { ...original, kind: "select", options: order.custody.unidentified.map(lot => ({ value: lot.id,
                    label: lot.day.split("-").reverse().join("/") + " · " + lot.unidentified + " unidade(s) sem código" })) };
            }
        }
        if (field.calculated || !(all || (field.kind === "file" ? view === "fotos" : view === "checklist"))) continue;
        let section = form;
        if (field.group) {
            if (!sections.has(field.group)) {
                const group = element("fieldset", "", "wide stage-field-group");
                const grouped = element("div", "", "form-grid");
                group.append(element("legend", field.group), grouped);
                form.append(group);
                sections.set(field.group, grouped);
            }
            section = sections.get(field.group);
        }
        const handoffType = order.handoff && field.key === "tipo";
        const input = stageInput(field, handoffType ? order.handoff.type : values[field.key]);
        if (handoffType) input.disabled = true;
        const attachment = field.kind === "file" && files[field.key] ? element("div", "", "stack") : null;
        if (attachment) section.append(attachment);
        const label = labeled(attachment ?? section, field.label, input, input.type === "checkbox" ? "check" : "");
        if (field.requirement) {
            const { label: condition, value } = field.requirement;
            label.append(element("small", value === null ? "Obrigatório quando " + condition + " estiver preenchido."
                : "Obrigatório quando " + condition + " for " + value + "."));
        }
        if (attachment) {
            input.required = false;
            removable(attachment, input, files[field.key].name, () => { delete files[field.key]; });
        }
        fields.set(field.key, input);
    }
    const showInstallation = Array.isArray(order.installation) && (all || view === "checklist" || view === "andamento");
    const tasks = new Map();
    if (showInstallation) {
        const group = element("fieldset", "", "wide stage-field-group");
        group.append(element("legend", "Tarefas de instalação"));
        if (!order.installation.length) group.append(element("p", "Agende ao menos uma tarefa na agenda de instalação."));
        for (const task of order.installation) {
            const title = task.code + " · " + task.title + " · " + task.team;
            if (task.completed) group.append(element("p", title + " · Concluída"));
            else tasks.set(task.id, checkedField(group, "Confirme a execução de " + title, task.id, draft.installationTasks?.includes(task.id)));
        }
        form.append(group);
    }
    const checks = view === "checklist" || showInstallation && tasks.size > 0 ? checklistControls(form, draft.checklist) : null;
    const photo = all || view === "fotos"
        ? photoControls(form, order, draft.photo, all ? null : draft.photoInfo ?? {}, draft.photoLocation) : null;
    const signature = all || view === "assinatura" ? signatureControls(form, order, draft.signature,
        all && !stage.signatureSignerRequired ? null : draft.signatureInfo ?? {}) : null;
    let status, note;
    if (view === "andamento") {
        const select = element("select");
        for (const label of fieldStates) select.append(element("option", label));
        select.value = draft.status ?? fieldStates[2];
        select.name = "fieldStatus";
        status = select;
        labeled(form, "Novo status", select);
        note = valueField(form, "Observações de andamento", "note", draft.note, 1000);
        const pendingItems = [
            draft.checklist ? "Checklist salvo" : "Conferência de campo sem rascunho",
            draft.photo ? "Foto salva" : "Sem foto",
            draft.signature ? "Assinatura salva" : "Sem assinatura"
        ];
        form.append(element("p", pendingItems.join(" · "), "wide"));
        form.append(element("p", "Ao concluir, o sistema confere as evidências e aplica as regras de aprovação da ordem.", "wide"));
    }
    const finishing = all || view === "andamento";
    const action = element("button", finishing ? (all ? "Registrar etapa" : "Registrar andamento") : "Salvar no dispositivo", "button primary");
    form.append(action, footnote);
    if (draft.version !== undefined && draft.version !== order.version)
        footnote.textContent = "A versão da ordem mudou. Revise as informações salvas antes de registrar.";

    async function read() {
        for (const [key, input] of fields) {
            if (input.type === "file") {
                if (input.files[0]) files[key] = await encodeFile(input.files[0]);
            } else {
                if (input.type === "checkbox" && !input.checked) delete values[key];
                else values[key] = input.value;
            }
        }
        const updated = { ...draft, values, files, version: order.version };
        if (showInstallation) updated.installationTasks = [...tasks].filter(([, control]) => control.checked).map(([id]) => id);
        if (checks) updated.checklist = { identified: checks.identified.checked, evidenceChecked: checks.evidenceChecked.checked,
            conclusionChecked: checks.conclusionChecked.checked, note: checks.note.value };
        if (photo) {
            updated.photo = await photo.read();
            updated.photoLocation = updated.photo ? photo.location() : null;
            if (photo.description) updated.photoInfo = updated.photo || photo.description.value.trim() || photo.note.value.trim()
                ? { description: photo.description.value, capturedOn: photo.capturedOn.value || null, note: photo.note.value } : null;
        }
        if (signature) {
            updated.signature = signature.data();
            if (signature.signer) updated.signatureInfo = updated.signature || signature.signer.value.trim() || signature.relation.value.trim()
                || signature.acknowledged.checked ? { signer: signature.signer.value, relation: signature.relation.value,
                    acknowledged: signature.acknowledged.checked } : null;
        }
        if (status) updated.status = status.value;
        if (note) updated.note = note.value;
        return updated;
    }
    form.addEventListener("submit", async event => {
        event.preventDefault();
        action.disabled = true;
        try {
            const data = await read();
            if (finishing) {
                await handlers.send(data, all ? fieldStates[2] : data.status);
                footnote.textContent = "Registro salvo na fila do dispositivo.";
            } else {
                await handlers.save(data);
                footnote.textContent = "Rascunho salvo neste dispositivo. Continue nas outras telas da mesma ordem.";
            }
        } catch (error) { footnote.textContent = error.message || "Não foi possível salvar no dispositivo."; }
        finally { action.disabled = false; }
    });
    return form;
}

export function validateCompletion(stage, draft, installation) {
    if (stage.key === "devolucoes" && stage.fields.some(field => field.key === "equipamentos_devolvidos") && !draft.values?.equipamentos_devolvidos?.trim())
        throw Error("Informe os códigos dos equipamentos devolvidos.");
    if (stage.key === "vistorias" && stage.fields.some(field => field.key === "estado")
        && (!(draft.values?.equipamento && draft.values?.estado && draft.values?.destino)))
        throw Error("Informe o equipamento, a condição e o destino da vistoria.");
    if (Array.isArray(installation)) {
        if (!installation.length) throw Error("Agende ao menos uma tarefa antes de concluir a instalação.");
        const pending = installation.filter(task => !task.completed);
        if (pending.some(task => !draft.installationTasks?.includes(task.id))) throw Error("Confirme cada tarefa pendente da instalação.");
        if (pending.length && !(draft.checklist?.identified && draft.checklist.evidenceChecked && draft.checklist.conclusionChecked))
            throw Error("Confirme a identificação, as evidências e a conclusão no checklist de campo.");
    }
    for (const field of stage.fields) {
        if (field.calculated || !field.required || field.kind === "flag") continue;
        const value = field.kind === "file" ? draft.files?.[field.key]?.name : draft.values?.[field.key];
        if (!value?.trim()) throw Error("Preencha " + field.label + " antes de concluir.");
    }
    if (stage.photoRequired && !draft.photo) throw Error("Anexe a foto do atendimento antes de concluir.");
    if (stage.signatureRequired && !draft.signature) throw Error("Colete a assinatura antes de concluir.");
    if (draft.photoInfo && (!draft.photo || !draft.photoInfo.description.trim() || !draft.photoInfo.capturedOn))
        throw Error("Anexe a foto e preencha a descrição e a data da captura na tela de fotos.");
    if ((stage.signatureSignerRequired || draft.signatureInfo) &&
        (!draft.signature || !draft.signatureInfo?.signer?.trim() || !draft.signatureInfo?.acknowledged))
        throw Error("Colete a assinatura, informe o responsável e confirme a ciência na tela de assinatura.");
    const total = Object.values(draft.files ?? {}).reduce((size, item) => size + Math.ceil(item.content.length * 0.75), 0);
    if (total > fileLimit + 2 * Object.keys(draft.files ?? {}).length) throw Error("Envie arquivos com até 3 MB no total por etapa.");
}
