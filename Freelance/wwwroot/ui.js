for (const fields of document.querySelectorAll("[data-deadline]")) {
    function showMode() {
        const mode = fields.querySelector('[name="mode"]:checked').value;
        for (const label of fields.querySelectorAll("[data-mode]")) {
            const active = label.dataset.mode === mode;
            label.hidden = !active;
            const input = label.querySelector("input");
            input.disabled = !active;
            input.required = active;
        }
    }
    fields.addEventListener("change", showMode);
    showMode();
}

document.addEventListener("click", event => {
    const button = event.target.closest("[data-confirm]");
    if (button && !window.confirm(button.dataset.confirm)) event.preventDefault();
});

const resetToken = document.querySelector("[data-reset-token]");
if (resetToken) {
    const token = new URLSearchParams(location.hash.slice(1)).get("token");
    if (token) {
        resetToken.value = token;
        history.replaceState(null, "", location.pathname + location.search);
    }
    if (!/^[A-Za-z0-9_-]{43}$/.test(resetToken.value)) {
        document.querySelector("[data-reset-hint]").hidden = false;
        resetToken.form.querySelector("button").disabled = true;
    }
}

for (const list of document.querySelectorAll("[data-scroll-end]")) {
    list.scrollTop = list.scrollHeight;
}
