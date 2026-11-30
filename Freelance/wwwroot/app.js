"use strict";

const byId = (id) => document.getElementById(id);
const identity = byId("demo-user");
const projectForm = byId("project-form");
const responseForm = byId("response-form");
const projectList = byId("project-list");
const projectViews = byId("project-views");
const submissionForm = byId("submission-form");
const reviewForm = byId("review-form");
const categorySelect = projectForm.elements.namedItem("categoryId");
const projectDeadline = projectForm.elements.namedItem("deadline");
const proposedDeadline = responseForm.elements.namedItem("proposedDeadline");
const dateFormat = new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeZone: "UTC" });
const timeFormat = new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeStyle: "short" });
const budgetFormat = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 2 });
const statuses = {
    Open: "Открыт",
    AwaitingConfirmation: "Ожидает подтверждения",
    InProgress: "В работе",
    UnderReview: "На проверке",
    Completed: "Завершён",
    Closed: "Закрыт"
};
const reviewStatuses = {
    Pending: "На проверке",
    Accepted: "Принят",
    RevisionRequested: "Возвращён на доработку",
    Cancelled: "Проверка отменена"
};
const views = {
    open: { path: "/api/projects", title: "Открытые проекты", empty: "Пока нет открытых проектов." },
    mine: { path: "/api/projects/mine", title: "Мои проекты", empty: "У вас пока нет проектов в этом списке." },
    moderation: { path: "/api/projects/moderation", title: "Проекты для модерации", empty: "Пока нет проектов для просмотра." }
};
const today = new Date().toISOString().slice(0, 10);
const requestTimeoutMs = 10000;

let categories = new Map();
let selectedProjectId = null;
let selectedProject = null;
let projectView = "open";
let detailVersion = 0;
let listVersion = 0;
let workflowBusy = false;

projectDeadline.min = today;
proposedDeadline.min = today;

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

async function request(path, { user, body, method = body === undefined ? "GET" : "POST" } = {}) {
    const headers = {};
    if (user) {
        headers["X-Demo-User-Id"] = user;
    }
    if (body) {
        headers["Content-Type"] = "application/json";
    }

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), requestTimeoutMs);
    let response;
    let content;
    try {
        response = await fetch(path, {
            method,
            headers,
            body: body ? JSON.stringify(body) : undefined,
            signal: controller.signal
        });
        content = await response.text();
    } catch {
        const message = controller.signal.aborted
            ? "Сервер не ответил за 10 секунд."
            : "Не удалось связаться с сервером.";
        const hint = method === "POST"
            ? " Проверьте, успели ли сохраниться данные, прежде чем отправлять повторно."
            : " Проверьте, запущен ли «Фриланс» в Visual Studio, и обновите страницу.";
        throw new Error(message + hint);
    } finally {
        clearTimeout(timeout);
    }

    let data = null;
    try {
        data = JSON.parse(content);
    } catch {
        if (response.ok) {
            throw new Error("Сервер вернул ответ в неожиданном формате.");
        }
    }
    if (!response.ok) {
        const validation = Object.values(data?.errors ?? {}).flat().join(" ");
        const message = validation || data?.detail || data?.title || "Запрос не выполнен.";
        throw new Error(`${response.status} · ${message}`);
    }
    return data;
}

function formatDate(value) {
    return dateFormat.format(new Date(`${value}T00:00:00Z`));
}

function userName(id) {
    const option = Array.from(identity.options).find((item) => Number(item.value) === id);
    return option?.textContent.split(" · ")[0] ?? `Пользователь №${id}`;
}

function isContractor(user) {
    return user === "2" || user === "3";
}

function isParticipant(project, user) {
    return Number(user) === project.customerId ||
        Number(user) === project.candidateId || Number(user) === project.contractorId;
}

function chooseView(view) {
    projectView = view;
    byId("projects-heading").textContent = views[view].title;
    for (const button of projectViews.querySelectorAll("button")) {
        const key = button.dataset.view;
        button.hidden = (key === "mine" && !["1", "2", "3"].includes(identity.value)) ||
            (key === "moderation" && identity.value !== "4");
        button.setAttribute("aria-pressed", String(key === view));
    }
}

function updateSelectedButton() {
    for (const button of projectList.querySelectorAll("button")) {
        if (Number(button.dataset.id) === selectedProjectId) {
            button.setAttribute("aria-current", "true");
        } else {
            button.removeAttribute("aria-current");
        }
    }
}

