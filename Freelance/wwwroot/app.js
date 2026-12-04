import { apiRequest } from "./api.js";
import { projectUrl, formatDeadline, money as budgetFormat, statusLabels as statuses, time as timeFormat } from "./project-format.js";

const byId = (id) => document.getElementById(id);
const responseForm = byId("response-form");
const projectList = byId("project-list");
const projectSearch = byId("project-search");
const projectViews = byId("project-views");
const submissionForm = byId("submission-form");
const reviewForm = byId("review-form");
const acceptDialog = byId("accept-dialog");
const ratingForm = byId("rating-form");
const conversation = byId("conversation");
const messageForm = byId("message-form");
const messageList = byId("message-list");
const earlierMessages = byId("earlier-messages");
const notificationsPanel = byId("notifications-panel");
const notificationList = byId("notification-list");
const markAllNotifications = byId("read-all-notifications");
const proposedDeadline = responseForm?.elements.namedItem("proposedDeadline");
const notificationMessages = {
    ResponseReceived: "Получен новый отклик",
    CandidateSelected: "Заказчик выбрал вас",
    ParticipationConfirmed: "Исполнитель подтвердил участие",
    ParticipationDeclined: "Кандидат отказался от участия",
    WorkSubmitted: "Работа отправлена на проверку",
    RevisionRequested: "Работа возвращена на доработку",
    WorkAccepted: "Заказчик принял работу",
    ProjectClosed: "Проект закрыт"
};
const reviewStatuses = {
    Pending: "На проверке",
    Accepted: "Принят",
    RevisionRequested: "Возвращён на доработку",
    Cancelled: "Проверка отменена"
};
const views = {
    open: { path: "/api/projects", title: "Открытые проекты", empty: "Пока нет открытых проектов." },
    customer: { path: "/api/projects/mine?side=customer", title: "Мои проекты как заказчика", empty: "Вы ещё не публиковали проекты." },
    contractor: { path: "/api/projects/mine?side=contractor", title: "Мои проекты как исполнителя", empty: "Пока нет приглашений и назначенных проектов." },
};
const today = new Date().toISOString().slice(0, 10);

let categories = new Map();
let loadedProjects = null;
const knownNames = new Map();
let account = null;
let csrfToken = "";
let selectedProjectId = null;
let projectView = "open";
let detailVersion = 0;
let listVersion = 0;
let workflowBusy = false;
let notificationsVersion = 0;
let messagesVersion = 0;
let oldestMessageId;

if (proposedDeadline) proposedDeadline.min = today;
function updateResponseDeadlineMode() {
    const days = responseForm.elements.deadlineMode.value === "days";
    byId("response-days").hidden = !days;
    byId("response-date").hidden = days;
    responseForm.elements.proposedDeadlineDays.disabled = !days;
    proposedDeadline.disabled = days;
    proposedDeadline.required = !days;
}
for (const choice of (responseForm?.elements.deadlineMode ?? [])) {
    choice.addEventListener("change", updateResponseDeadlineMode);
}

function feedback(id, message, isError = false) {
    const element = byId(id);
    element.textContent = message;
    element.classList.toggle("error", isError);
}

function textElement(tag, text, className) {
    const element = document.createElement(tag);
    element.textContent = text;
    if (className) {
        element.className = className;
    }
    return element;
}

function request(path, { body, method = body === undefined ? "GET" : "POST" } = {}) {
    return apiRequest(path, { method, body, csrfToken: method === "GET" ? undefined : csrfToken });
}

function userName(id) {
    if (account?.id === id) {
        return account.name;
    }
    return knownNames.get(id) ?? `Пользователь №${id}`;
}

function chooseView(view) {
    projectView = view;
    byId("projects-heading").textContent = views[view].title;
    const user = account;
    projectViews.hidden = !user;
    for (const button of projectViews.querySelectorAll("button")) {
        const key = button.dataset.view;
        button.hidden = key !== "open" && user?.role !== "Member";
        button.setAttribute("aria-pressed", String(key === view));
    }
}

