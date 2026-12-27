using System.Globalization;
using CarCatalog.Data;
using CarCatalog.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("ru-RU");

var builder = WebApplication.CreateBuilder(args);

var maxFileSize = builder.Configuration.GetValue("Import:MaxFileSizeMb", 1024L) * 1024 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxFileSize);
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = maxFileSize);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxFileSize);

builder.Services.AddDbContext<CatalogDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddScoped<CatalogImporter>();
builder.Services.AddScoped<CatalogQueries>();
builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.Migrate();

app.MapStaticAssets();
app.MapControllers().WithStaticAssets();

app.Run();

public partial class Program;