async function loadProjects() {
    const version = ++listVersion;
    const view = views[projectView];
    const user = projectView === "open" ? undefined : identity.value;
    projectList.replaceChildren();
    feedback("list-status", "Загрузка…");
    try {
        const projects = await request(view.path, { user });
        if (version !== listVersion) {
            return;
        }
        const items = projects.map((project) => {
            const button = document.createElement("button");
            button.type = "button";
            button.dataset.id = project.id;
            button.append(
                textElement("strong", project.title),
                textElement("span", `${categories.get(project.categoryId) ?? "Категория"} · ${budgetFormat.format(project.budget)} · ${statuses[project.status] ?? project.status}`, "meta")
            );
            button.addEventListener("click", () => loadDetails(project.id));
            const item = document.createElement("li");
            item.append(button);
            return item;
        });
        projectList.replaceChildren(...items);
        updateSelectedButton();
        feedback("list-status", items.length ? "" : view.empty);
    } catch (error) {
        if (version === listVersion) {
            feedback("list-status", error.message, true);
        }
    }
}

function renderProject(project) {
    byId("project-title").textContent = project.title;
    byId("project-status").textContent = statuses[project.status] ?? project.status;
    byId("project-description").textContent = project.description;
    const facts = [
        ["Категория", categories.get(project.categoryId) ?? String(project.categoryId)],
        ["Бюджет", budgetFormat.format(project.budget)],
        ["Срок", formatDate(project.deadline)]
    ];
    if (project.candidateId) {
        facts.push(["Кандидат", userName(project.candidateId)]);
    }
    if (project.contractorId) {
        facts.push(["Исполнитель", userName(project.contractorId)]);
    }
    byId("project-facts").replaceChildren(...facts.map(([label, value]) => {
        const fact = document.createElement("div");
        fact.append(textElement("dt", label), textElement("dd", value));
        return fact;
    }));
    byId("project-detail").hidden = false;
}