async function loadProjects() {
    const version = ++listVersion;
    const view = views[projectView];
    loadedProjects = null;
    projectSearch.disabled = true;
    projectList.replaceChildren();
    feedback("list-status", "Загрузка…");
    try {
        const projects = await request(view.path);
        if (version !== listVersion) {
            return;
        }
        loadedProjects = projects;
        projectSearch.disabled = false;
        renderProjectList();
    } catch (error) {
        if (version === listVersion) {
            feedback("list-status", error.message, true);
        }
    }
}

function renderProjectList() {
    if (!loadedProjects) {
        return;
    }

    const query = projectSearch.value.trim().toLocaleLowerCase("ru");
    const items = [];
    for (const project of loadedProjects) {
        const category = categories.get(project.categoryId) ?? "Категория";
        const searchableText = `${project.title} ${category}`.toLocaleLowerCase("ru");
        if (query && !searchableText.includes(query)) {
            continue;
        }

        const button = document.createElement("a");
        button.href = projectUrl(project.id, projectView);
        const meta = textElement("span", "", "meta project-meta");
        meta.append(
            textElement("span", category),
            textElement("span", budgetFormat.format(project.budget)),
            textElement("span", formatDeadline(project.deadline, project.publishedAt, account?.id))
        );
        if (projectView !== "open") {
            meta.append(textElement("span", statuses[project.status] ?? project.status));
        }
        button.append(textElement("strong", project.title), meta);
        const item = document.createElement("li");
        item.append(button);
        items.push(item);
    }
    projectList.replaceChildren(...items);
    const emptyMessage = query && loadedProjects.length ? "По этому запросу ничего не найдено." : views[projectView].empty;
    feedback("list-status", items.length ? "" : emptyMessage);
}

projectSearch?.addEventListener("input", renderProjectList);

function renderProject(project) {
    byId("project-title").textContent = project.title;
    byId("project-status").textContent = statuses[project.status] ?? project.status;
    byId("project-status").dataset.state = project.status;
    byId("project-description").textContent = project.description;
    const facts = [
        ["Категория", categories.get(project.categoryId) ?? String(project.categoryId)],
        ["Бюджет", budgetFormat.format(project.budget)],
        ["Срок", formatDeadline(project.deadline, project.publishedAt, account?.id)]
    ];
    if (project.candidateId) {
        facts.push(["Кандидат", userName(project.candidateId)]);
    }
    if (project.contractorId) {
        facts.push(["Исполнитель", userName(project.contractorId)]);
    }
    if (project.rating !== null && project.rating !== undefined) {
        facts.push(["Оценка работы", `${project.rating} из 5`]);
    }
    byId("project-facts").replaceChildren(...facts.map(([label, value]) => {
        const fact = document.createElement("div");
        if (label === "Бюджет") {
            fact.className = "project-budget";
        }
        fact.append(textElement("dt", label), textElement("dd", value));
        return fact;
    }));
    byId("project-detail").hidden = false;
}

async function loadResponses(project, version) {
    const list = byId("response-list");
    list.replaceChildren();
    feedback("received-status", "Загрузка…");
    try {
        const responses = await request(`/api/projects/${project.id}/responses`);
        if (version !== detailVersion) {
            return;
        }
        for (const response of responses) {
            knownNames.set(response.contractorId, response.contractorName);
        }
        renderProject(project);
        list.replaceChildren(...responses.map((response) => {
            const item = document.createElement("li");
            const heading = document.createElement("div");
            heading.className = "response-heading";
            const profile = textElement("a", userName(response.contractorId), "response-author");
            profile.href = `/contractor.html?id=${response.contractorId}`;
            profile.target = "_blank";
            profile.rel = "noopener";
            profile.setAttribute("aria-label", `Открыть профиль исполнителя ${userName(response.contractorId)}`);
            heading.append(profile, textElement("time", timeFormat.format(new Date(response.submittedAt)), "meta"));
            item.append(
                heading,
                textElement("p", `Предлагаемый срок ${formatDeadline(response.proposedDeadline, response.submittedAt, account?.id)}`, "meta"),
                textElement("p", response.comment, "response-comment")
            );
            if (project.status === "Open") {
                const button = textElement("button", "Выбрать исполнителя", "secondary");
                button.type = "button";
                button.setAttribute("aria-label", `Выбрать исполнителя: ${userName(response.contractorId)}`);
                button.addEventListener("click", () => changeProject(
                    `responses/${response.id}/select`,
                    "Запрос на подтверждение отправлен.",
                    button
                ));
                item.append(button);
            }
            return item;
        }));
        feedback("received-status", responses.length ? "" : "Откликов пока нет.");
    } catch (error) {
        if (version === detailVersion) {
            feedback("received-status", error.message, true);
        }
    }
}

