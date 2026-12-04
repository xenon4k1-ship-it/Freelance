import { apiRequest } from "./api.js";
import { formatDeadline, money, projectUrl, statusLabels } from "./project-format.js";

const byId = id => document.getElementById(id);
const filter = byId("admin-filter");
const search = byId("admin-search");
const status = byId("admin-status");
let projects = [];
let accountId;

for (const [value, label] of Object.entries(statusLabels)) {
    filter.add(new Option(label, value));
}

function render() {
    const query = search.value.trim().toLocaleLowerCase("ru");
    const items = projects.filter(project => (!filter.value || project.status === filter.value) &&
        project.title.toLocaleLowerCase("ru").includes(query));
    byId("admin-list").replaceChildren(...items.map(project => {
        const row = document.createElement("li");
        const link = document.createElement("a");
        link.href = projectUrl(project.id);
        const title = document.createElement("strong");
        title.textContent = project.title;
        const facts = document.createElement("span");
        facts.className = "meta";
        facts.textContent = [statusLabels[project.status], money.format(project.budget),
            formatDeadline(project.deadline, project.publishedAt, accountId)].join(" · ");
        link.append(title, facts);
        row.append(link);
        return row;
    }));
    byId("admin-empty").hidden = items.length > 0;
}

filter.addEventListener("change", render);
search.addEventListener("input", render);
try {
    const { profile } = await apiRequest("/api/account/session");
    if (profile?.role === "Administrator") {
        accountId = profile.id;
        projects = await apiRequest("/api/projects/moderation");
        status.textContent = "";
        byId("admin-projects").hidden = false;
        render();
    } else {
        status.textContent = profile ? "Модерация доступна только администратору." : "Войдите как администратор.";
        byId("admin-login").hidden = Boolean(profile);
    }
} catch (error) {
    status.classList.add("error");
    status.textContent = error.message;
}
