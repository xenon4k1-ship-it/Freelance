using Microsoft.EntityFrameworkCore;

namespace Freelance.Data;

internal static class DemoData
{
    private const string InsertDemoData = """
        INSERT INTO "Users" ("Id", "Name", "Email", "Role")
        VALUES
            (1, 'Анна Заказчикова', 'customer@example.test', 'Customer'),
            (2, 'Иван Вебов', 'contractor1@example.test', 'Contractor'),
            (3, 'Мария Дизайнерова', 'contractor2@example.test', 'Contractor'),
            (4, 'Олег Администраторов', 'admin@example.test', 'Administrator')
        ON CONFLICT ("Id") DO NOTHING;

        INSERT INTO "Categories" ("Id", "Name")
        VALUES (1, 'Веб-разработка'), (2, 'Дизайн'), (3, 'Тексты')
        ON CONFLICT ("Id") DO NOTHING;
        """;

    public static void Seed(DbContext context) => context.Database.ExecuteSqlRaw(InsertDemoData);

    public static Task SeedAsync(DbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(InsertDemoData, cancellationToken);
}
