import { apiRequest } from "./api.js";
import { getDeadlineDisplay, projectUrl, setDeadlineDisplay } from "./project-format.js";

const byId = (id) => document.getElementById(id);
const deadlineDisplay = byId("deadline-display");
deadlineDisplay.addEventListener("change", () => setDeadlineDisplay(account.id, deadlineDisplay.value));
const profileForm = byId("profile-form");
const balancePanel = byId("balance-panel");
const topUpForm = byId("top-up-form");
const withdrawForm = byId("withdraw-form");
const roleNames = { Member: "Участник", Administrator: "Администратор" };
const money = new Intl.NumberFormat("ru-RU", { style: "currency", currency: "RUB" });
const time = new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeStyle: "short" });
let account;
let csrfToken;
let busy = false;
const pendingBalanceRequests = new Map();
const operationNames = {
    TopUp: "Пополнение",
    Withdrawal: "Тестовый вывод",
    Reservation: "Резерв бюджета",
    Payout: "Оплата работы",
    Refund: "Возврат бюджета"
};

function feedback(id, message, error = false) {
    const element = byId(id);
    element.textContent = message;
    element.classList.toggle("error", error);
}

function renderProfile(profile) {
    account = profile;
    profileForm.elements.namedItem("name").value = profile.name;
    byId("profile-email").textContent = profile.email;
    byId("profile-role").textContent = roleNames[profile.role];
    balancePanel.hidden = profile.role === "Administrator";
    const member = profile.role === "Member";
    deadlineDisplay.value = getDeadlineDisplay(profile.id);
    byId("display-preferences").hidden = !member;
    byId("contractor-fields").hidden = !member;
    const publicLink = byId("public-profile-link");
    publicLink.hidden = !member;
    if (member) {
        profileForm.elements.namedItem("bio").value = profile.bio ?? "";
        profileForm.elements.namedItem("skills").value = profile.skills.join(", ");
        profileForm.elements.namedItem("portfolioLinks").value = profile.portfolioLinks.join("\n");
        publicLink.href = `/contractor.html?id=${profile.id}`;
    }
}

async function loadBalance() {
    const balance = await apiRequest("/api/account/balance");
    byId("balance-amount").textContent = money.format(balance.amount);
    const reserved = byId("balance-reserved");
    reserved.hidden = balance.reserved <= 0;
    reserved.textContent = `В резерве ${money.format(balance.reserved)}`;
    topUpForm.hidden = !balance.canTopUp;
    withdrawForm.hidden = !balance.canWithdraw;
    byId("balance-empty").hidden = balance.recentOperations.length > 0;
    byId("balance-history").replaceChildren(...balance.recentOperations.map((entry) => {
        const row = document.createElement("li");
        const details = document.createElement("div");
        const label = document.createElement("p");
        label.textContent = operationNames[entry.kind];
        if (entry.projectId) {
            const project = document.createElement("a");
            project.className = "profile-link";
            project.href = projectUrl(entry.projectId);
            project.textContent = `Проект №${entry.projectId}`;
            label.append(" · ", project);
        }
        const date = document.createElement("time");
        date.dateTime = entry.createdAt;
        date.textContent = time.format(new Date(entry.createdAt));
        const amount = document.createElement("strong");
        amount.textContent = `${entry.amount > 0 ? "+" : ""}${money.format(entry.amount)}`;
        details.append(label, date);
        row.append(details, amount);
        return row;
    }));
}

function bindForm(id, status, action) {
    const form = byId(id);
    form.addEventListener("submit", async (event) => {
        event.preventDefault();
        if (busy) {
            return;
        }

        const submit = form.querySelector('button[type="submit"]');
        const data = Object.fromEntries(new FormData(form));
        busy = true;
        submit.disabled = true;
        feedback(status, "Сохраняем…");
        try {
            feedback(status, await action(data, form));
        } catch (error) {
            feedback(status, error.message, true);
        } finally {
            submit.disabled = false;
            busy = false;
        }
    });
}

bindForm("profile-form", "account-status", async (data) => {
    const body = { name: data.name };
    if (account.role === "Member") {
        body.bio = data.bio;
        body.skills = data.skills.split(",").map((skill) => skill.trim()).filter(Boolean);
        body.portfolioLinks = data.portfolioLinks.split(/\r?\n/).map((link) => link.trim()).filter(Boolean);
    }
    const profile = await apiRequest("/api/account/profile", { method: "PUT", body, csrfToken });
    renderProfile(profile);
    return "Профиль сохранён.";
});

bindForm("password-form", "password-status", async (data, form) => {
    if (data.newPassword !== data.confirmation) {
        throw new Error("Новые пароли не совпадают.");
    }
    const { currentPassword, newPassword } = data;
    await apiRequest("/api/account/password", { method: "PUT", body: { currentPassword, newPassword }, csrfToken });
    form.reset();
    const session = await apiRequest("/api/account/session");
    csrfToken = session.csrfToken;
    return "Пароль изменён. Остальные сессии завершены.";
});

function bindBalanceForm(id, endpoint, message) {
    bindForm(id, "balance-status", async (data, form) => {
        const amount = Number(data.amount);
        if (pendingBalanceRequests.get(id)?.amount !== amount) {
            pendingBalanceRequests.set(id, { amount, requestId: crypto.randomUUID() });
        }
        await apiRequest(`/api/account/balance/${endpoint}`, {
            method: "POST", body: pendingBalanceRequests.get(id), csrfToken
        });
        pendingBalanceRequests.delete(id);
        form.reset();
        try {
            await loadBalance();
            return message;
        } catch {
            return "Операция сохранена. Обновите страницу, чтобы увидеть баланс.";
        }
    });
}

bindBalanceForm("top-up-form", "test-top-up", "Тестовый баланс пополнен.");
bindBalanceForm("withdraw-form", "test-withdrawal", "Сумма списана с тестового баланса.");

bindForm("logout-form", "page-status", async () => {
    await apiRequest("/api/account/logout", { method: "POST", csrfToken });
    location.replace("/");
    return "Вы вышли из аккаунта.";
});

try {
    const session = await apiRequest("/api/account/session");
    if (session.profile) {
        csrfToken = session.csrfToken;
        renderProfile(session.profile);
        byId("profile-content").hidden = false;
        byId("logout-form").hidden = false;
        feedback("page-status", "");
        if (!balancePanel.hidden) {
            try {
                await loadBalance();
            } catch (error) {
                byId("balance-amount").textContent = "Недоступен";
                feedback("balance-status", error.message, true);
            }
        }
    } else {
        feedback("page-status", "Войдите, чтобы открыть профиль.");
        byId("login-prompt").hidden = false;
    }
} catch (error) {
    feedback("page-status", error.message, true);
}
