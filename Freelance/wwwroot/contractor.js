import { apiRequest } from "/api.js";

const status = document.getElementById("profile-status");

async function loadProfile() {
    const id = new URLSearchParams(location.search).get("id");
    if (!/^[1-9]\d{0,9}$/.test(id ?? "") || Number(id) > 2147483647) {
        status.textContent = "Профиль исполнителя не найден.";
        return;
    }

    try {
        const profile = await apiRequest(`/api/contractors/${id}`);
        document.getElementById("profile-name").textContent = profile.name;
        const rating = document.getElementById("profile-rating");
        const number = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 2 });
        rating.textContent = profile.ratingCount
            ? `Рейтинг ${number.format(profile.rating)} из 5 · Оценок: ${profile.ratingCount}`
            : "Оценок пока нет.";
        rating.hidden = false;
        if (profile.bio) {
            document.getElementById("profile-bio").textContent = profile.bio;
            document.getElementById("profile-about").hidden = false;
        }

        const skills = document.getElementById("profile-skills");
        for (const skill of profile.skills) {
            const item = document.createElement("li");
            item.textContent = skill;
            skills.querySelector("ul").append(item);
        }
        skills.hidden = profile.skills.length === 0;

        const portfolio = document.getElementById("profile-portfolio");
        const links = portfolio.querySelector("ul");
        for (const value of profile.portfolioLinks) {
            const url = URL.parse(value);
            if (!url || !["http:", "https:"].includes(url.protocol)) {
                continue;
            }
            const link = document.createElement("a");
            link.className = "profile-link";
            link.href = url.href;
            link.textContent = value;
            link.target = "_blank";
            link.rel = "noopener noreferrer";
            const item = document.createElement("li");
            item.append(link);
            links.append(item);
        }
        portfolio.hidden = !links.children.length;

        const hasDetails = profile.bio || profile.skills.length || links.children.length;
        status.hidden = Boolean(hasDetails);
        status.textContent = hasDetails ? "" : "Исполнитель пока не заполнил профиль.";
    } catch (error) {
        status.textContent = error.message.startsWith("404")
            ? "Профиль исполнителя не найден."
            : error.message;
    }
}

loadProfile();
