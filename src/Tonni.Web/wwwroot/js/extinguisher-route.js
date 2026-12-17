const form = document.querySelector("[data-workshop-route]");
const picker = form?.querySelector("[data-route-picker]");

if (picker) {
  const order = picker.querySelector("[data-route-order]");
  const add = picker.querySelector("[data-route-add]");
  const stops = form.querySelector("[data-route-stops]");
  picker.hidden = false;
  add.disabled = true;
  order.addEventListener("change", () => { add.disabled = !order.value; });
  add.addEventListener("click", () => {
    if (!order.value) return;
    const previous = stops.value.trimEnd();
    stops.value = previous ? previous + "\n" + order.value : order.value;
    order.value = "";
    add.disabled = true;
    stops.focus();
    stops.setSelectionRange(stops.value.length, stops.value.length);
  });
}
