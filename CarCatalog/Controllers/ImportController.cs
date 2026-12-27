using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class ImportController(CatalogImporter importer) : Controller
{
    [HttpGet("/import")]
    public IActionResult Index() => View(new ImportViewModel(null, null, null));

    [HttpPost("/import"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return View(new ImportViewModel(null, null, "Выберите непустой файл JSON."));
        try
        {
            await using var stream = file.OpenReadStream();
            return View(new ImportViewModel(await importer.ImportAsync(stream, ct), file.FileName, null));
        }
        catch (ImportException e)
        {
            return View(new ImportViewModel(null, file.FileName, e.Message));
        }
    }
}
