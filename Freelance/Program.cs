using System.Text.Json.Serialization;
using Freelance.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddDbContext<FreelanceDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("Freelance");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("Set the ConnectionStrings:Freelance configuration value.");
    }

    options.UseNpgsql(connectionString);
    if (builder.Environment.IsDevelopment())
    {
        options.UseSeeding((context, _) => DemoData.Seed(context));
        options.UseAsyncSeeding((context, _, cancellationToken) =>
            DemoData.SeedAsync(context, cancellationToken));
    }
});

var app = builder.Build();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.MapControllers();
app.Run();
