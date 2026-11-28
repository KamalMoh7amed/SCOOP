using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ScopeDb>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=scope.db"));
builder.Services.AddControllers();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<ScopeDb>().Database.EnsureCreated();
app.MapControllers();
app.Run();

public partial class Program { }
