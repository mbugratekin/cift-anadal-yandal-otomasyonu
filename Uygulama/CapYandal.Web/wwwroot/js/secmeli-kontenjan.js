"use strict";
document.querySelectorAll('select[name="Bicim"]').forEach(select => {
    function alanlariGoster() {
        for (const name of ["Ortak", "Cap", "YanDal"]) {
            const input = select.form.elements.namedItem(name);
            input.disabled = select.value !== (name === "Ortak" ? "ortak" : "ayri");
            input.required = !input.disabled;
            input.closest("label").hidden = input.disabled;
        }
    }
    select.addEventListener("change", alanlariGoster);
    alanlariGoster();
});
