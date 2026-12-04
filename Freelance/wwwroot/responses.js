import { apiRequest } from "./api.js";
import { formatDeadline, projectUrl, statusLabels, time } from "./project-format.js";

const status = document.getElementById("sent-status");

function itemFor(response, accountId) {
    const row = document.createElement("li");
    row.className = "panel profile-panel";
    const header = document.createElement("div");
    header.className = "section-heading";
    const title = document.createElement("h2");
    if (response.canOpen) {
        const link = document.createElement("a");
        link.className = "profile-link";
        link.href = projectUrl(response.projectId);
        link.textContent = response.projectTitle;
        title.append(link);
    } else {
        title.textContent = response.projectTitle;
    }
    const label = document.createElement("span");
    label.className = "status";
    label.dataset.state = response.status;
    label.textContent = statusLabels[response.status];
    header.append(title, label);
    const dates = document.createElement("p");
    dates.className = "meta";
    dates.textContent = `Отправлен ${time.format(new Date(response.submittedAt))} · Предложенный срок ${formatDeadline(response.proposedDeadline, response.submittedAt, accountId)}`;
    const comment = document.createElement("p");
    comment.className = "response-comment";
    comment.textContent = response.comment;
    row.append(header, dates, comment);
    return row;
}

try {
    const session = await apiRequest("/api/account/session");
    if (session.profile?.role === "Member") {
        const responses = await apiRequest("/api/projects/responses/sent");
        document.getElementById("sent-responses").replaceChildren(...responses.map(response => itemFor(response, session.profile.id)));
        status.textContent = responses.length ? "" : "У вас пока нет отправленных откликов.";
    } else {
        status.textContent = session.profile ? "Раздел доступен участникам." : "Войдите, чтобы открыть отправленные отклики.";
        document.getElementById("sent-login").hidden = Boolean(session.profile);
    }
} catch (error) {
    status.classList.add("error");
    status.textContent = error.message;
}