async function loadSubmissions(id, version) {
    const list = byId("submission-list");
    list.replaceChildren();
    feedback("submissions-status", "Загрузка…");
    try {
        const submissions = await request(`/api/projects/${id}/submissions`);
        if (version !== detailVersion) {
            return;
        }
        list.replaceChildren(...submissions.map((submission) => {
            const item = document.createElement("li");
            item.append(
                textElement("strong", reviewStatuses[submission.reviewStatus] ?? submission.reviewStatus),
                textElement("p", timeFormat.format(new Date(submission.submittedAt)), "meta")
            );
            if (submission.result) {
                item.append(textElement("p", submission.result, "response-comment"));
            }
            if (submission.fileName) {
                const file = textElement("a", `Скачать ${submission.fileName}`, "profile-link attachment-link");
                file.href = `/api/projects/${id}/submissions/${submission.id}/file`;
                item.append(file);
            }
            if (submission.reviewComment) {
                item.append(textElement("p", `Замечания: ${submission.reviewComment}`, "response-comment"));
            }
            return item;
        }));
        feedback("submissions-status", submissions.length ? "" : "Исполнитель ещё не отправил результат.");
    } catch (error) {
        if (version === detailVersion) {
            feedback("submissions-status", error.message, true);
        }
    }
}

function resetMessages() {
    oldestMessageId = undefined;
    earlierMessages.hidden = true;
    messageList.replaceChildren();
    messageForm.reset();
    feedback("message-status", "");
}

function renderMessage(message) {
    const item = document.createElement("li");
    item.className = message.senderId === account.id ? "message-own" : "message-other";
    const header = document.createElement("div");
    header.className = "response-heading";
    const date = textElement("time", timeFormat.format(new Date(message.sentAt)), "meta");
    date.dateTime = message.sentAt;
    header.append(textElement("strong", message.senderId === account.id ? "Вы" : message.senderName), date);
    item.append(header, textElement("p", message.text, "response-comment"));
    return item;
}

async function loadMessages(before) {
    if (conversation.hidden || selectedProjectId === null) {
        return;
    }
    const version = ++messagesVersion;
    const refresh = byId("refresh-messages");
    refresh.disabled = true;
    earlierMessages.disabled = true;
    const query = before ? `?before=${before}` : "";
    try {
        const page = await request(`/api/projects/${selectedProjectId}/messages${query}`);
        if (version !== messagesVersion) {
            return;
        }
        const rows = page.messages.map(renderMessage);
        if (before) {
            messageList.prepend(...rows);
        } else {
            messageList.replaceChildren(...rows);
            messageList.scrollTop = messageList.scrollHeight;
        }
        oldestMessageId = page.messages[0]?.id ?? oldestMessageId;
        earlierMessages.hidden = !page.hasEarlier;
        feedback("message-status", messageList.children.length ? "" : "Сообщений пока нет.");
    } catch (error) {
        if (version === messagesVersion) {
            feedback("message-status", error.message, true);
        }
    } finally {
        if (version === messagesVersion) {
            refresh.disabled = false;
            earlierMessages.disabled = false;
        }
    }
}

