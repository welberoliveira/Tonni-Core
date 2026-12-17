const trainingForm = document.querySelector("[data-training-instructors]");
if (trainingForm) {
    const site = trainingForm.querySelector('select[name="Input.Site"]');
    const course = trainingForm.querySelector('select[name="Input.Course"]');
    const day = trainingForm.querySelector('input[name="Input.Day"]');
    const instructor = trainingForm.querySelector('select[name="Input.InstructorId"]');
    const manualName = trainingForm.querySelector('input[name="Input.Instructor"]');
    const message = trainingForm.querySelector("#training-instructor-message");
    const options = [...instructor.querySelectorAll("option[data-active]")];
    const saved = trainingForm.dataset;
    let selectionCleared = false;

    function allows(values, value) {
        return !values || values.split(" ").includes(value);
    }

    function refreshInstructors() {
        const { employer, state } = site.selectedOptions[0]?.dataset ?? {};
        const previous = instructor.value;
        let available = 0;
        for (const option of options) {
            const rules = option.dataset;
            const unchanged = option.value === saved.savedInstructor && course.value === (saved.savedCourse ?? "") && day.value === saved.savedDay;
            const eligible = rules.active === "true"
                && (!rules.expiry || !day.value || rules.expiry >= day.value)
                && (!site.value || (!rules.employer || rules.employer === employer)
                    && allows(rules.states, state) && allows(rules.courses, course.value));
            option.hidden = option.disabled = !unchanged && !eligible;
            if (!option.disabled) available++;
        }
        if (previous && options.some(option => option.value === previous && option.disabled)) {
            instructor.value = "";
            manualName.value = "";
            selectionCleared = true;
        }
        message.textContent = selectionCleared ? "A seleção mudou. Escolha um instrutor habilitado para os dados da turma."
            : site.value && available === 0 ? "Nenhum instrutor cadastrado atende aos dados desta turma." : "";
        message.hidden = message.textContent === "";
    }

    for (const field of [site, course, day]) field.addEventListener("change", refreshInstructors);
    instructor.addEventListener("change", () => {
        selectionCleared = false;
        refreshInstructors();
    });
    refreshInstructors();
}
