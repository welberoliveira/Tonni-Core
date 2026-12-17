const structureForm = document.querySelector("[data-sst-structure]");
const parent = structureForm?.querySelector("[data-sst-parent]");

const employerControl = structureForm?.querySelector("[data-sst-employer-parent]") ?? parent;
const employerChoices = structureForm?.querySelectorAll("[data-sst-employer-choices] option[data-employer]");
if (employerControl && employerChoices?.length) {
    const updateEmployers = () => {
        const employer = employerControl.selectedOptions[0]?.dataset.employer ?? employerControl.value;
        const allEmployers = !employer && employerControl.hasAttribute("data-sst-all-employers");
        const previousParent = parent?.value;
        for (const option of employerChoices) {
            const visible = allEmployers || !option.dataset.employer || option.dataset.employer === employer;
            option.hidden = option.disabled = !visible;
            if (!visible) option.selected = false;
        }
        if (parent && previousParent !== parent.value) parent.dispatchEvent(new Event("change"));
    };
    employerControl.addEventListener("change", updateEmployers);
    updateEmployers();
}

if (parent) {
    const choices = structureForm.querySelectorAll("[data-sst-choices] option[data-establishment], [data-sst-cipa] option[data-establishment]");
    const update = () => {
        for (const option of choices) {
            const available = option.dataset.establishment === parent.value;
            option.hidden = option.disabled = !available;
            if (!available) option.selected = false;
        }
    };
    parent.addEventListener("change", update);
    update();
}

const cycle = structureForm?.querySelector("[data-sst-cipa]");
for (const employment of document.querySelectorAll("[data-sst-worker-employment]")) {
    const thirdParty = employment.closest("fieldset, form")?.querySelector("[data-sst-worker-third-party]");
    if (!thirdParty) continue;
    const update = () => { thirdParty.disabled = employment.value !== "Terceiro"; };
    employment.addEventListener("change", update);
    update();
}

if (cycle && !cycle.disabled) {
    const worker = structureForm.querySelector("[data-sst-choices]");
    cycle.addEventListener("change", () => { if (cycle.value) worker.value = ""; });
    worker.addEventListener("change", () => { if (worker.value) cycle.value = ""; });
}

const archiveThirdParty = structureForm?.querySelector("[data-sst-archive-third-party]");
if (archiveThirdParty && !archiveThirdParty.disabled && parent) {
    const worker = structureForm.querySelector("[data-sst-choices]");
    const updateArchiveTargets = () => {
        const attachedToThirdParty = Boolean(archiveThirdParty.value);
        for (const target of [parent, worker, cycle]) {
            if (!target) continue;
            if (attachedToThirdParty) target.value = "";
            target.disabled = attachedToThirdParty;
        }
    };
    archiveThirdParty.addEventListener("change", updateArchiveTargets);
    employerControl?.addEventListener("change", updateArchiveTargets);
    updateArchiveTargets();
}

const pcmsoGroup = structureForm?.querySelector("[data-sst-pcmso-group]");
const pcmsoRole = structureForm?.querySelector("[data-sst-pcmso-role]");
if (pcmsoGroup && pcmsoRole && !pcmsoGroup.disabled) {
    pcmsoGroup.addEventListener("change", () => { if (pcmsoGroup.value) pcmsoRole.value = ""; });
    pcmsoRole.addEventListener("change", () => { if (pcmsoRole.value) pcmsoGroup.value = ""; });
}

const inspectionKind = structureForm?.querySelector("[data-sst-inspection-kind]");
const employmentObserved = structureForm?.querySelector("[data-sst-deviation-employment]");
const contractorObserved = structureForm?.querySelector("[data-sst-deviation-contractor]");
if (employmentObserved && contractorObserved) {
    const updateContractor = () => {
        contractorObserved.disabled = employmentObserved.value !== "Terceiro";
        if (contractorObserved.disabled) contractorObserved.value = "";
    };
    employmentObserved.addEventListener("change", updateContractor);
    updateContractor();
}
const technicalKind = structureForm?.querySelector("[data-sst-technical-kind]");
if (technicalKind) {
    const pppField = structureForm.querySelector("[data-sst-ppp]");
    const worker = pppField.querySelector("select");
    const dates = structureForm.querySelectorAll("[data-sst-ppp-date]");
    const group = structureForm.querySelector('select[name="Input.Group"]');
    const cover = structureForm.querySelector("[data-sst-ltcat]");
    const pppWork = structureForm.querySelector("[data-sst-ppp-work]");
    const groupColor = structureForm.querySelector("[data-sst-ghe-color]");
    const updateTechnicalFields = () => {
        const ppp = technicalKind.value === "PPP";
        pppField.hidden = !ppp;
        worker.disabled = technicalKind.disabled || !ppp;
        worker.required = ppp;
        group.required = ppp;
        for (const date of dates) date.required = ppp;
        pppWork.hidden = pppWork.disabled = !ppp;
        cover.hidden = cover.disabled = technicalKind.value !== "LTCAT";
        groupColor.hidden = groupColor.disabled = technicalKind.value !== groupColor.dataset.sstGheColor;
    };
    technicalKind.addEventListener("change", updateTechnicalFields);
    updateTechnicalFields();
}
const inspectionTemplates = structureForm?.querySelector("[data-sst-inspection-template]");

if (inspectionKind && inspectionTemplates && !inspectionTemplates.disabled) {
    const templateKinds = new Map([["Checklist", "Inspeção de campo"], ["Visual", "Inspeção visual"], ["Fotográfica", "Inspeção fotográfica"]]);
    const options = inspectionTemplates.querySelectorAll("option[data-kind]");
    const updateTemplates = () => {
        const selected = templateKinds.get(inspectionKind.value);
        for (const option of options) {
            const available = option.dataset.kind === selected;
            option.hidden = option.disabled = !available;
            if (!available) option.selected = false;
        }
        inspectionTemplates.required = inspectionKind.value === "Checklist";
    };
    inspectionKind.addEventListener("change", updateTemplates);
    updateTemplates();
}
