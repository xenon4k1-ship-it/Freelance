export async function apiRequest(path, { method = "GET", body, csrfToken } = {}) {
    const headers = {};
    if (csrfToken) {
        headers["X-CSRF-Token"] = csrfToken;
    }
    const formData = body instanceof FormData;
    if (body !== undefined && !formData) {
        headers["Content-Type"] = "application/json";
    }

    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 10000);
    let response;
    let content;
    try {
        response = await fetch(path, {
            method,
            headers,
            body: body === undefined || formData ? body : JSON.stringify(body),
            signal: controller.signal
        });
        content = await response.text();
    } catch {
        const message = controller.signal.aborted
            ? "Сервер не ответил за 10 секунд."
            : "Не удалось связаться с сервером.";
        const hint = method === "GET"
            ? " Проверьте, запущен ли «Фриланс» в Visual Studio, и обновите страницу."
            : " Проверьте, успели ли сохраниться данные, прежде чем отправлять повторно.";
        throw new Error(message + hint);
    } finally {
        clearTimeout(timeout);
    }

    if (response.ok && !content) {
        return null;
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
