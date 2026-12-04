import { apiRequest } from "/api.js";

const form = document.getElementById("recovery-form");
const status = document.getElementById("recovery-status");
const submit = form.querySelector('button[type="submit"]');
const resetting = form.dataset.action === "reset-password";
const token = resetting ? new URLSearchParams(location.hash.slice(1)).get("token") : null;

if (resetting && location.hash) {
    history.replaceState(null, "", location.pathname);
}

if (resetting && !/^[A-Za-z0-9_-]{43}$/.test(token ?? "")) {
    form.hidden = true;
    status.textContent = "Откройте ссылку из письма или запросите новую.";
} else {
    submit.disabled = false;
    form.addEventListener("submit", async (event) => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(form));
        if (resetting && data.newPassword !== data.confirmation) {
            status.textContent = "Введённые пароли не совпадают.";
            return;
        }

        submit.disabled = true;
        status.textContent = "Отправляем запрос…";
        try {
            const { csrfToken } = await apiRequest("/api/account/session");
            await apiRequest(`/api/account/${form.dataset.action}`, {
                method: "POST",
                csrfToken,
                body: resetting ? { token, newPassword: data.newPassword } : { email: data.email }
            });
            form.reset();
            form.hidden = true;
            status.textContent = resetting
                ? "Пароль изменён. Войдите с новым паролем."
                : "Если аккаунт существует, мы отправим ссылку для восстановления пароля.";
        } catch (error) {
            status.textContent = error.message;
        } finally {
            submit.disabled = false;
        }
    });
}
