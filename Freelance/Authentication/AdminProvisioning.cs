using System.ComponentModel.DataAnnotations;
using System.Text;
using Freelance.Data;
using Freelance.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Freelance.Authentication;

internal static class AdminProvisioning
{
    public static async Task<int> CreateAsync(IServiceProvider services, string[] arguments)
    {
        if (arguments.Length != 3)
            return Fail("Использование: create-admin email «Имя администратора»");

        var email = arguments[1].Trim().ToLowerInvariant();
        var name = arguments[2].Trim();
        if (email.Length > 254 || !new EmailAddressAttribute().IsValid(email) || name.Length is < 1 or > 120)
            return Fail("Укажите правильный email и имя длиной от 1 до 120 символов.");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FreelanceDbContext>();
        if (await db.Users.AnyAsync(user => user.Email == email))
            return Fail("Аккаунт с таким email уже существует.");

        var password = ReadPassword("Пароль администратора");
        if (password is null || password.Length is < 8 or > 128 || string.IsNullOrWhiteSpace(password))
            return Fail("Пароль должен содержать от 8 до 128 символов.");
        if (password != ReadPassword("Повторите пароль"))
            return Fail("Пароли не совпадают.");

        var admin = new User { Name = name, Email = email, Role = UserRole.Administrator };
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        admin.PasswordHash = hasher.HashPassword(admin, password);
        db.Users.Add(admin);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: FreelanceDbContext.UniqueUserEmailIndex
        })
        {
            return Fail("Аккаунт с таким email уже существует.");
        }

        Console.WriteLine("Аккаунт администратора создан.");
        return 0;
    }

    private static string? ReadPassword(string prompt)
    {
        if (Console.IsInputRedirected)
            return Console.ReadLine();

        Console.Write($"{prompt}: ");
        var password = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return password.ToString();
            }
            if (key.Key == ConsoleKey.Backspace && password.Length > 0)
                password.Length--;
            else if (!char.IsControl(key.KeyChar))
                password.Append(key.KeyChar);
        }
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
