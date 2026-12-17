const form = document.querySelector("[data-counter-form]");

if (form) {
  const list = form.querySelector("[data-counter-items]");
  const template = form.querySelector("[data-counter-template]");
  const add = form.querySelector("[data-counter-add]");
  const limit = Number(form.dataset.limit);

  function updateItems() {
    const items = [...list.querySelectorAll("[data-counter-item]")];
    for (const [index, item] of items.entries()) {
      item.querySelector("legend").textContent = "Item " + (index + 1);
      item.querySelector("[data-counter-remove]").hidden = items.length === 1;
      for (const input of item.querySelectorAll("[data-field]")) {
        input.name = "Input.Items[" + index + "]." + input.dataset.field;
      }
    }
    add.disabled = items.length >= limit;
  }

  add.hidden = false;
  add.addEventListener("click", () => {
    const item = template.content.firstElementChild.cloneNode(true);
    list.append(item);
    updateItems();
    item.querySelector("input").focus();
  });
  list.addEventListener("click", (event) => {
    const remove = event.target.closest("[data-counter-remove]");
    if (!remove) return;
    remove.closest("[data-counter-item]").remove();
    updateItems();
    add.focus();
  });
  updateItems();
}
