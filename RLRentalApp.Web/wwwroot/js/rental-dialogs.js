document.addEventListener("DOMContentLoaded", () => {
  document.querySelectorAll("[data-open-dialog]").forEach(button => {
    button.addEventListener("click", () => document.getElementById(button.dataset.openDialog)?.showModal());
  });
  document.querySelectorAll("[data-close-dialog]").forEach(button => {
    button.addEventListener("click", () => button.closest("dialog")?.close());
  });
  document.querySelectorAll("dialog[data-auto-open]").forEach(dialog => dialog.showModal());
  const add = document.getElementById("add-import-row");
  add?.addEventListener("click", () => {
    const tbody = document.getElementById("import-rows");
    if (tbody.rows.length >= 250) return;
    const index = tbody.rows.length;
    const row = document.getElementById("manual-import-row").content.cloneNode(true);
    row.querySelectorAll("[data-field]").forEach(input => input.name = `Rows[${index}].${input.dataset.field}`);
    tbody.append(row);
  });
});
