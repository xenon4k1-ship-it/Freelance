export const statusLabels = {
    Open: "Открыт",
    AwaitingConfirmation: "Ожидает подтверждения",
    InProgress: "В работе",
    UnderReview: "На проверке",
    Completed: "Завершён",
    Closed: "Закрыт"
};

export function projectUrl(id, view) {
    const query = new URLSearchParams({ id });
    if (view === "customer" || view === "contractor") {
        query.set("view", view);
    }
    return "/project.html?" + query;
}

export const money = new Intl.NumberFormat("ru-RU", { style: "currency", currency: "RUB" });
export const time = new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeStyle: "short" });
const date = new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeZone: "UTC" });

export function formatDate(value) {
    return date.format(new Date(`${value}T00:00:00Z`));
}

const deadlineKey = "freelance.deadline-display";
const dayLabels = { one: "день", few: "дня", many: "дней", other: "дня" };
const plurals = new Intl.PluralRules("ru-RU");

export function getDeadlineDisplay(accountId) {
    return accountId && localStorage.getItem(`${deadlineKey}.${accountId}`) === "days" ? "days" : "date";
}

export function setDeadlineDisplay(accountId, mode) {
    localStorage.setItem(`${deadlineKey}.${accountId}`, mode);
}

export function formatDeadline(value, startedAt, accountId) {
    if (getDeadlineDisplay(accountId) !== "days") {
        return formatDate(value);
    }
    const days = (Date.parse(value) - Date.parse(startedAt.slice(0, 10))) / 86400000;
    return `${days} ${dayLabels[plurals.select(days)]}`;
}