byId("refresh-messages")?.addEventListener("click", () => loadMessages());
earlierMessages?.addEventListener("click", () => loadMessages(oldestMessageId));
messageForm?.addEventListener("submit", async (event) => {
    event.preventDefault();
    const version = detailVersion;
    const button = event.submitter;
    const text = messageForm.elements.namedItem("text").value.trim();
    if (!text || selectedProjectId === null) {
        feedback("message-status", "Введите сообщение.", true);
        return;
    }
    button.disabled = true;
    try {
        await request(`/api/projects/${selectedProjectId}/messages`, { body: { text } });
        if (version === detailVersion) {
            messageForm.reset();
            await loadMessages();
        }
    } catch (error) {
        if (version === detailVersion) {
            feedback("message-status", error.message, true);
        }
    } finally {
        button.disabled = false;
    }
});

async function loadDetails(id) {
    selectedProjectId = id;
    const version = ++detailVersion;
    ++messagesVersion;
    const user = account;
    byId("project-detail").hidden = true;
    feedback("detail-status", "Загрузка…");
    try {
        const project = await request(`/api/projects/${id}`);
        if (version !== detailVersion) {
            return;
        }

        document.title = project.title + " — Фриланс";
        renderProject(project);
        feedback("detail-status", "");
        const member = user?.role === "Member";
        const ownsProject = member && user.id === project.customerId;
        const assigned = member && user.id === project.contractorId;
        const payment = byId("project-payment");
        const paymentLabels = {
            Reserved: "Бюджет зарезервирован до приёмки.",
            Paid: "Бюджет зачислен исполнителю.",
            Refunded: "Бюджет возвращён заказчику."
        };
        payment.textContent = paymentLabels[project.paymentStatus] ?? "";
        payment.hidden = !(ownsProject || assigned || user?.role === "Administrator") || !payment.textContent;
        responseForm.hidden = !(member && !ownsProject && project.status === "Open");
        responseForm.reset();
        updateResponseDeadlineMode();
        proposedDeadline.value = project.deadline < today ? today : project.deadline;
        feedback("response-status", "");
        feedback("workflow-status", "");
        const canReadSubmissions = !!project.contractorId && (ownsProject || assigned);
        byId("received").hidden = !ownsProject;
        byId("invitation").hidden = !(member && user.id === project.candidateId &&
            project.status === "AwaitingConfirmation");
        byId("submissions").hidden = !canReadSubmissions;
        submissionForm.hidden = !(assigned && project.status === "InProgress");
        reviewForm.hidden = !(ownsProject && project.status === "UnderReview");
        const reviewSummary = project.paymentStatus === "Reserved"
            ? `После приёмки ${budgetFormat.format(project.budget)} будет зачислено исполнителю.`
            : "Приёмка переведёт проект в статус «Завершён».";
        byId("review-summary").textContent = reviewSummary;
        byId("accept-summary").textContent = reviewSummary;
        ratingForm.hidden = !(ownsProject && project.contractorId && project.status === "Completed" && !project.rating);
        ratingForm.reset();
        conversation.hidden = !canReadSubmissions;
        messageForm.hidden = !["InProgress", "UnderReview"].includes(project.status);
        resetMessages();
        byId("closure").hidden = !((ownsProject && project.status === "Open") ||
            (user?.role === "Administrator" && !["Completed", "Closed"].includes(project.status)));
        submissionForm.reset();
        reviewForm.reset();

        await Promise.all([
            ownsProject ? loadResponses(project, version) : null,
            canReadSubmissions ? loadSubmissions(id, version) : null,
            canReadSubmissions ? loadMessages() : null
        ]);
    } catch (error) {
        if (version === detailVersion) {
            feedback("detail-status", error.message, true);
        }
    }
}

projectViews?.addEventListener("click", (event) => {
    const view = event.target.dataset.view;
    if (view && projectView !== view) {
        chooseView(view);
        loadProjects();
    }
});

async function changeProject(command, successMessage, button, body) {
    if (workflowBusy || selectedProjectId === null) {
        return;
    }
    const id = selectedProjectId;
    const version = detailVersion;
    workflowBusy = true;
    button.disabled = true;
    feedback("workflow-status", "Сохраняем изменения…");
    try {
        await request(`/api/projects/${id}/${command}`, { body, method: "POST" });
        if (version !== detailVersion) {
            return;
        }
        await loadDetails(id);
        if (detailVersion === version + 1) {
            feedback("workflow-status", successMessage);
        }
    } catch (error) {
        if (version === detailVersion) {
            feedback("workflow-status", error.message, true);
        }
    } finally {
        button.disabled = false;
        workflowBusy = false;
    }
}

