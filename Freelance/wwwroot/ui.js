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

const payment = document.querySelector("[data-commission-rate]");
if (payment) {
    const budget = document.querySelector("#project-budget");
    const rate = Number(payment.dataset.commissionRate);
    const money = new Intl.NumberFormat("ru-RU", { style: "currency", currency: "RUB" });
    const budgetOutput = payment.querySelector("[data-payment-budget]");
    const feeOutput = payment.querySelector("[data-payment-commission]");
    const payoutOutput = payment.querySelector("[data-payment-payout]");

    function showPayment() {
        const valid = budget.value !== "" && budget.validity.valid;
        const cents = Math.round(budget.valueAsNumber * 100);
        const fee = Math.round(cents * rate / 100);
        budgetOutput.value = valid ? money.format(cents / 100) : "—";
        feeOutput.value = valid ? money.format(fee / 100) : "—";
        payoutOutput.value = valid ? money.format((cents - fee) / 100) : "—";
    }

    budget.addEventListener("input", showPayment);
    showPayment();
}
