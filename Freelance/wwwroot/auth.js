import { apiRequest } from "./api.js";

const form = document.getElementById("auth-form");
const button = form.querySelector('button[type="submit"]');
const status = document.getElementById("auth-status");
const isRegistration = form.dataset.action === "register";

function showStatus(message, isError = false) {
    status.textContent = message;
    status.classList.toggle("error", isError);
}

form.addEventListener("submit", async (event) => {
    event.preventDefault();
    if (button.disabled) {
        return;
    }

    button.disabled = true;
    showStatus(isRegistration ? "Создаём аккаунт…" : "Выполняем вход…");
    try {
        const session = await apiRequest("/api/account/session");
        if (!session.profile) {
            await apiRequest(isRegistration ? "/api/account/register" : "/api/account/login", {
                method: "POST",
                body: Object.fromEntries(new FormData(form)),
                csrfToken: session.csrfToken
            });
        }
        form.reset();
        location.replace("/");
    } catch (error) {
        showStatus(error.message, true);
        button.disabled = false;
    }
});

try {
    const session = await apiRequest("/api/account/session");
    if (session.profile) {
        location.replace("/");
    } else {
        button.disabled = false;
    }
} catch (error) {
    showStatus(error.message, true);
    button.disabled = false;
}