byId("confirm-project")?.addEventListener("click", (event) =>
    changeProject("confirm", "Участие подтверждено.", event.currentTarget));
byId("decline-project")?.addEventListener("click", (event) =>
    changeProject("decline", "Проект снова открыт для откликов.", event.currentTarget));

byId("close-project")?.addEventListener("click", (event) => {
    if (window.confirm("Закрыть этот проект?")) {
        changeProject("close", "Проект закрыт.", event.currentTarget);
    }
});

submissionForm?.addEventListener("submit", (event) => {
    event.preventDefault();
    const result = submissionForm.elements.namedItem("result");
    const file = submissionForm.elements.namedItem("file").files[0];
    if (!result.value.trim() && !file) {
        feedback("workflow-status", "Добавьте описание результата или файл.", true);
        return;
    }
    if (file && (file.size === 0 || file.size > 5 * 1024 * 1024)) {
        feedback("workflow-status", "Укажите непустой файл размером до 5 МБ.", true);
        return;
    }
    const body = file ? new FormData(submissionForm) : { result: result.value };
    changeProject("submit", "Работа отправлена на проверку.", event.submitter, body);
});

reviewForm?.addEventListener("submit", (event) => {
    event.preventDefault();
    const button = event.submitter;
    const comment = reviewForm.elements.namedItem("comment");
    if (button.value === "request-revision") {
        if (!comment.value.trim()) {
            feedback("workflow-status", "Укажите замечания к работе.", true);
            comment.focus();
            return;
        }
        changeProject(button.value, "Работа возвращена на доработку.", button, { comment: comment.value });
    } else {
        acceptDialog.returnValue = "";
        acceptDialog.showModal();
    }
});

acceptDialog?.addEventListener("close", () => {
    if (acceptDialog.returnValue === "accept") {
        const button = reviewForm.querySelector('button[value="accept"]');
        const comment = reviewForm.elements.namedItem("comment").value;
        changeProject("accept", "Работа принята. Проект завершён.", button, { comment });
    }
});

ratingForm?.addEventListener("submit", (event) => {
    event.preventDefault();
    const rating = Number(ratingForm.elements.namedItem("rating").value);
    changeProject("rating", "Оценка сохранена.", event.submitter, { rating });
});

responseForm?.addEventListener("submit", async (event) => {
    event.preventDefault();
    const version = detailVersion;
    const values = new FormData(responseForm);
    const button = responseForm.querySelector("button");
    button.disabled = true;
    feedback("response-status", "Отправка…");
    try {
        await request(`/api/projects/${selectedProjectId}/responses`, {
            body: {
                comment: values.get("comment"),
                ...(values.get("deadlineMode") === "days"
                    ? { proposedDeadlineDays: Number(values.get("proposedDeadlineDays")) }
                    : { proposedDeadline: values.get("proposedDeadline") })
            }
        });
        if (version === detailVersion) {
            responseForm.elements.namedItem("comment").value = "";
            feedback("response-status", "Отклик отправлен.");
        }
    } catch (error) {
        if (version === detailVersion) {
            feedback("response-status", error.message, true);
        }
    } finally {
        button.disabled = false;
    }
});

async function loadAccount() {
    const session = await request("/api/account/session");
    account = session.profile;
    csrfToken = session.csrfToken;
    byId("profile-link").hidden = !account;
    byId("account-links").hidden = !!account;
    notificationsPanel.hidden = !account;
    byId("admin-link").hidden = account?.role !== "Administrator";
    loadNotifications();
}

