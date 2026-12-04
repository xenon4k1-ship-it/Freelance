import { apiRequest } from "./api.js";
import { money, projectUrl } from "./project-format.js";

const byId = (id) => document.getElementById(id);
const form = byId("project-form");
const submit = form.querySelector('button[type="submit"]');
const fields = form.elements;
let csrfToken;
let available;
let pending;

fields.deadline.min = new Date().toISOString().slice(0, 10);

function updateDeadline() {
    const usesDays = fields.deadlineMode.value === "days";
    byId("deadline-days").hidden = !usesDays;
    byId("deadline-date").hidden = usesDays;
    fields.deadlineDays.disabled = !usesDays;
    fields.deadline.required = !usesDays;
    fields.deadline.disabled = usesDays;
}

function updateBudget() {
    const budget = fields.budget.valueAsNumber;
    byId("reserve-amount").textContent = Number.isFinite(budget) ? money.format(budget) : "—";
    byId("budget-warning").textContent = budget > available ? "На балансе недостаточно средств." : "";
}

for (const choice of fields.deadlineMode) {
    choice.addEventListener("change", updateDeadline);
}
fields.budget.addEventListener("input", updateBudget);
updateDeadline();

form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const status = byId("publish-status");
    const body = {
        title: fields.title.value,
        description: fields.description.value,
        categoryId: Number(fields.categoryId.value),
        budget: fields.budget.valueAsNumber
    };
    if (fields.deadlineMode.value === "days") {
        body.deadlineDays = fields.deadlineDays.valueAsNumber;
    } else {
        body.deadline = fields.deadline.value;
    }

    const signature = JSON.stringify(body);
    if (pending?.signature !== signature) {
        pending = { signature, requestId: crypto.randomUUID() };
    }
    submit.disabled = true;
    status.classList.remove("error");
    status.textContent = "Публикуем проект…";
    try {
        const project = await apiRequest("/api/projects", {
            method: "POST",
            body: { ...body, requestId: pending.requestId },
            csrfToken
        });
        location.replace(projectUrl(project.id, "customer"));
    } catch (error) {
        status.classList.add("error");
        status.textContent = error.message;
        submit.disabled = false;
    }
});

try {
    const session = await apiRequest("/api/account/session");
    if (session.profile?.role === "Member") {
        csrfToken = session.csrfToken;
        const [balance, categories] = await Promise.all([
            apiRequest("/api/account/balance"),
            apiRequest("/api/categories")
        ]);
        available = balance.amount;
        byId("available-amount").textContent = money.format(available);
        fields.categoryId.replaceChildren(...categories.map(({ id, name }) => new Option(name, id)));
        byId("create-content").hidden = false;
        byId("page-status").textContent = categories.length ? "" : "Категорий пока нет.";
        submit.disabled = !categories.length;
        updateBudget();
    } else {
        byId("page-status").textContent = session.profile ? "Публикация доступна участникам." : "Войдите, чтобы опубликовать проект.";
        byId("login-prompt").hidden = Boolean(session.profile);
    }
} catch (error) {
    byId("page-status").classList.add("error");
    byId("page-status").textContent = error.message;
}