async function loadResponses(project, user, version) {
    const list = byId("response-list");
    list.replaceChildren();
    feedback("received-status", "Загрузка…");
    try {
        const responses = await request(`/api/projects/${project.id}/responses`, { user });
        if (version !== detailVersion) {
            return;
        }
        list.replaceChildren(...responses.map((response) => {
            const item = document.createElement("li");
            item.append(
                textElement("strong", userName(response.contractorId)),
                textElement("p", `Срок: ${formatDate(response.proposedDeadline)} · ${timeFormat.format(new Date(response.submittedAt))}`, "meta"),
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

async function loadSubmissions(id, user, version) {
    const list = byId("submission-list");
    list.replaceChildren();
    feedback("submissions-status", "Загрузка…");
    try {
        const submissions = await request(`/api/projects/${id}/submissions`, { user });
        if (version !== detailVersion) {
            return;
        }
        list.replaceChildren(...submissions.map((submission) => {
            const item = document.createElement("li");
            item.append(
                textElement("strong", reviewStatuses[submission.reviewStatus] ?? submission.reviewStatus),
                textElement("p", timeFormat.format(new Date(submission.submittedAt)), "meta"),
                textElement("p", submission.result, "response-comment")
            );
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

async function loadDetails(id) {
    selectedProjectId = id;
    const version = ++detailVersion;
    const user = identity.value;
    updateSelectedButton();
    byId("project-detail").hidden = true;
    feedback("detail-status", "Загрузка…");
    try {
        const project = await request(`/api/projects/${id}`, { user });
        if (version !== detailVersion) {
            return;
        }

        selectedProject = project;
        renderProject(project);
        feedback("detail-status", "");
        responseForm.hidden = !(isContractor(user) && project.status === "Open");
        responseForm.reset();
        proposedDeadline.value = project.deadline < today ? today : project.deadline;
        feedback("response-status", "");
        feedback("workflow-status", "");
        const ownsProject = user === "1" && Number(user) === project.customerId;
        const assigned = isContractor(user) && Number(user) === project.contractorId;
        const canReadSubmissions = !!project.contractorId && (ownsProject || assigned);
        byId("received").hidden = !ownsProject;
        byId("invitation").hidden = !(isContractor(user) && Number(user) === project.candidateId &&
            project.status === "AwaitingConfirmation");
        byId("submissions").hidden = !canReadSubmissions;
        submissionForm.hidden = !(assigned && project.status === "InProgress");
        reviewForm.hidden = !(ownsProject && project.status === "UnderReview");
        byId("closure").hidden = !((ownsProject && project.status === "Open") ||
            (user === "4" && !["Completed", "Closed"].includes(project.status)));
        submissionForm.reset();
        reviewForm.reset();

        await Promise.all([
            ownsProject ? loadResponses(project, user, version) : null,
            canReadSubmissions ? loadSubmissions(id, user, version) : null
        ]);
    } catch (error) {
        if (version === detailVersion) {
            feedback("detail-status", error.message, true);
        }
    }
}

identity.addEventListener("change", () => {
    const user = identity.value;
    byId("publish").hidden = user !== "1";
    const hasNonOpenProject = selectedProject && selectedProject.status !== "Open" && isParticipant(selectedProject, user);
    const keepOwnView = (user === "1" || isContractor(user)) && projectView === "mine";
    chooseView(user === "4" ? "moderation" : (hasNonOpenProject || keepOwnView ? "mine" : "open"));
    loadProjects();
    if (selectedProject && selectedProject.status !== "Open" && !hasNonOpenProject && user !== "4") {
        selectedProjectId = null;
        selectedProject = null;
        ++detailVersion;
        byId("project-detail").hidden = true;
        feedback("detail-status", "Выберите проект из списка.");
        return;
    }
    if (selectedProjectId !== null) {
        loadDetails(selectedProjectId);
    }
});

projectViews.addEventListener("click", (event) => {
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
    const user = identity.value;
    workflowBusy = true;
    button.disabled = true;
    feedback("workflow-status", "Сохраняем изменения…");
    try {
        const project = await request(`/api/projects/${id}/${command}`, { user, body, method: "POST" });
        if (version !== detailVersion) {
            await loadProjects();
            return;
        }
        if (user !== "4") {
            chooseView(project.status === "Open" ? "open" : "mine");
        }
        await Promise.all([loadProjects(), loadDetails(id)]);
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

byId("confirm-project").addEventListener("click", (event) =>
    changeProject("confirm", "Участие подтверждено.", event.currentTarget));
byId("decline-project").addEventListener("click", (event) =>
    changeProject("decline", "Проект снова открыт для откликов.", event.currentTarget));

byId("close-project").addEventListener("click", (event) => {
    if (window.confirm("Закрыть этот проект?")) {
        changeProject("close", "Проект закрыт.", event.currentTarget);
    }
});

submissionForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const result = submissionForm.elements.namedItem("result");
    if (!result.value.trim()) {
        feedback("workflow-status", "Укажите результат работы.", true);
        result.focus();
        return;
    }
    changeProject("submit", "Работа отправлена на проверку.", event.submitter, { result: result.value });
});

reviewForm.addEventListener("submit", (event) => {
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
    } else if (window.confirm("Принять работу и завершить проект?")) {
        changeProject(button.value, "Работа принята. Проект завершён.", button, { comment: comment.value });
    }
});

projectForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const user = identity.value;
    const values = new FormData(projectForm);
    const button = projectForm.querySelector("button");
    button.disabled = true;
    feedback("publish-status", "Публикация…");
    try {
        const project = await request("/api/projects", {
            user,
            body: {
                title: values.get("title"),
                description: values.get("description"),
                categoryId: Number(values.get("categoryId")),
                budget: Number(values.get("budget")),
                deadline: values.get("deadline")
            }
        });
        projectForm.reset();
        byId("publish").open = false;
        feedback("publish-status", "");
        await Promise.all([loadProjects(), loadDetails(project.id)]);
    } catch (error) {
        feedback("publish-status", error.message, true);
    } finally {
        button.disabled = false;
    }
});

responseForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const version = detailVersion;
    const values = new FormData(responseForm);
    const button = responseForm.querySelector("button");
    button.disabled = true;
    feedback("response-status", "Отправка…");
    try {
        await request(`/api/projects/${selectedProjectId}/responses`, {
            user: identity.value,
            body: {
                comment: values.get("comment"),
                proposedDeadline: values.get("proposedDeadline")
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

async function initialize() {
    byId("publish").hidden = identity.value !== "1";
    chooseView(identity.value === "4" ? "moderation" : "open");
    try {
        const data = await request("/api/categories");
        categories = new Map(data.map(({ id, name }) => [id, name]));
        categorySelect.replaceChildren(...data.map(({ id, name }) => new Option(name, id)));
        projectForm.querySelector("button").disabled = data.length === 0;
        if (!data.length) {
            feedback("page-status", "Категорий пока нет. Примените миграцию в режиме Development.");
        }
    } catch (error) {
        feedback("page-status", `Не удалось загрузить категории. ${error.message}`, true);
    }
    await loadProjects();
}

initialize();