function renderNotification(item) {
    const row = document.createElement("li");
    const actions = document.createElement("div");
    actions.className = "action-buttons";
    const open = textElement("a", "Открыть проект", "secondary button-link");
    open.href = projectUrl(item.projectId);
    actions.append(open);

    if (!item.readAt) {
        const mark = textElement("button", "Отметить прочитанным", "secondary");
        mark.type = "button";
        mark.addEventListener("click", () => markNotificationsRead(`${item.id}/read`, mark));
        actions.append(mark);
    }

    row.append(
        textElement(item.readAt ? "p" : "strong", notificationMessages[item.kind] ?? item.kind),
        textElement("p", item.projectTitle),
        textElement("p", timeFormat.format(new Date(item.createdAt)), "meta"),
        actions
    );
    return row;
}

async function loadNotifications() {
    const version = ++notificationsVersion;
    if (!account) {
        notificationsPanel.open = false;
        notificationList.replaceChildren();
        byId("notifications-summary").textContent = "Уведомления";
        return;
    }
    try {
        const inbox = await request("/api/notifications");
        if (version !== notificationsVersion) {
            return;
        }
        byId("notifications-summary").textContent = inbox.unreadCount
            ? `Уведомления (${inbox.unreadCount})` : "Уведомления";
        markAllNotifications.disabled = !inbox.unreadCount;
        notificationList.replaceChildren(...inbox.items.map(renderNotification));
        feedback("notifications-status", inbox.items.length ? "" : "Пока нет уведомлений.");
    } catch (error) {
        if (version === notificationsVersion) {
            feedback("notifications-status", error.message, true);
        }
    }
}

async function markNotificationsRead(path, button) {
    const accountId = account?.id;
    button.disabled = true;
    try {
        await request(`/api/notifications/${path}`, { method: "POST" });
        if (account?.id === accountId) {
            await loadNotifications();
        }
    } catch (error) {
        if (account?.id === accountId) {
            feedback("notifications-status", error.message, true);
            button.disabled = false;
        }
    }
}

notificationsPanel.addEventListener("toggle", () => {
    if (notificationsPanel.open) {
        loadNotifications();
    }
});
byId("refresh-notifications").addEventListener("click", loadNotifications);
markAllNotifications.addEventListener("click", () => markNotificationsRead("read-all", markAllNotifications));
setInterval(() => {
    if (account && !document.hidden) {
        loadNotifications();
    }
}, 20000);

document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && notificationsPanel.open && !acceptDialog.open) {
        notificationsPanel.open = false;
        notificationsPanel.querySelector("summary").focus();
    }
});
document.addEventListener("click", (event) => {
    if (notificationsPanel.open && !notificationsPanel.contains(event.target)) {
        notificationsPanel.open = false;
    }
});

async function initialize() {
    try {
        await loadAccount();
    } catch (error) {
        feedback("page-status", error.message, true);
    }
    const query = new URLSearchParams(location.search);
    const requestedView = query.get("view");
    const memberView = account?.role === "Member" && ["customer", "contractor"].includes(requestedView);
    if (!responseForm) {
        const oldProject = query.get("project");
        if (validProjectId(oldProject)) {
            location.replace(projectUrl(oldProject, memberView ? requestedView : undefined));
            return;
        }
        byId("publish").hidden = account?.role !== "Member";
        byId("sent-link").hidden = account?.role !== "Member";
        chooseView(memberView ? requestedView : "open");
    } else {
        const back = byId("project-back");
        if (account?.role === "Administrator") {
            back.href = "/admin.html";
            back.textContent = "К модерации";
        } else if (memberView) {
            back.href = "/?view=" + requestedView;
        }
    }
    try {
        const data = await request("/api/categories");
        categories = new Map(data.map(({ id, name }) => [id, name]));
        if (!data.length) {
            feedback("page-status", "Категорий пока нет. Примените миграции базы данных.");
        }
    } catch (error) {
        feedback("page-status", `Не удалось загрузить категории. ${error.message}`, true);
    }
    if (!responseForm) {
        await loadProjects();
    } else if (validProjectId(query.get("id"))) {
        await loadDetails(Number(query.get("id")));
    } else {
        feedback("detail-status", "Проект не указан.", true);
    }
}

function validProjectId(id) {
    return /^[1-9]\d{0,9}$/.test(id ?? "") && Number(id) <= 2147483647;
}

initialize();
